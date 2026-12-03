# Player playtime roster freshness

`RosterCompleteness` records what the producer reported and remains immutable across retries. A source-Complete roster can infer player absence only when all of the following hold at the current processing attempt:

- The timestamp quality is `RosterSnapshotTimestamp`.
- The original `EventUtc` is not in the future and is no more than 120 seconds old.
- The roster has not been superseded by a later accepted roster.
- Every non-bot roster entry resolves to a canonical player; a known bot does not require one.

The 120-second limit is an operational safety cutoff aligned with the existing server-events staleness threshold, not a measured delivery-latency SLA. It is evaluated using processing time for both initial ingestion and identity-enrichment replays. An old or untrusted Complete roster is retained with its original completeness and event timestamp, and its identified entries may still provide positive presence evidence, but it cannot infer absences. A later replay outside the limit cannot apply a previously unapplied absence; it does not reverse an absence that was already reconciled while the roster was fresh.

When player deletion removes entries from a retained roster, replay can enrich the remaining entries but treats the roster as partial for reconciliation. The original source completeness remains unchanged; a redacted roster cannot establish absence.

The API logs a structured warning for Complete rosters that are superseded, identity-incomplete, untrusted, future-dated, or outside the freshness limit. The `GetTotals` coverage reports remain producer-reported drop counters; they are not a delivery-latency SLA. Consumers should treat stale-roster warnings and the resulting absence of roster-derived closures as a coverage gap, not as evidence of zero activity. The separate 24-hour event-correction window controls acceptance and replay eligibility; it does not make a roster fresh.

Expired retained roster payloads are cleared in batches of up to 250 per server per sweep. A backlog can therefore remain stored beyond its correction deadline until later sweeps; that deadline still governs replay eligibility.

## Latest-roster SQL access path

The stale-roster check reads only `EventUtc`, `ProducerEpoch` and
`ProducerSequence`, preserving its existing descending timestamp/sequence ordering.
`IX_PlaytimeObservation_LatestRoster` covers those fields for accepted server-roster
observations only (`Kind = 4`, `Outcome = 1`), with `ServerId` as its leading key.
It does not include roster JSON or change the correction, replay, transaction or
application-lock rules. Existing observation indexes remain in place.

The 2026-11-29 22:00-23:00 UTC Query Store interval attributed 956 regular
executions / 6,431.8 cumulative seconds and 13 approximately 180-second aborts
to the previous full-entity latest-roster query (plan 2871). Its regular
executions averaged 14,119.8 logical reads; the stored plan used a clustered
scan and sort, and Buffer IO dominated recorded waits. These overlapping
statement totals are not request durations or unique event counts. A bounded
read-only diagnostic over 209,802 production observations found that narrowing
the projection alone still scanned all rows, so the index is required as well.
The expiry-sweeper lookup separately had one approximately 180-second abort;
this latest-roster change does not remediate that access path.

`PlaytimeQuerySqlTests` applies the authoritative index DDL in a private SQL
database, checks the actual controller query's covered seek, ordering and duplicate
replay, compares logical reads with the former full-entity query, and records
index storage and rolled-back insert logging. CI preserves the synthetic plans
and measurements in `playtime-sql-evidence`.

Roll out through the normal DACPAC-before-host workflow, not an ad hoc production
index operation. Building the index scans existing observations and consumes
I/O, storage and potentially blocking time; accepted-roster inserts maintain an
additional index. Review isolated measurements and the SQL deployment plan before
release. Do not equate an isolated read reduction with a production latency or
failure-rate improvement: compare the same request/SQL metrics after deployment.
Lock holders behind the observed application-lock timeouts remain unproven.

## Expired-roster SQL access paths

`IX_PlaytimeObservation_RosterExpiry` contains observations with both a correction
deadline and retained roster JSON. Its keys are `ServerId`, `ResolutionDeadlineUtc`
and `ObservationId`: a server's oldest 250 expired observations can be sought in
batch order without sorting the observation table. The global `DISTINCT ServerId`
discovery scans this narrow index, including future deadlines, rather than the
wide observation rows. This intentionally uses one index for both paths; it is
not a deadline-leading global seek. Roster JSON is not copied into the index;
the bounded full-entity batch still needs clustered-key lookups. Clearing JSON
removes the corresponding index entry. Existing indexes are unchanged.

The 2026-11-30 22:00-23:00 UTC Query Store interval recorded a global discovery
abort at 180.010 seconds and a per-server batch abort at 180.790 seconds. Their
stored plans scanned the clustered observation table. Global discovery runs
before any server lock; each server batch runs inside its existing transaction
and application lock. The historical lock holder is unproven: neither hourly
aggregates nor these plans establish that an expiry query caused a lock timeout.
No query, expiry comparison, batch bound, transaction, lock or retry rule changes.

The isolated `PlaytimeQuerySqlTests` expiry cases compare global discovery and
full-entity batches with no, few and many expired payloads, including dominant,
minority and no-match servers, tied deadlines, cleared payloads, null deadlines
and future deadlines. They retain actual plans and logical/LOB reads, compare
results and batch ordering, exercise the actual sweeper across consecutive
batches, and record index storage plus rolled-back eligible/excluded inserts
and payload-clearing log bytes. These synthetic measurements are not production
latency, storage or throughput guarantees. Insert probes reuse the same IDs and
source rows and rebuild indexes before each rolled-back write, so random GUID
page splits from one probe do not contaminate the next layout.

Index creation scans existing observations and adds write, storage and potential
blocking cost; retained future payloads stay indexed until cleared. Use the
normal DACPAC release only after reviewing the **current production** deployment
report and generated script and receiving an explicit shared Repository SQL
release slot. A schema-only diff is insufficient: the normal publish also runs
pre-deployment duplicate-tag deletion and link-method normalization, and
post-deployment permissions, tag reassignment/deduplication and deletes,
notification seed updates, monitor/Siege
backfills, legacy `SiegeActions` removal and conditional full-text setup. These
scripts can change data even when the schema diff is empty. The deployment
action can retry the entire publish; do not enable data loss or treat those
scripts as an ad hoc remediation. This change is separate from the latest-roster
index and the CHECK-constraint deployment-churn fix.

## Coverage and identity

Coverage counters require a nonempty `Coverage.ProducerEpoch` matching the observation's `ProducerEpoch`, a `Coverage.ReportedUtc`, and nonnegative counters. The epoch and report timestamp are immutable on replay. Reports expose the latest producer-provided report or publish timestamp, which is not necessarily the counter capture time or repository receipt time.

Player deletion coordinates with concurrent playtime ingestion for the player's game, including servers created during deletion. It redacts retained observations; it does not prevent later unresolved events from carrying the same game-player identifier.

## Log and roster observations

`ParseTime` means the agent's wall-clock parse or read time, not a verified gameplay timestamp or proof that a log line was fresh. The repository uses that time as the practical join, leave or map boundary and retains its quality; buffered lines and clock differences can shift the result. Producers must retain the observation ID and immutable source fields, including read time, across retries. Events more than 24 hours late or over five minutes in the future are rejected.

Partial RCON rosters provide positive presence only. Repeated joins without a leave normally extend the existing session, including map re-entry; a leave followed by a join starts a new session. For CoD2, CoD4 and CoD5, the repository can split an open, uncorrelated read-time session when a delayed leave falls before an already accepted read-time join, using retained roster presence and later leave boundaries. If necessary roster evidence has expired, it logs a warning and preserves the existing session instead of reconstructing it. A gap over 15 minutes without presence can instead create a new inferred session. Missing log events, delayed lines, roster gaps and uncorrelated reconnects can still lead to incorrect or incomplete durations; sequence values are not proof that the source was complete.

## Current sessions

The service-account-only `POST v1/servers/{serverId}/playtime/current-sessions:batch` accepts `playerIds`, a nonempty list of up to 100 distinct canonical player IDs. It returns one entry per requested ID, in request order. Each entry has `playerId`, a string `status` (`Found`, `Unavailable`, or `Ambiguous`), and `session` only for a single valid open session that is not a known bot. An unknown server returns 404; invalid requests return 400.

The session includes its ID, server, game, optional connection correlation ID, start and last-confirmed UTC timestamps, observed seconds, nullable bot classification, and start timestamp quality. Observed seconds run only from the start to the last confirmed presence, including unknown-map time; they do not advance with wall-clock time. This interval interpolates between observations, and a missed disconnect and reconnect can go undetected. An open session or recent confirmation does not by itself prove a roster entry belongs to that connection. Consumers must independently establish freshness and connection continuity, and treat missing, ambiguous, stale or otherwise unverified matches as unavailable.

The per-player session endpoint retains its existing `MeasuredSeconds` meaning (known-map time); its additive `ObservedSeconds` and `LastConfirmedUtc` describe the full observed interval, including unknown-map time. Session list date filters select overlapping sessions; these fields are not clipped to the filter range. Known-bot durations remain excluded.

The service-account-only `GET v1/playtime/leaderboard?take=10` returns the global ranking across retained recorded sessions, with `take` from 1 to 100 (otherwise 400). It sums positive known-map segments per canonical player before truncating to whole seconds and ranks by measured seconds descending, then SQL Server uniqueidentifier order ascending. Players with less than one measured second are omitted. Known-bot sessions are excluded and unclassified sessions included; `unclassifiedPlayerSeconds` is the known-map unclassified portion, and `humanOnlyCoverage` is false if any positive unclassified duration contributed, even below one second. Entries contain the player ID, nullable current username, game type and these measures; an empty ranking returns 200. `trackingCoverage` is always `unknown`, and nullable `dataThroughUtc` is the latest accepted observation timestamp, not proof of complete coverage or a per-player watermark. These are retained recorded measurements, not lifetime totals; unknown-map time and deleted records are not included. The V1 client exposes `GetLeaderboard`.

In a single read-only production probe on 2026-12-03, the top-ten ranking returned in 2.656 seconds. The unindexed global observation maximum timed out at 30 seconds; computing the maximum of each server's latest accepted observation using the existing server/event index took 31 milliseconds. These isolated timings are not an API latency guarantee.
## Player activity summary

`POST /v1.0/analytics/players/{playerId}/activity` returns recorded player activity for an explicit list of caller-authorized `serverIds` and a UTC `[fromUtc, toUtc)` window of up to 90 days. Empty scopes stay empty; missing and deleted servers never contribute. The V1 API authenticates a trusted service account, not the interactive user. The caller must enforce the user's dashboard and server access, and set `includeChat` only after verifying the same player-game permission required to read the chat log. The repository restricts chat to scoped servers matching the player's game.

Daily buckets contain positive known-map playtime only; a missing day is not evidence of inactivity. `playtimeCoverage` is `unknown` for a valid scope or `unavailable` if no eligible servers remain. Unknown-map seconds are reported separately. Tracked sessions overlap the window through their recorded end or last confirmed time, and known bots are excluded from playtime and session metrics. Last observed evidence may precede the window. An authorized chat count is a count of retained rows, including commands or duplicate records; only locked history can contribute before `chatRetentionCutoffUtc`. No metric implies complete tracking history.

Chat counts for windows beginning within retention use the existing player/server covering index without reading the message row's `Locked` flag. Windows beginning before retention retain the locked-history predicate; the counting and permission rules are unchanged.

## Dashboard and server activity

The V1 dashboard home, dashboard server and server timeseries responses include an additive nullable `recordedActivity` list and `recordedActivityCoverage`. A null or absent list means the host does not provide this data; coverage is `unknown`. Each bucket reports distinct recorded players whose sessions overlap its clipped UTC window or start within it, recorded session starts and `observedSeconds`. Known bots are excluded; sessions of unknown bot classification are included. Starts are recorded session boundaries, which may be inferred, not a count of verified connections.

Dashboard home accepts `includeComposition=false` to omit the legacy sample-based composition and its queries; the response composition is null, while recorded activity remains populated. Omitting the parameter preserves the existing composition behavior. The SDK overload that accepts `includeComposition` also requires a cancellation token; the original overload remains unchanged.

Observed time is the clipped interval from session start to last confirmed presence for both closed and open sessions. It interpolates gaps between confirmations and includes unknown-map time; it is not the known-map measured playtime reported by player activity. The values are recorded evidence, not complete coverage: a zero does not establish that nobody played, and observed duration is not live occupancy. The legacy dashboard and server player trends use mutable recent-presence rows and should not be presented as historical activity. Dashboard composition and server map rotation use stat samples, not map plays or durations. The server overview's admin-action correlation is inferred from recent presence, not reliable server attribution.

## Aggregate analytics

The service-account Global, Game and Player analytics retain their existing fields for
compatibility. `UniquePlayers`, `ActivePlayers` and `ReturningPlayers` based on
`Players.LastSeen` describe records whose latest observation falls in the window, not
everyone active in a historical window. Recent-player timestamps are updated in place;
counts grouped by them, including the legacy Player session counts and geography, are
latest retained observations, not historical sessions or complete population coverage.
Global and Game player rankings count retained chat messages, not player activity;
the Game map breakdown counts server-stat samples, not map plays.

The shared chat analytics index extends the existing timestamp/locked index with
`PlayerId` and `GameServerId` as included columns. Existing keys and included chat
payloads are preserved, with no additional index or query hint. This covers the
Global/Game ranking inputs and server counts/rankings when the optimizer selects
it; server filtering is residual within the global time range, and Game filtering
still joins Player records. It does not make chat counts into session activity.

The pre-change read-only production inventory contained 915,897 chat rows and a
104.4 MiB timestamp/locked index. Two additional GUIDs imply about 28.0 MiB of raw
leaf payload before page overhead/occupancy. Seven-day global/server counts were
29,485/23,170 for one newly selected representative server, not every server.
Widening preserves the index count but adds insert/update/retention-delete work,
and deployment rebuilds the existing index. The isolated SQL regression test
applies the authoritative index DDL and compares one-, seven- and 30-day ranking
queries, plus the existing server `COUNT(*)` and full `PlayerId`/`Username`
projection for dominant/minority servers. Projected rows are compared independently
of order outside timed retrieval, without substituting SQL grouping or distinct
counts for the existing in-memory server summary. The test records total and
per-table logical reads (including LOB pages), index storage and rolled-back insert
log bytes. Full baseline/candidate XML plans are emitted into test output with
query, UTC window and server labels, retaining predicates, row counts, grants and
spill details for review in CI test artifacts. The isolated test exercises both
one-day-first and 30-day-first cached plans, using only its private database's
procedure cache. Read comparisons precede write probes; all chat indexes are
rebuilt to comparable layouts before each rolled-back append-insert probe.
Retrieval timings include plan
instrumentation, exclude result comparison/plan parsing, and are not production
latency evidence; the earlier production ranking measurements below predate this
index change.

In isolated SQL CI run `45975623925`, both frameworks preserved all projected
results and 72 full plans each. With 100,000 synthetic rows, Global total logical
reads fell from 1,508-1,509 to 10/51/206 pages for one/seven/30 days. Server
projection reads improved for both server scopes; existing server-count reads were unchanged.
The rebuilt index grew from 9,040 to 12,272 KiB, and 1,000-row append transaction
logging grew about 1.4% (roughly 2.51 to 2.545 MB). These are isolated measurements,
not production storage or throughput guarantees.

The sparse GameType 2 30-day ranking increased from 203-204 to 208 logical pages.
Reusing a one-day-first plan for 30 days caused new Global/Game sort spills with a
1,024 KiB grant; the Game retrieval rose from 5-7 to 65-100 ms. With a 30-day-first
plan, estimates closely matched the 13,393 scanned rows and neither query spilled. Timings
otherwise remained mixed. This demonstrates a logical-I/O benefit with a cached-plan
tradeoff, not a universal latency fix; other game distributions and production
end-to-end latency have not been established by this fixture.

Player overview adds nullable `observedPlayerRecords` (retained Player records with
`FirstSeen < toUtc`), `recordedPlayers` (distinct players with a recorded session
overlapping `[fromUtc, toUtc)`), and `sessionStarts` (recorded session starts in that
window). Per-game items add `observedPlayerRecords` for games already present in the
legacy latest-seen breakdown. These are player records, not accounts; deleted records
are absent and no bot classification exists on the Player record. Recorded session
metrics exclude known bots, include unknown bot classifications, and use the current
non-deleted server set; deleting a server can change historical totals. Sessions use the
recorded end or last confirmed time for overlap. The Player
timeseries adds per-bucket `sessionStarts`. Its and the overview's `trackingCoverage`
are `"unknown"`: neither a zero nor a missing observation establishes inactivity.
Additive fields are null when an older API does not provide them.

Game overview and Global/Game timeseries points add nullable `statsSampleCount`. Zero
means no samples, not zero occupancy; a positive count describes available samples,
not complete server coverage. Older APIs omit the field. Legacy comparison series have
no per-bucket sample availability indicator.

An alternative SQL-side bucketing approach was investigated but not adopted because
its database latency did not consistently improve. In a single read-only production
probe on 2026-11-27 over 24 hours, hourly SQL
aggregation returned 25 rows / 571 bytes for 3,053 stat samples instead of 3,053 rows /
39,821 bytes, 19 rows / 167 bytes for 3,197 chat messages instead of 3,197 rows /
28,867 bytes, and 21 rows / 179 bytes for 560 session starts instead of 560 rows /
5,669 bytes. The paired SQL calls took 675/1,163 ms, 37/57 ms, and 61/107 ms
(raw/grouped) respectively; these single calls do not measure API latency and do not
establish a latency improvement. Session starts use the current non-deleted server set.
In a seven-day probe of Global stats, the original timestamp-ordered query returned
25,612 rows / 333,389 bytes in 861 and 1,842 ms; hourly grouping returned 169 rows /
3,451 bytes in 1,000 and 5,023 ms. These two runs show lower transfer but slower,
variable database latency, not an end-to-end speedup.

The legacy chat-ranking queries and their previously observed 26.66/37.08 second
latencies are unchanged. In a separate bounded 24-hour production probe, the Game
ranking's equivalent join and player-ID subquery shapes took 80/310 ms and 42/291 ms
respectively, with the same sum of top-ten counts. This small, noisy sample does not
establish an improvement. Forcing the existing player/server covering index timed out
after 15 seconds for both Global and Game simplified rankings; adding an index would
need separate write/storage impact and SQL Server plan measurements.
In a seven-day actual-plan probe, both rankings used a clustered ChatMessages scan;
Global took 19.6 seconds and Game 1.8 seconds immediately afterward. Forcing the
existing timestamp index in separate single runs improved the one-day Global/Game
queries from 762/2,135 ms to 105/136 ms, but regressed the 30-day queries from
1,862/2,360 ms to 3,599/2,800 ms. These are isolated read-only measurements, not
reliable latency distributions; no index hint or range-based heuristic was adopted.
An alternative `OPTION (RECOMPILE)` probe took 57/313 ms for one-day Global/Game
queries versus 1,106/1,518 ms without it, and 1,783/5,345 ms for 30-day queries
versus 1,757/4,133 ms without it. These single executions do not establish a safe
general improvement, and applying the hint would require SQL Server-specific execution.
