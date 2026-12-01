using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.Api.V1.Services;
using XtremeIdiots.Portal.Repository.DataLib;
using Xunit;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public partial class PlaytimeQuerySqlTests
{
    private const string ExpiryIndexName = "IX_PlaytimeObservation_RosterExpiry";

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(2000)]
    [Trait("Category", "SqlIntegration")]
    public Task RosterExpiry_PreservesGlobalDiscoveryAndOrderedBatchesWithLessIo(int expiredCount) =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            var capture = new ExpiryCommands();
            await using var context = new PortalDbContext(new DbContextOptionsBuilder<PortalDbContext>()
                .UseSqlServer(connectionString).AddInterceptors(capture).Options);
            var servers = Enumerable.Range(0, 3).Select(i => new GameServer
            {
                GameServerId = Guid.NewGuid(),
                Title = $"Expiry server {i}",
                Hostname = "host",
                BanFileRootPath = "",
                GameType = 2
            }).ToArray();
            context.AddRange(servers);
            await context.SaveChangesAsync();
            await context.Database.OpenConnectionAsync();
            var connection = (SqlConnection)context.Database.GetDbConnection();
            var ddl = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PlaytimeObservation.sql"));
            var candidate = Assert.Single(Regex.Split(ddl, @"(?im)^\s*GO\s*$"),
                batch => batch.Contains($"CREATE INDEX [{ExpiryIndexName}]", StringComparison.Ordinal));
            await context.Database.ExecuteSqlRawAsync($"DROP INDEX [{ExpiryIndexName}] ON dbo.PlaytimeObservation;");
            var now = DateTime.UtcNow;
            using var rows = BuildExpiryRows(servers, now, expiredCount);
            using (var copy = new SqlBulkCopy(connection))
            {
                copy.DestinationTableName = "dbo.PlaytimeObservation";
                foreach (DataColumn column in rows.Columns)
                {
                    copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                }
                await copy.WriteToServerAsync(rows);
            }
            await context.Database.ExecuteSqlRawAsync("ALTER INDEX ALL ON dbo.PlaytimeObservation REBUILD;");

            var globalSql = context.PlaytimeObservations.AsNoTracking()
                .Where(x => x.ResolutionDeadlineUtc != null &&
                            x.ResolutionDeadlineUtc < DateTime.UtcNow && x.ResolvedRosterJson != null)
                .Select(x => x.ServerId).Distinct().ToQueryString();
            var queries = new List<string> { globalSql };
            foreach (var server in servers)
            {
                var serverId = server.GameServerId;
                queries.Add(context.PlaytimeObservations
                    .Where(x => x.ServerId == serverId && x.ResolutionDeadlineUtc != null &&
                                x.ResolutionDeadlineUtc < DateTime.UtcNow && x.ResolvedRosterJson != null)
                    .OrderBy(x => x.ResolutionDeadlineUtc).ThenBy(x => x.ObservationId)
                    .Take(250).ToQueryString());
            }

            var baseline = new List<ExpiryEvidence>();
            foreach (var sql in queries)
            {
                baseline.Add(await MeasureExpiry(connection, sql));
                output.WriteLine($"expired/server={expiredCount}; baseline query={baseline.Count - 1}; {baseline[^1].Plan}");
            }
            await context.Database.ExecuteSqlRawAsync(candidate);
            await context.Database.ExecuteSqlRawAsync("ALTER INDEX ALL ON dbo.PlaytimeObservation REBUILD;");
            for (var i = 0; i < queries.Count; i++)
            {
                var after = await MeasureExpiry(connection, queries[i]);
                output.WriteLine($"expired/server={expiredCount}; query={i}; logical reads before={baseline[i].Reads}, after={after.Reads}");
                output.WriteLine(after.Plan);
                Assert.Equal<Guid>(i == 0 ? baseline[i].Rows.Order() : baseline[i].Rows,
                    i == 0 ? after.Rows.Order() : after.Rows);
                Assert.True(after.Reads < baseline[i].Reads / 2,
                    $"expiry query={i}; logical reads {baseline[i].Reads} -> {after.Reads}");
                Assert.Contains(ExpiryIndexName, after.Plan, StringComparison.Ordinal);
                if (i == 0)
                {
                    Assert.DoesNotContain("Lookup=\"true\"", after.Plan, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Contains("Index Seek", after.Plan, StringComparison.Ordinal);
                    Assert.DoesNotContain("PhysicalOp=\"Sort\"", after.Plan, StringComparison.Ordinal);
                }
            }

            await using (var size = connection.CreateCommand())
            {
                size.CommandText = $"""
                    SELECT SUM(used_page_count) * 8 FROM sys.dm_db_partition_stats
                    WHERE object_id = OBJECT_ID('dbo.PlaytimeObservation')
                    AND index_id = INDEXPROPERTY(OBJECT_ID('dbo.PlaytimeObservation'), '{ExpiryIndexName}', 'IndexId');
                    """;
                output.WriteLine($"rows={rows.Rows.Count}; expired/server={expiredCount}; expiry index KiB={await size.ExecuteScalarAsync()}");
            }

            // Reuse identical insert rows and rebuild before each rolled-back write probe.
            await context.Database.ExecuteSqlRawAsync("""
                SELECT TOP (1000) NEWID() AS InsertObservationId, ServerId, GameType, Kind,
                    EventUtc, ReceivedUtc, TimestampQuality, PayloadHash, Outcome, IdentifiersRedacted
                INTO #ExpiryWriteRows FROM dbo.PlaytimeObservation ORDER BY ObservationId;
                """);
            await context.Database.ExecuteSqlRawAsync($"DROP INDEX [{ExpiryIndexName}] ON dbo.PlaytimeObservation;");
            var writesBefore = await MeasureExpiryWrites(connection);
            await context.Database.ExecuteSqlRawAsync(candidate);
            var writesAfter = await MeasureExpiryWrites(connection);
            output.WriteLine($"expired/server={expiredCount}; rolled-back write log bytes before={writesBefore}, after={writesAfter}");

            var expected = baseline.Skip(1).SelectMany(x => x.Rows).ToHashSet();
            var initialPayloads = await context.PlaytimeObservations.AsNoTracking()
                .ToDictionaryAsync(x => x.ObservationId, x => x.ResolvedRosterJson);
            capture.Enabled = true;
            await PlaytimeSweeperHostedService.SweepAsync(context, now.AddMinutes(-15), CancellationToken.None);
            Assert.Contains(Assert.IsType<string>(capture.GlobalSql), globalSql, StringComparison.Ordinal);
            if (expiredCount > 0)
            {
                Assert.Equal(2, capture.ServerSql.Count);
                Assert.All(capture.ServerSql, sql =>
                    Assert.Contains(sql, queries[1], StringComparison.Ordinal));
            }
            var afterSweep = await context.PlaytimeObservations.AsNoTracking().ToListAsync();
            foreach (var row in afterSweep)
            {
                Assert.Equal(expected.Contains(row.ObservationId) ? null : initialPayloads[row.ObservationId],
                    row.ResolvedRosterJson);
            }
            Assert.Equal(Math.Min(expiredCount, 250) + Math.Min(expiredCount / 10 + (expiredCount > 0 ? 1 : 0), 250),
                expected.Count);
            var remainingBeforeRetry = await context.PlaytimeObservations.AsNoTracking()
                .CountAsync(x => x.ResolutionDeadlineUtc < now && x.ResolvedRosterJson != null);
            await PlaytimeSweeperHostedService.SweepAsync(context, now.AddMinutes(-15), CancellationToken.None);
            var remainingAfterRetry = await context.PlaytimeObservations.AsNoTracking()
                .CountAsync(x => x.ResolutionDeadlineUtc < now && x.ResolvedRosterJson != null);
            Assert.Equal(Math.Max(0, remainingBeforeRetry - 250), remainingAfterRetry);
        });

    private static DataTable BuildExpiryRows(GameServer[] servers, DateTime now, int expiredCount)
    {
        var rows = BuildRows(servers, now);
        rows.Columns.Add("ResolutionDeadlineUtc", typeof(DateTime));
        for (var i = 0; i < rows.Rows.Count; i++)
        {
            // Mix cleared history with retained payloads having no correction deadline.
            if (i % 3 == 0)
            {
                rows.Rows[i]["ResolvedRosterJson"] = DBNull.Value;
                rows.Rows[i]["ResolutionDeadlineUtc"] = now.AddDays(-2);
            }
        }
        for (var server = 0; server < servers.Length; server++)
        {
            var count = server == 0 ? expiredCount : server == 1 && expiredCount > 0 ? expiredCount / 10 + 1 : 0;
            for (var i = 0; i < count + 300; i++)
            {
                var row = rows.NewRow();
                row["ObservationId"] = Guid.NewGuid();
                row["ServerId"] = servers[server].GameServerId;
                row["GameType"] = 2;
                row["Kind"] = (byte)4;
                row["EventUtc"] = now.AddDays(-2);
                row["ReceivedUtc"] = now.AddDays(-2);
                row["TimestampQuality"] = (byte)3;
                row["PayloadHash"] = new byte[32];
                row["Outcome"] = (byte)1;
                row["IdentifiersRedacted"] = false;
                row["ResolvedRosterJson"] = "[]" + new string(' ', 512);
                row["ResolutionDeadlineUtc"] = i < count ? now.AddHours(-2 + i % 2) : now.AddDays(1);
                rows.Rows.Add(row);
            }
        }
        return rows;
    }

    private static async Task<ExpiryEvidence> MeasureExpiry(SqlConnection connection, string sql)
    {
        var messages = new List<string>();
        void OnMessage(object sender, SqlInfoMessageEventArgs args) => messages.Add(args.Message);
        connection.InfoMessage += OnMessage;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SET STATISTICS IO ON; SET STATISTICS XML ON; {sql}; SET STATISTICS XML OFF; SET STATISTICS IO OFF;";
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<Guid>();
            string? plan = null;
            do
            {
                while (await reader.ReadAsync())
                {
                    if (reader.GetName(0).Contains("Showplan", StringComparison.OrdinalIgnoreCase))
                    {
                        plan = reader.GetString(0);
                    }
                    else
                    {
                        rows.Add(reader.GetGuid(reader.GetOrdinal(reader.FieldCount == 1 ? "ServerId" : "ObservationId")));
                    }
                }
            } while (await reader.NextResultAsync());
            var reads = messages.SelectMany(message => Regex.Matches(message,
                    @"Table 'PlaytimeObservation'.*?logical reads (\d+).*?lob logical reads (\d+)").Cast<Match>())
                .Sum(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                    + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
            Assert.True(reads > 0);
            Assert.NotNull(plan);
            return new ExpiryEvidence(rows, reads, plan);
        }
        finally
        {
            connection.InfoMessage -= OnMessage;
        }
    }

    private static async Task<string> MeasureExpiryWrites(SqlConnection connection)
    {
        var measurements = new List<long>();
        foreach (var statement in new[]
        {
            """
            INSERT dbo.PlaytimeObservation
                (ObservationId, ServerId, GameType, Kind, EventUtc, ReceivedUtc, TimestampQuality,
                 PayloadHash, Outcome, ResolvedRosterJson, ResolutionDeadlineUtc, IdentifiersRedacted)
            SELECT InsertObservationId, ServerId, GameType, Kind, EventUtc, ReceivedUtc, TimestampQuality,
                PayloadHash, Outcome, N'[]', DATEADD(hour, 1, GETUTCDATE()), IdentifiersRedacted
            FROM #ExpiryWriteRows ORDER BY InsertObservationId;
            """,
            """
            INSERT dbo.PlaytimeObservation
                (ObservationId, ServerId, GameType, Kind, EventUtc, ReceivedUtc, TimestampQuality,
                 PayloadHash, Outcome, IdentifiersRedacted)
            SELECT InsertObservationId, ServerId, GameType, Kind, EventUtc, ReceivedUtc, TimestampQuality,
                PayloadHash, Outcome, IdentifiersRedacted
            FROM #ExpiryWriteRows ORDER BY InsertObservationId;
            """,
            """
            UPDATE dbo.PlaytimeObservation SET ResolvedRosterJson = NULL WHERE ObservationId IN
            (SELECT TOP (250) ObservationId FROM dbo.PlaytimeObservation
             WHERE ResolutionDeadlineUtc < GETUTCDATE() AND ResolvedRosterJson IS NOT NULL
             ORDER BY ServerId, ResolutionDeadlineUtc, ObservationId);
            """
        })
        {
            await using (var rebuild = connection.CreateCommand())
            {
                rebuild.CommandText = "ALTER INDEX ALL ON dbo.PlaytimeObservation REBUILD;";
                await rebuild.ExecuteNonQueryAsync();
            }
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = statement + """
                SELECT COALESCE(SUM(database_transaction_log_bytes_used), 0)
                FROM sys.dm_tran_database_transactions
                WHERE transaction_id = (SELECT transaction_id FROM sys.dm_tran_current_transaction)
                  AND database_id = DB_ID();
                """;
            measurements.Add(Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
            await transaction.RollbackAsync();
        }
        return $"eligible-insert:{measurements[0]}, excluded-insert:{measurements[1]}, clear-payload:{measurements[2]}";
    }

    private sealed record ExpiryEvidence(List<Guid> Rows, int Reads, string Plan);

    private sealed class ExpiryCommands : DbCommandInterceptor
    {
        public bool Enabled { get; set; }
        public string? GlobalSql { get; private set; }
        public List<string> ServerSql { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (Enabled && command.CommandText.Contains("[p].[ResolutionDeadlineUtc] IS NOT NULL", StringComparison.Ordinal))
            {
                if (command.CommandText.StartsWith("SELECT DISTINCT", StringComparison.Ordinal))
                {
                    GlobalSql = command.CommandText;
                }
                else if (command.CommandText.StartsWith("SELECT TOP", StringComparison.Ordinal))
                {
                    ServerSql.Add(command.CommandText);
                }
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
