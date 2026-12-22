using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using XtremeIdiots.Portal.Repository.Abstractions.Constants.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Interfaces.V1;
using XtremeIdiots.Portal.Repository.Abstractions.Models.V1.Playtime;
using XtremeIdiots.Portal.Repository.Api.Tests.V1.TestHelpers;
using XtremeIdiots.Portal.Repository.DataLib;
using XtremeIdiots.Portal.RepositoryWebApi.Controllers.V1;
using Xunit;
using Xunit.Abstractions;

namespace XtremeIdiots.Portal.Repository.Api.Tests.V1.Controllers.V1;

public partial class PlaytimeQuerySqlTests(ITestOutputHelper output)
{
    private const string IndexName = "IX_PlaytimeObservation_LatestRoster";

    [Fact]
    [Trait("Category", "SqlIntegration")]
    public Task LatestRoster_UsesCoveredSeekAndPreservesOrderingAndRetries() =>
        SqlServerTestDatabase.RunAsync(async connectionString =>
        {
            var capture = new LatestRosterCommand();
            await using var context = new PortalDbContext(new DbContextOptionsBuilder<PortalDbContext>()
                .UseSqlServer(connectionString).AddInterceptors(capture).Options);
            var servers = Enumerable.Range(0, 3).Select(i => new GameServer
            {
                GameServerId = Guid.NewGuid(),
                Title = $"Server {i}",
                Hostname = "host",
                BanFileRootPath = "",
                GameType = (int)GameType.CallOfDuty4
            }).ToArray();
            context.AddRange(servers);
            await context.SaveChangesAsync();
            await context.Database.OpenConnectionAsync();
            var connection = (SqlConnection)context.Database.GetDbConnection();
            var ddl = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PlaytimeObservation.sql"));
            var candidate = Assert.Single(Regex.Split(ddl, @"(?im)^\s*GO\s*$"),
                batch => batch.Contains($"CREATE INDEX [{IndexName}]", StringComparison.Ordinal));
            await context.Database.ExecuteSqlRawAsync($"DROP INDEX IF EXISTS [{IndexName}] ON dbo.PlaytimeObservation;");
            var now = DateTime.UtcNow;
            using var rows = BuildRows(servers, now);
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

            var baseline = new List<Evidence>();
            foreach (var server in servers)
            {
                baseline.Add(await Measure(connection, context.PlaytimeObservations.AsNoTracking()
                    .Where(x => x.ServerId == server.GameServerId && x.Kind == 4 && x.Outcome == 1)
                    .OrderByDescending(x => x.EventUtc).ThenByDescending(x => x.ProducerSequence)
                    .Take(1).ToQueryString()));
                output.WriteLine(baseline[^1].Plan);
            }
            await context.Database.ExecuteSqlRawAsync("ALTER INDEX ALL ON dbo.PlaytimeObservation REBUILD;");
            var baselineWrite = await MeasureInsert(connection);
            await context.Database.ExecuteSqlRawAsync(candidate);
            await context.Database.ExecuteSqlRawAsync("ALTER INDEX ALL ON dbo.PlaytimeObservation REBUILD;");
            var candidateWrite = await MeasureInsert(connection);
            var api = (IPlaytimeApi)new PlaytimeController(context);
            for (var i = 0; i < servers.Length; i++)
            {
                var observation = new PlaytimeObservationDto
                {
                    ObservationId = Guid.NewGuid(),
                    ServerId = servers[i].GameServerId,
                    GameType = GameType.CallOfDuty4,
                    Kind = PlaytimeObservationKind.ServerRoster,
                    EventUtc = now.AddSeconds(-30),
                    TimestampQuality = PlaytimeTimestampQuality.RosterSnapshotTimestamp,
                    RosterCompleteness = PlaytimeRosterCompleteness.Partial,
                    Roster = []
                };
                var accepted = await api.BatchObservations(new PlaytimeObservationBatchDto { Observations = [observation] });
                Assert.Equal(PlaytimeObservationOutcome.Accepted, accepted.Result!.Data!.Items.Single().Outcome);
                var sql = Assert.IsType<string>(capture.Sql);
                Assert.DoesNotContain("ResolvedRosterJson", sql, StringComparison.Ordinal);
                var after = await Measure(connection, sql, capture.ServerId, capture.ServerIdParameterName);
                output.WriteLine($"server={i}; latest-roster logical reads before={baseline[i].Reads}, after={after.Reads}");
                output.WriteLine(after.Plan);
                // The submitted roster predates all seeded roster evidence; the no-roster server now has one.
                if (i < 2)
                {
                    Assert.Equal(baseline[i].Ordering, after.Ordering);
                }
                Assert.True(after.Reads < baseline[i].Reads / 10, $"Logical reads: {baseline[i].Reads} -> {after.Reads}");
                Assert.Contains(IndexName, after.Plan, StringComparison.Ordinal);
                Assert.Contains("Index Seek", after.Plan, StringComparison.Ordinal);
                Assert.DoesNotContain("PhysicalOp=\"Sort\"", after.Plan, StringComparison.Ordinal);
                Assert.DoesNotContain("Lookup=\"true\"", after.Plan, StringComparison.Ordinal);
                var replay = await api.BatchObservations(new PlaytimeObservationBatchDto { Observations = [observation] });
                Assert.Equal(PlaytimeObservationOutcome.Duplicate, replay.Result!.Data!.Items.Single().Outcome);
            }
            output.WriteLine($"{rows.Rows.Count} synthetic rows; 1,000-row rolled-back insert log bytes before={baselineWrite}, after={candidateWrite}");
            await using var size = connection.CreateCommand();
            size.CommandText = $"SELECT SUM(used_page_count) * 8 FROM sys.dm_db_partition_stats WHERE object_id = OBJECT_ID('dbo.PlaytimeObservation') AND index_id = INDEXPROPERTY(OBJECT_ID('dbo.PlaytimeObservation'), '{IndexName}', 'IndexId')";
            output.WriteLine($"Filtered latest-roster index KiB={await size.ExecuteScalarAsync()}");
        });

    private static DataTable BuildRows(GameServer[] servers, DateTime now)
    {
        var rows = new DataTable();
        rows.Columns.Add("ObservationId", typeof(Guid));
        rows.Columns.Add("ServerId", typeof(Guid));
        rows.Columns.Add("GameType", typeof(int));
        rows.Columns.Add("Kind", typeof(byte));
        rows.Columns.Add("EventUtc", typeof(DateTime));
        rows.Columns.Add("ReceivedUtc", typeof(DateTime));
        rows.Columns.Add("TimestampQuality", typeof(byte));
        rows.Columns.Add("ProducerSequence", typeof(long));
        rows.Columns.Add("ResolvedRosterJson", typeof(string));
        rows.Columns.Add("PayloadHash", typeof(byte[]));
        rows.Columns.Add("Outcome", typeof(byte));
        rows.Columns.Add("IdentifiersRedacted", typeof(bool));
        for (var i = 0; i < 50_000; i++)
        {
            var server = i % 10 == 0 ? 1 : i % 10 == 1 ? 2 : 0;
            var kind = server == 2 || i % 3 == 0 ? (byte)1 : (byte)4;
            rows.Rows.Add(Guid.NewGuid(), servers[server].GameServerId, 2, kind,
                now.AddSeconds(-20 - i / 2), now, (byte)3, (long)i,
                "[]" + new string(' ', 512), new byte[32], (byte)(i % 7 == 0 ? 3 : 1), false);
        }
        foreach (var server in servers.Take(2))
        {
            foreach (var sequence in new long[] { 100_001, 100_002 })
            {
                rows.Rows.Add(Guid.NewGuid(), server.GameServerId, 2, (byte)4,
                    now.AddSeconds(-10), now, (byte)3, sequence, "[]", new byte[32], (byte)1, false);
            }
            rows.Rows.Add(Guid.NewGuid(), server.GameServerId, 2, (byte)4,
                now.AddSeconds(-5), now, (byte)3, 200_000L, "[]", new byte[32], (byte)3, false);
            rows.Rows.Add(Guid.NewGuid(), server.GameServerId, 2, (byte)1,
                now.AddSeconds(-5), now, (byte)3, 200_001L, "[]", new byte[32], (byte)1, false);
        }
        return rows;
    }

    private static async Task<long> MeasureInsert(SqlConnection connection)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT dbo.PlaytimeObservation
                (ObservationId, ServerId, GameType, Kind, EventUtc, ReceivedUtc, TimestampQuality, PayloadHash, Outcome, ResolvedRosterJson, IdentifiersRedacted)
            SELECT TOP (1000) NEWID(), ServerId, GameType, Kind, DATEADD(day, 1, EventUtc), ReceivedUtc, TimestampQuality, PayloadHash, Outcome, ResolvedRosterJson, IdentifiersRedacted
            FROM dbo.PlaytimeObservation ORDER BY ObservationId;
            SELECT database_transaction_log_bytes_used
            FROM sys.dm_tran_database_transactions
            WHERE transaction_id = (SELECT transaction_id FROM sys.dm_tran_current_transaction)
              AND database_id = DB_ID();
            """;
        var bytes = Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        await transaction.RollbackAsync();
        return bytes;
    }

    private static async Task<Evidence> Measure(
        SqlConnection connection,
        string sql,
        Guid? serverId = null,
        string? serverIdParameterName = null)
    {
        var messages = new List<string>();
        void OnMessage(object sender, SqlInfoMessageEventArgs args) => messages.Add(args.Message);
        connection.InfoMessage += OnMessage;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SET STATISTICS IO ON; SET STATISTICS XML ON; {sql}; SET STATISTICS XML OFF; SET STATISTICS IO OFF;";
            if (serverId.HasValue)
            {
                Assert.NotNull(serverIdParameterName);
                command.Parameters.Add(serverIdParameterName, SqlDbType.UniqueIdentifier).Value = serverId.Value;
            }
            await using var reader = await command.ExecuteReaderAsync();
            string? ordering = null;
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
                        ordering = string.Join("|", new[] { "EventUtc", "ProducerEpoch", "ProducerSequence" }
                            .Select(name => Convert.ToString(reader[name], CultureInfo.InvariantCulture)));
                    }
                }
            } while (await reader.NextResultAsync());
            var reads = messages.SelectMany(message => Regex.Matches(message,
                    @"Table 'PlaytimeObservation'.*?logical reads (\d+).*?lob logical reads (\d+)").Cast<Match>())
                .Sum(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                    + int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
            Assert.True(reads > 0);
            Assert.NotNull(plan);
            return new Evidence(ordering, reads, plan);
        }
        finally
        {
            connection.InfoMessage -= OnMessage;
        }
    }

    private sealed record Evidence(string? Ordering, int Reads, string Plan);

    private sealed class LatestRosterCommand : DbCommandInterceptor
    {
        public string? Sql { get; private set; }
        public Guid ServerId { get; private set; }
        public string? ServerIdParameterName { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("ORDER BY [p].[EventUtc] DESC, [p].[ProducerSequence] DESC", StringComparison.Ordinal))
            {
                Sql = command.CommandText;
                var parameter = Assert.Single(command.Parameters.Cast<DbParameter>(),
                    parameter => parameter.DbType == DbType.Guid);
                ServerIdParameterName = parameter.ParameterName;
                ServerId = Assert.IsType<Guid>(parameter.Value);
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
