using System.Text.Json;
using XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.Cod4xCommands;

namespace XtremeIdiots.Portal.Settings.Contracts.V1.Tests;

public sealed class Cod4xCommandCatalogueTests
{
    [Theory]
    [InlineData(1, "cmdlist,serverinfo,ministatus,rotation,nextmap")]
    [InlineData(20, "kick,AdminListCommands")]
    [InlineData(30, "dumpbanlist,dumpportalbanlist")]
    [InlineData(50, "tempban,permban,map,map_restart,say,screensay,tell,screentell,getss,dumpuser,undercover,record,stoprecord")]
    [InlineData(70, "AdminListAdmins,systeminfo,getmodules,gametype,portalpluginhealth")]
    [InlineData(98, "unban,ChangePassword,AdminRemoveAdmin,AdminAddAdmin,AdminChangePassword,AdminChangeCommandPower,exec,set,cvarlist,portalpluginloglevel")]
    public void RecommendedPolicy_CoversApprovedFamilies(int power, string names)
    {
        Assert.Equal(names.Split(',').Order(StringComparer.Ordinal),
            Cod4xCommandCatalogueV1.Commands.Where(command => command.RecommendedMinPower == power)
                .Select(command => command.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void LegacyDefaultsAndAliases_RetainTheirValues()
    {
        const string historicalDefaults = "cmdlist:1,systeminfo:1,serverinfo:1,ministatus:1,ChangePassword:10,kick:35,getmodules:45,getss:45,map_restart:50,tempban:50,dumpuser:50,record:50,map:60,undercover:60,say:70,screensay:70,tell:70,screentell:70,stoprecord:70,gametype:80,unban:80,permban:80,AdminListAdmins:80,AdminListCommands:95,AdminRemoveAdmin:95,AdminAddAdmin:95,AdminChangePassword:95,exec:98,set:98,cvarlist:98,AdminChangeCommandPower:98";
        const string historicalAliases = "authSetAdmin:AdminAddAdmin,AdminAddAdminWithPassword:AdminAddAdmin,authChangePassword:ChangePassword,authListAdmins:AdminListAdmins,authUnsetAdmin:AdminRemoveAdmin,cmdpowerlist:AdminListCommands,setCmdMinPower:AdminChangeCommandPower,kickid:kick,clientkick:kick,onlykick:kick,unbanUser:unban,banUser:permban,banClient:permban,consay:say,contell:tell";
        Assert.Equal(historicalDefaults.Split(',').Order(StringComparer.Ordinal),
            Cod4xCommandSettingsConstants.BuiltInCommandMinPowerDefaults.Select(pair => $"{pair.Key}:{pair.Value}").Order(StringComparer.Ordinal));
        Assert.Equal(historicalAliases.Split(',').Order(StringComparer.Ordinal),
            Cod4xCommandSettingsConstants.BuiltInCommandAliases.Select(pair => $"{pair.Key}:{pair.Value}").Order(StringComparer.Ordinal));
        foreach (var (alias, canonical) in Cod4xCommandSettingsConstants.BuiltInCommandAliases)
        {
            Assert.Same(Cod4xCommandCatalogueV1.Find(canonical), Cod4xCommandCatalogueV1.Find(alias.ToUpperInvariant()));
        }
    }

    [Fact]
    public void Metadata_DistinguishesPluginAndUnverifiedCommands_AndFixedPower()
    {
        Assert.Equal(new[] { "dumpbanlist", "dumpportalbanlist", "portalpluginhealth", "portalpluginloglevel" },
            Cod4xCommandCatalogueV1.Commands.Where(command => command.Provider == Cod4xCommandProvider.XiPlugin).Select(command => command.Name));
        foreach (var name in new[] { "rotation", "nextmap" })
        {
            var command = Assert.IsType<Cod4xCommandDefinition>(Cod4xCommandCatalogueV1.Find(name));
            Assert.Equal(Cod4xCommandProvider.ExternalUnverified, command.Provider);
            Assert.Null(command.Description);
            Assert.Null(command.RegistrationMinPower);
            Assert.Equal(1, command.ObservedMinPower);
        }
        Assert.Equal(1, Cod4xCommandCatalogueV1.Find("MINISTATUS")!.MaximumConfigurableMinPower);
        Assert.Null(Cod4xCommandCatalogueV1.Find(null));
        Assert.Null(Cod4xCommandCatalogueV1.Find("unknown-command"));

        var names = Cod4xCommandCatalogueV1.Commands.SelectMany(command => command.Aliases.Prepend(command.Name)).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Settings_RetainAliasesCustomCommandsAndExtensions_WithoutApplyingRecommendations()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        const string json = """
            {"schemaVersion":1,"future":true,"commands":{"kickid":{"minPower":35,"futureEntry":42},"ministatus":{"minPower":70},"custom":{"enabled":false}}}
            """;
        var document = JsonSerializer.Deserialize<Cod4xCommandSettingsDocument>(json, options)!;
        Assert.True(new Cod4xCommandSettingsValidator().Validate(document).IsValid);
        var roundtrip = JsonSerializer.Deserialize<Cod4xCommandSettingsDocument>(JsonSerializer.Serialize(document, options), options)!;
        Assert.Equal(35, roundtrip.Commands["kickid"].MinPower);
        Assert.Equal(70, roundtrip.Commands["ministatus"].MinPower);
        Assert.False(roundtrip.Commands["custom"].Enabled);
        Assert.True(roundtrip.ExtensionData!["future"].GetBoolean());
        Assert.Equal(42, roundtrip.Commands["kickid"].ExtensionData!["futureEntry"].GetInt32());
    }
}
