param(
    [Parameter(Mandatory)]
    [string]$SqlPackage
)

$ErrorActionPreference = 'Stop'
$id = [Guid]::NewGuid().ToString('N')
$database = "PortalChecks$id"
$temp = Join-Path ([IO.Path]::GetTempPath()) $database
$source = Join-Path $PSScriptRoot '..\src\XtremeIdiots.Portal.Repository.Database'
$project = Join-Path $temp 'XtremeIdiots.Portal.Repository.Database.sqlproj'
$dacpac = Join-Path $temp 'bin\Release\XtremeIdiots.Portal.Repository.Database.dacpac'
$connectionString = "Server=(localdb)\MSSQLLocalDB;Database=$database;Integrated Security=True;Encrypt=False;TrustServerCertificate=True;Connect Timeout=30"
$databaseCreated = $false
$tempCreated = $false

function Invoke-Db([string]$catalog, [string]$text) {
    $connection = [System.Data.SqlClient.SqlConnection]::new("Server=(localdb)\MSSQLLocalDB;Database=$catalog;Integrated Security=True;Encrypt=False;Connect Timeout=30")
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandTimeout = 60
        $command.CommandText = $text
        return $command.ExecuteScalar()
    }
    finally { $connection.Dispose() }
}

function Invoke-Package([string[]]$arguments) {
    & $SqlPackage @arguments
    if ($LASTEXITCODE -ne 0) { throw "SqlPackage failed: $($arguments[0])" }
}

function Build-Fixture {
    dotnet build $project --configuration Release --nologo --verbosity quiet --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw 'Fixture DACPAC build failed.' }
}

function Get-CheckChanges([string]$report) {
    [xml]$xml = Get-Content -Raw -LiteralPath $report
    $ns = [Xml.XmlNamespaceManager]::new($xml.NameTable)
    $ns.AddNamespace('d', 'http://schemas.microsoft.com/sqlserver/dac/DeployReport/2012/02')
    return @($xml.SelectNodes('//d:Operation/d:Item[@Type="SqlCheckConstraint"]', $ns) | ForEach-Object {
        "$($_.ParentNode.Name):$($_.Value)"
    })
}

try {
    New-Item -ItemType Directory -Path $temp | Out-Null
    $tempCreated = $true
    foreach ($item in @('dbo', 'XtremeIdiots.Portal.Repository.Database.sqlproj', 'XtremeIdiots.Portal.Repository.Database.refactorlog')) {
        Copy-Item -LiteralPath (Join-Path $source $item) -Destination $temp -Recurse
    }

    # The fixture deploys the actual table models, excluding Azure-only scripts and full-text objects unavailable in LocalDB.
    [xml]$model = Get-Content -Raw -LiteralPath $project
    foreach ($node in @($model.SelectNodes('//PreDeploy | //PostDeploy | //Build[@Include="Storage\fts_chatlogs.sql"] | //Build[@Include="FullTextIndexes.sql"]'))) {
        [void]$node.ParentNode.RemoveChild($node)
    }
    $model.Save($project)
    Build-Fixture

    if ((Invoke-Db 'master' "SELECT DB_ID(N'$database')") -isnot [DBNull]) { throw 'Refusing to overwrite an existing database.' }
    [void](Invoke-Db 'master' "CREATE DATABASE [$database]")
    $databaseCreated = $true
    Invoke-Package @('/Action:Publish', "/SourceFile:$dacpac", "/TargetConnectionString:$connectionString",
        '/p:AllowIncompatiblePlatform=True', '/v:env=test', '/v:instance=01')

    $expectedNames = @(
        'CK_ConnectedPlayerClaims_Resolution', 'CK_ConnectedPlayerClaims_Status',
        'CK_dbo.ConnectedPlayerProfiles_LinkMethod', 'CK_MapRotations_Source',
        'CK_MapRotationServerAssignments_Source', 'CK_RuleActionExecutions_Mode',
        'CK_RuleActionExecutions_Outcome', 'CK_RuleChatEvaluations_MatchStatus',
        'CK_RuleChatEvaluations_Mode', 'CK_RuleConnectionBindings_RuntimeIdentityModel',
        'CK_RuleConnectionBindings_State', 'CK_RuleConnectionStatusSnapshots_RuntimeIdentityModel',
        'CK_RuleFeatureExecutions_MatchStatus', 'CK_RuleFeatureExecutions_State',
        'CK_RuleOccurrenceEffects_Outcome', 'CK_SiegeSessions_Mode'
    )
    $names = ($expectedNames | ForEach-Object { "N'$_'" }) -join ','
    $found = Invoke-Db $database "SELECT COUNT(*) FROM sys.check_constraints WHERE name IN ($names)"
    if ($found -ne $expectedNames.Count) { throw "Expected $($expectedNames.Count) targeted CHECK constraints; found $found." }
    $untrusted = Invoke-Db $database 'SELECT COUNT(*) FROM sys.check_constraints WHERE is_disabled = 1 OR is_not_trusted = 1'
    if ($untrusted -ne 0) { throw "Fixture contains $untrusted disabled or untrusted CHECK constraints." }

    $report = Join-Path $temp 'unchanged.xml'
    Invoke-Package @('/Action:DeployReport', "/SourceFile:$dacpac", "/TargetConnectionString:$connectionString",
        "/OutputPath:$report", '/p:AllowIncompatiblePlatform=True', '/v:env=test', '/v:instance=01')
    $changes = @(Get-CheckChanges $report)
    if ($changes.Count -ne 0) { throw "Unchanged CHECK constraints were redeployed: $($changes -join ', ')" }

    $siege = Join-Path $temp 'dbo\Tables\SiegeSessions.sql'
    $text = Get-Content -Raw -LiteralPath $siege
    $before = "[Mode] = 'DryRun'"
    if (-not $text.Contains($before)) { throw 'Expected Siege CHECK predicate was not found.' }
    [IO.File]::WriteAllText($siege, $text.Replace($before, "[Mode] = 'ChangedValue'"))
    Build-Fixture
    $report = Join-Path $temp 'changed.xml'
    Invoke-Package @('/Action:DeployReport', "/SourceFile:$dacpac", "/TargetConnectionString:$connectionString",
        "/OutputPath:$report", '/p:AllowIncompatiblePlatform=True', '/v:env=test', '/v:instance=01')
    $changes = @(Get-CheckChanges $report | Sort-Object)
    $expected = @('Create:[dbo].[CK_SiegeSessions_Mode]', 'Drop:[dbo].[CK_SiegeSessions_Mode]') | Sort-Object
    if (Compare-Object $expected $changes) { throw "Real CHECK change was not detected correctly: $($changes -join ', ')" }
    Write-Output 'CHECK constraints are trusted, unchanged predicates are stable, and real changes are detected.'
}
finally {
    try {
        if ($databaseCreated) {
            [void](Invoke-Db 'master' "ALTER DATABASE [$database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$database];")
        }
    }
    finally {
        if ($tempCreated) { Remove-Item -LiteralPath $temp -Recurse -Force }
    }
}
