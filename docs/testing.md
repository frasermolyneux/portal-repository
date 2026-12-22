# Testing with the Repository API Client

## CHECK constraint deployment stability

SQL Server expands CHECK predicates using `IN` into reversed `OR` expressions.
SqlPackage 170.6.60 treats these as different models and can repeatedly drop,
recreate and validate otherwise unchanged constraints. Keep these equivalent
predicates in their SQL Server-normalized form; do not suppress CHECK differences
or disable validation to avoid churn.

`maintenance\Test-CheckConstraintDeployment.ps1` builds the actual table models
in a temporary project, excluding Azure-only deployment scripts and full-text
objects, and publishes them to a uniquely named LocalDB database. It checks that
the constraints are trusted, an unchanged redeployment reports no CHECK changes,
and an intentionally changed predicate is detected. The SQL checks workflow
runs it when database source changes. Pre/post-deployment scripts still execute
during real publishes even when the schema report has no operations; review
their effects and the live deployment plan before a production release.

## Map rotation observation

[Rotation contracts and lifecycle boundaries](map-rotations.md) describe the V1
effective resolver and observation API. `MapRotationsControllerTests` and
`PublicMapExperienceTests` cover duplicates, per-entry modes, managed precedence,
explicit empty snapshots and the removal of history fallback.
`ObservedRotationConcurrencyTests` verifies ownership rechecks, concurrent
catalogue deduplication, cleanup and lost-commit acknowledgement retries against
isolated SQL Server. `MapRotationsTests` exercises HTTP serialization; client and
testing-package suites cover source-filtered reads and observed lifecycle guards.
`ObservedRotationCleanupTests` runs the real V1 typed client through RestSharp
against the current HTTP host, checking the JSON success envelope for both
deletion and no-op cleanup. It detects the empty-200/`NullContent` mismatch that
controller-only assertions cannot.

`FakeMapRotationsApi.SetEffectiveServerRotation` supplies explicit effective
responses for private-server consumers. Observation calls simulate source ownership,
refresh identity and timestamp conflicts; real catalogue/transaction behavior is
covered by the SQL tests rather than the fake. Observed fake snapshots use
`GameType.Unknown` because the fake has no server catalogue; their map IDs are
simulated and scoped to the server and case-insensitive map name.
On Windows, `PORTAL_TEST_SQL_SERVER` can select a separately created LocalDB instance
for these SQL fixtures; the default remains `(localdb)\MSSQLLocalDB`. Tests still
create and remove only their uniquely named databases. The caller owns starting
and removing any alternate instance.

## Rule execution read concurrency

`RuleExecutionReadConcurrencyTests` uses isolated SQL Server to verify consistent execution reads
against progress updates, player deletion, and Siege pruning. The SQL concurrency check runs these
cases. `EvidenceReadConcurrencyTests` verifies that an action claimed during a flow or search read
supersedes any stale not-run decision in that response.

```pwsh
dotnet test src\XtremeIdiots.Portal.Repository.Api.Tests.V1 --filter "FullyQualifiedName~RuleExecutionReadConcurrencyTests"
dotnet test src\XtremeIdiots.Portal.Repository.Api.Tests.V1 --filter "FullyQualifiedName~EvidenceReadConcurrencyTests"
```

## Profile archival coverage

Role claim creation, replacement (including an empty replacement) and permitted deletion
reconcile all active linked players through the existing system-tag projector, within the
profile lifecycle transaction/lock. Projection uses only system-generated claims and matches
game-scoped roles against each player's game; custom tags are left alone. Direct deletion of
system-generated claims remains rejected: sync revokes those roles through replacement.
Claim approval and owner unlink already use the same projector; forced unlink now removes
all system tags rather than only `verified-player`. Profile archival removes system tags,
and maintenance reconciliation remains available for historical repair.
`UserProfileControllerTests` covers immediate demotion/revocation across linked games and
role addition, without waiting for maintenance.

`FakeUserProfileApi` supports `ArchiveUserProfile` and
`GetUserProfileIncludingArchived`; default reads exclude archived profiles and
archived identifiers remain reserved. Its archive operation returns 200 for the
transition and 204 for a repeat, preserving the original metadata. Use
`RepositoryDtoFactory.CreateUserProfile`'s optional `archivedAtUtc`,
`archivedByUserProfileId` and `archiveReason` arguments to seed archived profiles,
or archive a seeded active profile through the fake.

`UserProfileArchivalTests` covers controller and HTTP behavior;
`UserProfileArchivalConcurrencyTests` verifies both orderings of archival versus
atomic claim replacement against real SQL Server. It uses an isolated LocalDB
database on Windows or an ephemeral SQL Server 2022 Docker container elsewhere,
and cleans up its database/container. Commit-fault tests inject failures before
commit and after a successful commit acknowledgement is lost, verifying original
archive responses, single notification creation, post-commit unlink auditing and
bounded retry-marker retention. The SQL tests share the `SqlServer` xUnit
collection with the post-deployment tag test to limit concurrent containers.

```pwsh
dotnet test src\XtremeIdiots.Portal.Repository.Api.Tests.V1 --filter "FullyQualifiedName~UserProfileArchival"
dotnet test src\XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1 --filter "FullyQualifiedName~UserProfileArchival"
```

## Chat occurrence effect coverage

`RuleOccurrenceEffectsTests` exercises the V1 claim and moderation-record routes over HTTP.
`RuleOccurrenceConcurrencyTests` uses isolated SQL Server to verify duplicate claims, atomic
cooldown reservation, and record linkage under concurrency. PR Verify includes the HTTP test,
and the SQL concurrency check includes the database tests.

```pwsh
dotnet test src\XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1 --filter "FullyQualifiedName~RuleOccurrenceEffectsTests"
dotnet test src\XtremeIdiots.Portal.Repository.Api.Tests.V1 --filter "FullyQualifiedName~RuleOccurrenceConcurrencyTests"
```

Chat evaluation attempts use an immutable producer-generated attempt ID. POST
`v1/game-servers/{gameServerId}/chat-evaluations` returns 201 for a new attempt,
200 for an identical retry and 409 for conflicting content. Evidence is redacted;
only configured stable matcher entry IDs may be supplied, never observed chat or
private input. The API cannot verify an entry ID's policy provenance. Evaluation
rows are deleted with their player and pruned after 30 days by the existing game
server event maintenance endpoint. Attempt-ID replay protection lasts only while
the row is retained; producers must not retry an expired or deleted attempt.

GET `v1/chat-evaluations` supports optional server, feature, occurrence, player and
UTC time filters. Results are ordered by recorded time descending then attempt ID;
continue using the last item's `recordedAtUtc` and `evaluation.attemptId` as
`beforeRecordedAtUtc` and `afterAttemptId`. Responses use `items` and `hasMore`.
GET `v1/game-servers/{gameServerId}/chat-occurrences/{occurrenceId}/effects`
returns the authoritative claims and outcomes, independently of evaluations.
A missing evaluation is unrecorded, not an inferred no-match or effect outcome.

`RuleChatEvaluationTests` covers validation, replay, discovery, retention and
deletion; `ChatEvaluationSqlTests` exercises conflicting concurrent attempts
and cursor paging with SQL Server GUID ordering. On Windows the SQL test helper
also accepts the optional `PORTAL_SQL_TEST_SERVER` alias for a dedicated LocalDB instance;
`PORTAL_TEST_SQL_SERVER` takes precedence when both are set.

The `XtremeIdiots.Portal.Repository.Api.Client.Testing` NuGet package provides in-memory fakes and factory helpers so consumer apps can test against `IRepositoryApiClient` without Moq or any mocking framework.

## Installation

```bash
dotnet add package XtremeIdiots.Portal.Repository.Api.Client.Testing
```

Add this to your test project only — it should not be referenced from production code.

## The Problem

The `IRepositoryApiClient` interface exposes 20+ versioned API surfaces:

```
IRepositoryApiClient
├── .AdminActions      (IVersionedAdminActionsApi)
├── .BanFileMonitors   (IVersionedBanFileMonitorsApi)
├── .ChatMessages      (IVersionedChatMessagesApi)
├── .Demos             (IVersionedDemosApi)
├── .GameServers       (IVersionedGameServersApi)
├── .GameServerStats   (IVersionedGameServerStatsApi)
├── .LivePlayers       (IVersionedLivePlayersApi)
├── .Maps              (IVersionedMapsApi)
├── .Players           (IVersionedPlayersApi)
├── .Reports           (IVersionedReportsApi)
├── .Tags              (IVersionedTagsApi)
├── .UserProfiles      (IVersionedUserProfileApi)
├── .ApiHealth         (IVersionedApiHealthApi)
├── .ApiInfo           (IVersionedApiInfoApi)
└── ... (more)
```

Without the testing package, each test needs extensive mock setup. Additionally, all DTO properties use `internal set`, so external consumers cannot construct DTOs with custom values.

## Unit Tests

Use `FakeRepositoryApiClient` as a direct replacement — no mocking framework needed:

```csharp
using XtremeIdiots.Portal.Repository.Api.Client.Testing;

[Fact]
public async Task MyService_GetsPlayer()
{
    // Arrange — configure canned responses
    var fakeClient = new FakeRepositoryApiClient();
    fakeClient.PlayersApi.AddPlayer(
        RepositoryDtoFactory.CreatePlayer(
            username: "TestPlayer",
            gameType: GameType.CallOfDuty4));

    var service = new MyService(fakeClient);

    // Act
    var result = await service.FindPlayer("TestPlayer");

    // Assert
    Assert.Equal("TestPlayer", result.Username);
}
```

### Game Servers

```csharp
fakeClient.GameServersApi.AddGameServer(
    RepositoryDtoFactory.CreateGameServer(
        title: "My Server",
        gameType: GameType.CallOfDuty4,
        hostname: "192.168.1.1",
        queryPort: 28960));
```

### Error Simulation

Each fake API supports error responses for testing failure paths:

```csharp
fakeClient.GameServersApi.AddErrorResponse(
    key: "get-server",
    statusCode: HttpStatusCode.NotFound,
    errorCode: "NotFound",
    message: "Game server not found");
```

### Request Tracking

Fake APIs use `ConcurrentDictionary<Guid, T>` backing stores, so you can verify state after operations:

```csharp
var server = RepositoryDtoFactory.CreateGameServer(title: "Test");
fakeClient.GameServersApi.AddGameServer(server);

var result = await fakeClient.GameServers.GetGameServer(server.GameServerId);
Assert.Equal(HttpStatusCode.OK, result.StatusCode);
```

### Reset for Test Isolation

Call `Reset()` to clear all fake state between tests:

```csharp
fakeClient.Reset(); // Clears all backing stores — fluent, returns FakeRepositoryApiClient
```

## Integration Tests (WebApplicationFactory)

Use `AddFakeRepositoryApiClient()` to replace the real client in your DI container:

```csharp
using XtremeIdiots.Portal.Repository.Api.Client.Testing;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.AddFakeRepositoryApiClient(client =>
            {
                client.PlayersApi.AddPlayer(
                    RepositoryDtoFactory.CreatePlayer(
                        username: "TestPlayer",
                        gameType: GameType.CallOfDuty4));
                client.GameServersApi.AddGameServer(
                    RepositoryDtoFactory.CreateGameServer(
                        title: "Test Server"));
            });
        });
    }
}
```

This removes all real repository service registrations (`IRepositoryApiClient` and all 20+ versioned API interfaces) and replaces them with fakes in a single call.

## Factory Methods Reference

All factory methods use named parameters with sensible defaults — only specify what your test cares about.

| Method | Returns | Key Parameters |
|---|---|---|
| `CreatePlayer(...)` | `PlayerDto` | `playerId`, `gameType`, `username` |
| `CreateGameServer(...)` | `GameServerDto` | `gameServerId`, `title`, `gameType`, `hostname`, `queryPort` |
| `CreateAdminAction(...)` | `AdminActionDto` | `adminActionId`, `playerId`, `type`, `text` |
| `CreateReport(...)` | `ReportDto` | `reportId`, `playerId`, `title` |
| `CreateBanFileMonitor(...)` | `BanFileMonitorDto` | `banFileMonitorId`, `gameServerId` |
| `CreateChatMessage(...)` | `ChatMessageDto` | `chatMessageId`, `playerId`, `message` |
| `CreateDemo(...)` | `DemoDto` | `demoId`, `gameServerId`, `title` |
| `CreateMap(...)` | `MapDto` | `mapId`, `gameType`, `mapName` |
| `CreateTag(...)` | `TagDto` | `tagId`, `name` |
| `CreateUserProfile(...)` | `UserProfileDto` | `userProfileId`, `displayName` |
| `CreateLivePlayer(...)` | `LivePlayerDto` | `livePlayerId`, `gameServerId` |
| `CreateGameServerStat(...)` | `GameServerStatDto` | `gameServerStatId`, `gameServerId` |

## Internal Test Projects

### API Unit Tests V1 (`Api.Tests.V1`)

Tests controllers directly using EF Core In-Memory provider for database isolation:

```csharp
// DbContextHelper creates a fresh in-memory database per test
using var context = DbContextHelper.CreateInMemoryContext();

// Seed test data
context.Players.Add(new Player { PlayerId = playerId, ... });
await context.SaveChangesAsync();

// Test controller as its API interface
var controller = CreateController(context);
var api = (IPlayersApi)controller;
var result = await api.GetPlayer(playerId, PlayerEntityOptions.None);

Assert.Equal(HttpStatusCode.OK, result.StatusCode);
```

Each test gets an isolated database via `Guid.NewGuid()` database names — no cross-test contamination.

### API Unit Tests V2 (`Api.Tests.V2`)

Same pattern as V1 — tests V2 controllers with in-memory EF Core.

### Client Tests V1/V2 (`Api.Client.Tests.V1`, `Api.Client.Tests.V2`)

Verify `RepositoryApiClient` construction and property wiring using Moq:

- Constructor stores all injected versioned API implementations
- No property is null after construction
- `ApiVersionSelector` and `RepositoryApiClientOptions` behave correctly

### Testing Package Tests (`Api.Client.Testing.Tests`)

Self-validates that the testing utilities work correctly:

- `FakeRepositoryApiClientTests` — all API properties return non-null instances; `Reset()` clears state
- `FakeGameServersApiTests` / `FakePlayersApiTests` — CRUD operations, error simulation, filtering
- `RepositoryDtoFactoryTests` — default values are sensible; custom values are respected
- `ServiceCollectionExtensionsTests` — DI registration replaces all real services

## API Integration Tests V1/V2

Full HTTP stack tests using `CustomWebApplicationFactory`:

```csharp
public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"TestDb_{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((context, config) =>
        {
            config.Sources.Clear();
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AzureAppConfiguration:Endpoint"] = "",
                ["sql_connection_string"] = "",
                // ... mock configuration values
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Replace SQL Server with In-Memory EF Core
            services.AddDbContext<PortalDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));

            // Replace authentication with test scheme
            services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                    "Test", options => { });
        });

        builder.UseEnvironment("Development");
    }

    public void SeedDatabase(Action<PortalDbContext> seedAction)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PortalDbContext>();
        context.Database.EnsureCreated();
        seedAction(context);
    }
}
```

`TestAuthHandler` provides canned authentication with `TestUser` / `ServiceAccount` role — no Azure AD dependency.

Test pattern:

```csharp
[Trait("Category", "Integration")]
public class AdminActionsTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public AdminActionsTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task GetAdminAction_ReturnsOk_WhenExists()
    {
        _factory.SeedDatabase(ctx =>
        {
            ctx.Players.Add(new Player { ... });
            ctx.AdminActions.Add(new AdminAction { ... });
            ctx.SaveChanges();
        });

        var response = await _client.GetAsync($"/v1.0/admin-actions/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
```

## Running Tests

PR Verify builds and the Dev/Prd deployment workflows run solution CI once, then
publish both API hosts from that Release build without rebuilding or restoring.
The .NET 10/.NET 11 unit results have one authoritative report; the existing
`test-results-XtremeIdiots.Portal.Repository.Api.V1` and
`test-results-XtremeIdiots.Portal.Repository.Api.V2` artifacts contain copies of
that same run (PR Verify also retains `test-results-src`).
PR Verify keeps its separate focused V1 and full V2 integration invocations and
reports; those are not replaced by the unit run.

Only non-draft source events publish the required `build-and-test` check and PR
test summary. Adding `deploy-dev` runs the build and tests under `Dev artifact
build` for same-run deployment artifacts. Adding `run-prd-plan` verifies the
existing source result without running tests, publishing artifacts or updating
the test summary. See the [PR event matrix](../README.md#route-to-live).

### Map-rotation consistency

`MapRotationsControllerTests` covers versioning, activation evidence, config-target
handover, safe unassignment, history retention, error clearing, and terminal
operation idempotency using synthetic in-memory data. The matching V1 HTTP tests
exercise the public routes without cloud or game-server dependencies.

Rotation versions advance once when ordered map IDs or game mode change, but not
for metadata-only edits. The map-ID content hash remains compatible. Activation
requires the current version to be synced; active confirmation additionally needs
the current activated version. Editing a config target requires an inactive,
non-busy assignment with no running operation on its server, and clears activation
confirmation without discarding map-file deployment evidence. Failed/uncertain
activation is not treated as inactive.

Ordinary assignment DELETE is metadata-only and never requests map-file deletion.
It requires inactive configuration and no in-progress operation. Removed assignments
and their operation history are retained for 90 days from unassignment or the latest
operation completion, whichever is later. Rotation deletion cannot bypass retention.
SQL mutations use retry-aware serializable transactions to serialize target
handover and deletion with other repository mutations; in-memory tests do not
simulate SQL locking or external side effects.
Assignment and operation creation keep stable IDs across transaction retries and
check for committed records before replaying. Repeated operation creation for the
same assignment, operation type, and non-empty Durable instance ID returns the
existing in-progress operation. A subsequent request after that operation ends
may start a new attempt without changing the prior operation's terminal history.
Exact operation IDs take precedence over Durable-key matches during a retry.
Rotation and assignment PATCH retries verify their saved update timestamp before replaying:
an unchanged committed result is returned directly, while an intervening mutation
is rejected instead of replaying stale activation or target evidence.
Unassignment/purge also verifies its invocation's committed result, so an internal
retry cannot turn successful removal into a retention error or not-found response.
Synthetic execution-strategy tests exercise lost-acknowledgement replays without
requiring SQL Server.
Historical removing/removed rows with active or uncertain configuration may still
record a deactivation operation and its confirmation without resetting their
unassignment timestamp. Removed rows cannot be reactivated or redeployed.
The sync unassignment status PATCH may confirm removal while its sole in-progress
Remove operation is awaiting completion; other in-progress operation types still
block removal. Ordinary DELETE and config-target edits have no such exception.

```bash
# Build the solution
dotnet build src/XtremeIdiots.Portal.Repository.slnx

# Run all tests
dotnet test src/XtremeIdiots.Portal.Repository.slnx

# Run specific test projects
dotnet test src/XtremeIdiots.Portal.Repository.Api.Tests.V1
dotnet test src/XtremeIdiots.Portal.Repository.Api.Tests.V2
dotnet test src/XtremeIdiots.Portal.Repository.Api.IntegrationTests.V1
dotnet test src/XtremeIdiots.Portal.Repository.Api.IntegrationTests.V2
dotnet test src/XtremeIdiots.Portal.Repository.Api.Client.Tests.V1
dotnet test src/XtremeIdiots.Portal.Repository.Api.Client.Tests.V2
dotnet test src/XtremeIdiots.Portal.Repository.Api.Client.Testing.Tests

# Filter by trait
dotnet test --filter "Category=Unit"
dotnet test --filter "Category=Integration"
```

## Adding New Tests

1. **New controller endpoint** — add a test in `Api.Tests.V1` or `V2` using `DbContextHelper.CreateInMemoryContext()` to seed data and test the controller method directly.

2. **New integration scenario** — add a test in `Api.IntegrationTests.V1` or `V2` using `_factory.SeedDatabase()` and make HTTP requests through `_client`.

3. **New DTO** — add a factory method to `RepositoryDtoFactory` with sensible defaults and optional named parameters. Add a corresponding test in `Testing.Tests`.

4. **New API surface** — add a fake implementation in `Testing/Fakes/` using `ConcurrentDictionary` for storage, register it in `ServiceCollectionExtensions.AddFakeRepositoryApiClient()`, and expose it on `FakeRepositoryApiClient`.

5. **Consumer app testing** — reference the `Api.Client.Testing` package and use `FakeRepositoryApiClient` for unit tests or `AddFakeRepositoryApiClient()` for WebApplicationFactory integration tests.
