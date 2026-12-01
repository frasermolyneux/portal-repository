# Universal rules contracts and protocol V1

The canonical serialized rule and catalogue contracts ship in
`XtremeIdiots.Portal.Settings.Contracts.V1`, under
`XtremeIdiots.Portal.Settings.Contracts.V1.Contracts.RulesEngine`. The portable matcher ships in
`XtremeIdiots.Portal.RulesEngine.V1` and references the settings contracts. Repository and
cross-process DTOs ship in `XtremeIdiots.Portal.Repository.Abstractions.V1`, under
`XtremeIdiots.Portal.Repository.Abstractions.Models.V1.RulesEngine`.

`RulesEngineCatalogueV1.Current` registers `vpn-protection`, `siege-mode`, and
`welcome-messages`. Protection features support `player.connected` and `player.ip-resolved`;
welcome starts only on `player.connected`. The canonical game
mapping is `CallOfDuty2=1`, `CallOfDuty4=2`, `CallOfDuty5=3`, and `CallOfDuty4x=24`; the catalogue
explicitly lists supported game types for every feature, trigger, condition, and action.

The server's configured game type is read from `GameServers.GameType`. Fresh integration and
runtime capability claims come only from the latest status snapshot written through
`IRuleConnectionBindingsApi`; the response keeps those sources separate and sets
`hasFreshStatus=false` with empty capability arrays when status is absent or expired. It never
infers capabilities from static RCON configuration. A fresh RCON capability is an executor
eligibility claim, not a guarantee that a UDP request will succeed.

Native actions declare alternative `executionProviders`. A provider is eligible when its game type
matches and all of its required capability IDs appear in the corresponding fresh source. The
CoD4x plugin provides `cod4x.player.drop`, `cod4x.chat.public`, and `cod4x.chat.private` on
CallOfDuty4x. The integration RCON adapter reports only `rcon.player.drop`, `rcon.chat.public`,
and `rcon.chat.private` for CallOfDuty2/4/5/4x when its effective configuration allows an attempt.
These are action-executor capabilities, not trigger-transport identifiers.

## Settings payloads

Global VPN:

```json
{
  "schemaVersion": 1,
  "featureId": "vpn-protection",
  "enabled": false,
  "rules": []
}
```

Server VPN override:

```json
{
  "schemaVersion": 1,
  "featureId": "vpn-protection",
  "enabledOverride": "Inherit",
  "inheritGlobalRules": true,
  "rules": [],
  "ruleOverrides": []
}
```

Global Siege uses the global shape with `featureId: "siege-mode"` and an additional
`durationMinutes` integer. A Siege server override uses the server shape with
`featureId: "siege-mode"` and may specify an independent `durationMinutesOverride` integer.
Both features are disabled by default and have no default executable rules.

`enabledOverride` only controls effective feature enablement. `inheritGlobalRules` independently
controls rule inheritance. When true, global rules are kept in configured order after same-ID
overrides, then local server rules are appended in their configured order. When false, only local
rules are effective and global rule overrides are ignored. Effective rules receive contiguous
zero-based `order` values. A rule override may replace `enabled`, `condition`, `actions`, or
`afterMatch`; omitted fields inherit from the global rule.

`RuleDefinition` is `{ id, enabled, order, condition, actions, afterMatch }`, where
`afterMatch` is `StopProcessingRules` or `ContinueToNextRule`. A condition is either a group
`{ groupOperator: "And"|"Or", conditions: [...] }` or a leaf
`{ conditionId, parameters: { ... } }`. Actions are
`{ id, typeId, parameters: { ... }, dependsOnActionIds: [...] }`. Group depth is limited to 8,
with at most 100 condition nodes per rule and 32 ordered actions per rule.

The catalogue defines these condition parameters:

| Condition ID | Parameter | JSON type | Values/constraints |
|---|---|---|---|
| `vpn.intelligence` | `signal` | string | VPN signal ID from `VpnProtectionSignal` |
|  | `operator` | string | `Equal`, `NotEqual`, `GreaterThan`, `GreaterThanOrEqual`, `LessThan`, `LessThanOrEqual`, `Contains`; effective operators depend on signal type |
|  | `expectedValue` | string | Required, max 256 characters |
| `player.tags` | `tags` | string array | Tag IDs (GUID strings) selected from the tag registry |
|  | `operator` | string | `ContainsAny`, `ContainsAll`, `ContainsNone` |
| `player.first-seen-guid` | `operator` | string | `IsNew`, `IsKnown`, `Before`, `After`, `WithinAge` |
|  | `value` | string | ISO date-time or duration; required by date/age comparisons |
|  | `referenceScope` | string | Required: `ObservedHistory` for VPN or Siege; `SiegeBaseline` for Siege only |
| `player.first-seen-ip` | same as GUID |  | IP identity is cross-game |
| `player.profile-age` | `operator` | string | `LessThan`, `LessThanOrEqual`, `GreaterThan`, `GreaterThanOrEqual` |
|  | `duration` | string | Required duration |

Action parameters are:

| Action type ID | Parameter | JSON type | Constraints |
|---|---|---|---|
| `moderation.observation` | `reason` | string | Required, max 512 characters |
|  | `postToForums` | boolean | Optional |
| `player.kick` | `reason` | string | Required, max 256 characters and 256 UTF-8 bytes; C0/DEL control characters rejected |
| `moderation.kick-with-record` | `reason` | string | Required, max 512 characters and 256 UTF-8 bytes; C0/DEL control characters rejected |
|  | `postToForums` | boolean | Optional |
| `moderation.temporary-ban` | `durationMinutes` | integer | Required, 1–525600 |
|  | `reason` | string | Required, max 512 characters |
|  | `postToForums` | boolean | Optional |
| `moderation.ban` | `reason` | string | Required, max 512 characters |
|  | `postToForums` | boolean | Optional |
| `message.public`, `message.private`, `message.private-tagged` | `message`, `messages` | string, string array | At least one nonempty item; single string first, then list; max 100 list items, 16384 characters/item; controls rejected |
| `message.private-tagged` | `recipientTags`, `recipientTagMatch` | GUID string array, string | Nonempty unique tag IDs; `Any` or `All`; audience is connected players on the same server |

Native kick reasons retain a 256 UTF-8 byte limit. Message source text is segmented after
rendering using an explicitly supplied channel budget, not the old 256-byte source ceiling.
Prepared CoD4x plugin chat commands are individually capped at 149 UTF-8 bytes, including colour
carry, based on the client's 150-byte/NUL-terminated chat buffer. The compatible plugin applies
literal framing internally to prevent localization expansion before that copy. Other transport
budgets must account for their actual client, prefix, encoding, escaping, and envelope limits;
neither an RCON buffer size nor an API validation limit proves a display limit.
Record-producing kick reasons retain a 512-character UI
limit but are additionally capped at 256 UTF-8 bytes because they are also sent to the native drop
effect.

RCON provider message parameters additionally declare `AllowedCharacterSet=RconSafePrintableAscii`:
nonblank printable ASCII U+0020–U+007E, at most 256 bytes, excluding semicolon, quote, and
backslash. The RCON drop provider does not accept a reason; a nonempty native drop reason is
unsupported by that adapter. RCON dispatch is UDP and does not confirm that the game applied it.

`postToForums` exists only for actions that produce a moderation record. Unknown condition and
action type IDs, extension properties, and extra action parameters are retained on read/write. An
unknown condition evaluates to Unknown; an unknown action type is recorded as `SkippedUnsupported`.
Known parameter values are validated against the catalogue.

## Matching and action execution

The portable API consists of `RuleMatcher.EvaluateCondition` and `RuleMatcher.Plan`, with
`IRuleConditionResolver.Resolve(condition, context)` and
`IRuleSetProvider.GetEffectiveRuleSetAsync(context, cancellationToken)`. Only a True condition
matches. AND is false-dominant and OR is true-dominant; otherwise the result is Unknown. Empty or
malformed groups and missing leaves evaluate Unknown. Unknown and unavailable conditions never
act.

The matcher plans actions in configured order. Unsupported actions are skipped individually;
actions depending on a skipped/failed action are skipped as `SkippedDependency`; independent
actions remain eligible. After a matched rule, `StopProcessingRules` ends that feature's rule
processing even when all its actions were skipped. Other features continue independently.

The logical effect identity is SHA-256 over game-server ID, connection ID, feature ID, optional
Siege session ID, rule ID, and action ID. Trigger ID, trigger occurrence ID, and rule-set revision
are evidence, not deduplication components. The same action cannot be replayed by a later
IP-resolution trigger or configuration revision on the same connection. The durable feature cursor
is keyed by game-server ID, connection ID, feature ID, and optional Siege session ID. Repeated starts
return the original frozen trigger/rules and cursor, even when the observation occurrence or current
configuration changes; a different runtime/player/slot identity for that connection conflicts.
Execution-start controller validation failures return HTTP 400 with the established `ApiResponse` error
envelope, code `INVALID_REQUEST`, and a fixed field-specific message. The same message is logged
at Warning as `ValidationReason` on the correlated Repository request. These diagnostics do not
include submitted player identities, IP addresses, frozen rules, or waiting-reason values.
Earlier request-binding and automatic model-validation failures (such as an empty body or
malformed JSON) retain the framework validation response and do not reach this warning log.
Coordination timing remains relative to `Trigger.OccurredAtUtc`: due time is within 0-60 seconds,
expiry is strictly after due time and no more than 900 seconds after occurrence. A welcome
execution requires `player.connected`; validation does not permit starting it on `player.ip-resolved`.
Frozen trigger/rules, decision, and execution cursor are stored before an action is claimed. A pending
remote result blocks only its feature execution until correlated outcome continuation.

`ClaimAction` returns HTTP 201 only when that request creates the durable action claim.
An existing claim returns HTTP 200 without advancing the execution version or authorizing another
dispatch. This distinction also applies to DryRun and Observation claims, whose `shouldDispatch`
is false even when newly created. Callers must inspect the status rather than infer ownership from
version changes. `shouldDispatch` authorizes only a new, unexpired Enforce native effect; it is not
a general claim-ownership flag. Outcome updates continue to return HTTP 200.

`UpdateProgress` returns HTTP 409 with `errors[0].code = "RULE_EXECUTION_STALE_VERSION"`
when the execution's version does not match `ExpectedVersion`, after acquiring its execution lock.
The rejected request does not update the execution. Lock acquisition failures and other conflicts
remain HTTP 409 without that code; no transient or unclassified conflict is labelled stale.
Callers must reread the execution and reconcile rather than resubmit the same stale mutation.

The V1 typed progress client suppresses HTTP retries only for a 409 containing a single error with
that exact code in a valid error envelope. It still throws `ApiHttpRequestException` with status
409 and the structured error response. Missing, unknown, mixed, duplicate-property or malformed
reasons retain the shared retry policy, as do lock contention, older providers, 429/5xx responses,
and every other typed operation. Cancellation and exhausted-retry behavior are unchanged.

Roll out the shared client's request-scoped retry capability first, then the Repository provider,
then the compatible Repository typed-client package, and finally consuming applications. An old
typed client keeps its existing retry policy against the new provider; a new typed client keeps
default retries against an older provider that lacks the explicit stale-version code.

`DecisionSnapshotJson.contextTrigger` may hold the latest complete trigger envelope plus
`contextObservedAtUtc`. This continuation context may be `player.connected` or `player.ip-resolved`;
its server, game, connection, player GUID, slot, connection generation, and runtime identity must match
the immutable original trigger. Its observation and occurrence IDs must be nonempty, and its UTC
occurrence time must not predate the original or exceed the current time by more than 30 seconds.
Runtime capabilities may reflect the latest proven observation. Claims use the persisted context
occurrence/trigger when present and otherwise the original trigger; the execution's original trigger
is never replaced.

`UpdateProgress` validates any proposed continuation context against the immutable original trigger.
While a claimed or dispatched action is pending, it accepts only a changed decision snapshot with
the current expected version and unchanged rule index, action index, execution state, and fact
snapshot. This metadata-only update preserves the in-flight command and cursor while allowing a
newer trigger context to be used for subsequent actions after the pending result is recorded.

The claimed logical `ActionTypeId` and `ParametersJson` are resolved from the frozen rule/action at
the submitted cursor after validating the correlation's rule and action IDs. The native
`RuleActionCommand.Effect` is stored separately and must match the catalogue action's native effect;
it is not substituted for the logical action type or its frozen parameters.

## Evaluation evidence and chat occurrence effects

Connection executions may include nullable, schema-versioned `evaluationEvidence`. Node evidence
distinguishes matches, nonmatches, skipped/not-reached nodes, failed checks, and genuine Unknown;
action decisions distinguish NotRun and Skipped. A missing historical value is not a nonmatch.
Evidence is bounded, references frozen rule/condition/action coordinates, and contains reason/source
codes rather than chat or other private text. A real action claim supersedes a prior NotRun or Skipped decision.
Search and flow projections omit decisions superseded by actions returned in the same response, even
when a claim lands between their separate reads; those projections are not otherwise a full snapshot.
Unknown evidence schemas and enum values are exposed as unsupported/unrecognized, never as success.
The connection execution endpoint does not accept chat triggers and is not a chat-evaluation ledger.

For new chat effects, `ClaimOccurrenceEffect` posts to
`v1/game-servers/{gameServerId}/chat-occurrences/{occurrenceId}/effects`. Preview and dry-run do
not call it. The claim freezes player, feature/rule/action coordinates, action type, rule-set
revision, Enforce mode, and optional cooldown policy/duration. It stores no chat, dynamic message,
reason, or payload hash. Only HTTP 201 `Acquired` grants one dispatch; HTTP 200 `AlreadyClaimed`
or `CooldownSuppressed`, HTTP 409, or an unknown response never grants dispatch. A changed stored
safe field conflicts; matching safe fields do not prove that private or dynamic payloads match.
The cooldown reservation and effect record commit together. An uncertain dispatch retains both;
a lost claim response or crash can prevent an action, but never authorizes a blind retry.

`RuleOccurrenceEffectIdentity.Create` produces lowercase SHA-256 hex over UTF-8 bytes for the ASCII
prefix `portal-rule-occurrence-effect-v1\n`, the lowercase server GUID in `N` format and LF, then
the lowercase occurrence GUID in `N` format and LF. Append feature ID, rule ID, and action ID in
that order, each as a four-byte unsigned big-endian UTF-8 byte length followed by its exact UTF-8
bytes. Identifiers are case-sensitive and are not Unicode-normalized; they must be nonblank,
trimmed, valid Unicode and at most 64, 128, and 128 UTF-16 code units respectively. They must not
contain private message content. Indices, player, action payload, and revision are not identity
inputs. For server `00112233-4455-6677-8899-aabbccddeeff`, occurrence
`ffeeddcc-bbaa-9988-7766-554433221100`, feature `chat-moderation`, rule `new-player`, and action
`nudge`, the ID is `0bbdea94e2b9071310903237f5b610acb90ab486861c66594aaa6f2d3c78f81a`.

For a claimed record-producing action, `EnsureOccurrenceAdminAction` atomically creates and links
one observation or kick record per occurrence. Bans instead link an existing active same-player
ban obtained through the existing ban-reuse path. A repeated record request returns the linked
record without granting dispatch; deleting that record leaves a marker preventing recreation.
Record existence is not proof of game enforcement. Outcome writes accept `Dispatched`, `Failed`,
and `OutcomeUnknown`, not `Applied` for an external effect. `Dispatched` means transport accepted
the submission, not that a player saw it or the server applied it. For new chat-moderation observation
and kick records, existing V1 admin-action responses retain source `Automation` and the rule ID but
expose a null `automationFeature` rather than extending the V1 enum. The occurrence response links
the record by `adminActionId` and identifies `claim.featureId` as `chat-moderation`. Existing
feature filters continue to select their original features; they do not select these new records.
Consumers that assume every automated action has a non-null feature must handle the null value.
The database uses a reserved internal marker to satisfy its automation-metadata constraint.

The endpoints require the existing service-account role; claims also require an active server and a
player of the same game type. They do not prove that the occurrence belongs to that player or that
the player is currently connected. Producer authorization and live-target checks remain separate.
Deleting a player also deletes that player's claims and cooldowns, so replay after recreating the
player is no longer protected by those records.

The effect ledger is not a paid-analyzer cache. Legacy observation and provider error handling
remain independent of its availability: at most one analyzer call per processing attempt may be
shared across rule paths; later delivery attempts can retry unresolved checks as before. No new
freshness cutoff or unproven effect-retention expiry is implied by these contracts. Callers must
handle missing occurrence IDs through the existing legacy path.

### Staged literal matching

`ChatLiteralPolicy` describes separate opt-in local word or nudge checks; it does not enable them
or replace the existing Content Safety path. Each entry has a stable ID, literal phrase, `Phrase`
or `WholeWord` mode, and its own literal exceptions. `literal-v1` normalizes input and literals
with FormKC and compares using OrdinalIgnoreCase without collapsing whitespace. Phrase matches
are contiguous substrings. Whole-word boundaries use Unicode scalar values, treating letters,
digits, and combining marks as word characters. An exception suppresses only matches fully
contained within its own contiguous phrase; another occurrence can still match.

Policies allow at most 128 entries and 16 exceptions per entry. A literal is at most 512 UTF-16
code units before normalization and 128 afterwards; the 8192-unit normalized total includes all
entry and exception literals. Invalid Unicode or unsupported versions and modes fail validation.
Messages exceeding 10000 UTF-16 units before or after normalization, or containing invalid Unicode,
produce Unknown, not a clean nonmatch. Unknown version and mode strings remain round-trippable.
A missing or null rule-override condition inherits the global condition; a supplied condition
replaces it entirely. Its policy is required, and an empty entry list is an explicit nonmatch.
The optional `message.private` cooldown is `{ policyId, durationSeconds }`; `durationSeconds`
must be positive and `policyId` must be 1–128 ASCII letters, digits, or `._-:+`, matching the
occurrence claim API.

## Welcome, templates, and prepared delivery

New welcome documents use **`welcomeRules`**, not legacy `welcomeMessages`, with
`WelcomeRulesSettingsDocument` / `WelcomeRulesServerSettingsDocument` in `Contracts.WelcomeMessages`.
They use the normal feature envelope, are disabled by default, and accept only messaging actions.
Legacy documents are not migrated or reinterpreted. The new namespace requires an explicit
`featureId: "welcome-messages"` on the wire. The Events cutover owns disabling/removing old
configuration and retiring old delayed work before enabling recreated rules.
The old welcome settings DTOs, validator and flat token catalogue are removed in package
version 5. Dynamic configuration storage does not delete or convert legacy documents.

The explicit `always` leaf has empty parameters and matches everyone; a missing condition or
empty group still means Unknown. Welcome first-match planning defers at an indeterminate stopping
rule instead of selecting a lower catch-all. Other features preserve their existing matcher
behavior; the delegate overload can opt into this using `deferOnIndeterminate: true`.

Feature `timing` is `{ connectionDelaySeconds: 5, freshnessSeconds: 120 }` by default.
Server feature, rule, and rule-override timing have nullable fields. Use
`FeatureRuleSetMerger.Merge(global, server).Timing.Apply(effectiveRule.Timing)`: server feature
fields overlay global feature fields, then rule-specific fields win, with same-ID server rule
overrides overlaying global rule timing. Delay is 0–60 seconds; freshness is greater than delay
and at most 900 seconds. The merger rejects an invalid effective combination.

`RuleActionDefinition.templateParameters` opts individual catalogue-approved text parameters into
rendering. An empty list preserves literal strings, including braces. `supportsTemplates` and
`supportsMessageList` are parameter metadata; `messages` has type `string[]`, and opting it in
renders each item without joining them. IDs, durations, flags and arbitrary JSON cannot opt in.
Template validation is separate from rendered-output constraints.

`RuleTextTokens.Definitions` declares canonical registered token keys, label/group, description,
type/format, required sources, sample, fallback, sensitivity, and availability. The typed
`RuleTextValues` records expose only approved facts; no reflection or path traversal is used.
`RuleTextRenderer.Parse` discovers required sources; `Render` is one-pass and case-insensitive,
accepts `{{` / `}}` escapes, and never reparses inserted values. Unknown/malformed tokens fail
explicitly. Missing values use declared fallbacks plus diagnostics; numeric zero and boolean
false remain real values. `CreateSampleValues()` is preview-only; `new RuleTextValues()` previews
missing data. Runtime callers must hydrate only required source groups and retain lookup diagnostics.

`MessagePreparation.Normalize(message, messages)` preserves the legacy append convention.
`Prepare(message, messages, MessageChannelBudget)` validates the entire batch before returning
fragments. Budget metadata includes provider/channel/game/evidence, payload bytes and reserved
prefix bytes; optional `RejectDoubleQuotes` / `RconSafePrintableAscii` policies reject unsafe
provider inputs without escaping or stripping them. UTF-8 and CoD colour escapes remain atomic;
active colour is carried within the next fragment's budget, whitespace is preserved, and each
logical item is completed before starting the next. Results expose zero-based item/fragment
indices, text, UTF-8 bytes and total payload bytes. No production budget is assumed by the helper.
Reasons are never split into multiple moderation operations.

The opt-in `Prepare(message, messages, budget, firstFragmentHeader, continuationBudget)` overload
adds the complete header only to the first fragment of each item. `Items` still contains the original
bodies; header bytes and any colour carry are included in each fragment's text and byte count, while
the applicable budget's reserved transport prefix remains separate. The continuation budget defaults
to the first budget; both must use the same `UseCodColorCodes` value. The first fragment must contain
a non-whitespace body character other than a colour escape. A blank/colour-only body reports
`MessageBodyRequired`, and a header plus first body character that cannot fit reports `BudgetTooSmall`.
Header validation errors have a null item index. Any error returns no fragments. Existing three-argument
preparation and already-frozen plans remain unchanged.

Additional `IRuleExecutionsApi` methods:

- `PrepareAction(server, execution, PrepareRuleActionDto)` posts to
  `.../rule-executions/{execution}/prepared-actions`. It atomically freezes
  `resolvedParametersJson`, an optional complete `audienceSnapshot`, and exact ordered `commands`.
  Repeated preparation returns the winner, never newly rendered values.
- `GetConnectionExecutions(server, connection)` reads
  `.../rule-connections/{connection}/executions`, including protection states and actions.
- `GetTaggedAudience(server, { tagIds, match })` posts to `.../rule-tagged-audience`.
  It combines fresh shared connection status/bindings with authoritative current player tags.
  `available=false` or `partial=true` is not an empty audience. Power/admin enablement is irrelevant.

Executions expose frozen `preparedActions` and optional durable `coordination`
`{ dueAtUtc, expiresAtUtc, predecessorExecutionIds, waitingReason }`. Once supplied, this scheduler
envelope and its predecessors cannot be reset by a retry or progress update; it may be initialized
after selection when unavailable at Start. `Waiting` is a persisted state. Each prepared welcome
plan separately exposes `ruleCoordination`, derived from the frozen effective feature/rule timing
and original connection time. This permits continuing rules with different overrides without
changing another rule's window. Trigger-addressed preparation/claims require execution coordination,
but use the selected rule's due/expiry rather than an execution-default window. Events admits the
relevant protection evaluations before starting welcome and persists their IDs.
Trigger-addressed welcome claims wait for due time and terminal predecessors,
including any additional protection execution admitted after the captured predecessor set.
Additional terminal, clear evaluations do not permanently block delivery.
Claims remain blocked by claimed/dispatched/applied/uncertain enforcement. Independently addressed
tagged alerts do not wait behind those trigger prerequisites.

Prepared commands keep the original top-level trigger identity and correlation. Only
`PrivateMessage` may carry `recipientTarget`, containing a separate same-server runtime,
connection UUID/generation, GUID and slot. The compatible executor must recheck that recipient
before every fragment; moderation never permits recipient retargeting. Capability requirements
are `cod4x.chat.private.recipient` plus `cod4x.chat.fragments` for the plugin, or
`rcon.chat.private.recipient` for Integration. Unsupported runtimes must not broadcast or fall
back to the trigger. Polls may carry a runtime descriptor for independently addressed continuation.

Each child has `deliveryIdentity`
`{ parentLogicalEffectId, recipientConnectionId?, messageIndex, fragmentIndex }`; call
`ToLogicalEffectId()` for its stable lowercase SHA-256 ID. `ClaimAction` accepts only an exact
frozen child command and requires earlier fragments for that recipient to have completed.
Outcomes still select by parent action ID **and** child logical-effect ID, so a failed/retried
recipient or fragment cannot replay another. `preparedActions` reports derived aggregate outcome,
detail and completed/total fragment counts. An available, complete empty tagged audience freezes
an empty plan and reports `Applied` / `No recipients.` without a synthetic native command.
Advance that parent using normal progress. Partial/uncertain delivery is never whole-message
success. A terminal `OutcomeUnknown` permits the next ordered fragment without replaying the
uncertain fragment or relabelling it `Applied`. A failed/stale/skipped preceding fragment permits
only terminal no-dispatch continuation for that recipient.

For an exact frozen child, `ClaimRuleActionDto.terminalOutcome` may be `Stale`,
`SkippedDependency` or `SkippedUnsupported`, with optional `terminalDetail` (maximum 1024
characters). This atomically records the terminal child and returns `shouldDispatch: false`,
an incremented execution version and `Evaluating` state; no outcome update is needed.
It preserves fragment ordering and the global one-in-flight constraint but does not require
dispatch eligibility, so expiry, disconnect or protection after preparation cannot strand the
remaining plan. Ordinary claims still enforce all delivery prerequisites.

For single/record actions, `ClaimRuleActionDto.resolvedParametersJson` freezes rendered values.
Only explicitly opted-in fields may differ from frozen source parameters. The claimed
`ParametersJson` is authoritative for native reasons, moderation records and forum publication;
templated moderation text must equal that frozen reason. Retries consume the persisted winner.
Prepared native strings must never be split or rendered again after claim. Direct endpoints retain
their documented transport semantics; durable deduplication is not proof of player receipt.

Upgrade the Repository API client together with its abstractions to consume the new delivery
methods. Default interface implementations preserve older client startup and existing methods,
but explicitly throw `NotSupportedException` when a new delivery method is unavailable.

### Execution discovery and diagnostics

`IRuleExecutionsApi.SearchRuleExecutions(RuleFeatureExecutionQueryDto)` uses
`GET v1.0/game-servers/{gameServerId}/rule-executions`. Server and feature are required;
`fromUtc` is inclusive and `toUtc` exclusive over execution creation time. `skipEntries` defaults
to zero and `takeEntries` to 20 (maximum 100). Results are newest first with execution ID as the
tie-break, using the existing collection/pagination envelope. They include waiting, stopped and
no-action executions, full coordination, prepared fragment plans and child outcomes. The server,
feature and creation-time query has a matching database index.

`IRuleExecutionsApi.SearchRuleExecutionAudit(RuleExecutionAuditQueryDto)` uses service-account
`GET v1.0/rule-executions/audit` for a generic cross-server, cross-feature feed. Server and feature
filters are optional; optional time bounds must be explicit UTC, with an inclusive lower and
exclusive upper bound. The optional `matchStatus` filter combines with server and feature
filters before counts and pagination. Ordering, page limits and count semantics otherwise match
execution discovery.
The response contains typed execution, action, preparation and diagnostic summaries, including
fragment counts and indices, but excludes raw rule snapshots, command payloads, recipient targets
and trigger IP addresses. The nullable coordination summary contains due/expiry times and only
exposes a waiting reason while the execution is waiting. Portal must enforce senior-admin access
to its audit UI independently.

`RuleExecutionAuditDto.MatchStatus`, also returned in the flow's execution summary, is
`Unknown`, `Matched` or `NoMatch`. `Matched` requires a producer-observed aggregate true
condition. `NoMatch` requires a completed evaluation of at least one enabled rule with an
explicit false result for every enabled rule. Expired, unknown or unevaluated rules prevent a
`NoMatch` result. Historical records and executions without sufficient typed evidence remain
`Unknown`; action outcomes, diagnostic absence and producer-local snapshots are not inferred.
The status describes evaluation, not action delivery.

Producers record non-unknown `MatchStatus` on `UpdateRuleFeatureExecutionProgressDto` together
with their decision snapshot under the same optimistic version check. `NoMatch` may only be
recorded when completing the execution. Omitted, null or `Unknown` status preserves existing
evidence; `Matched` cannot be replaced with `NoMatch`. Action receipt updates preserve the
status and do not themselves establish a match.

`IRuleExecutionsApi.GetRuleExecutionFlow(executionId)` uses service-account
`GET v1.0/rule-executions/{executionId}/flow` and returns 404 for an unknown execution. It includes
the same safe audit summary plus the historical ordered rule/condition/action structure. Structure
status distinguishes available, missing and malformed snapshots; absent optional names, order,
enablement, dependencies or after-match values are not invented. Catalogue labels are current,
not historical. Conditions expose only allowlisted, validated and normalized enum, duration,
boolean or numeric parameters; omitted values are explicitly indicated. No per-condition outcome
or rule-match result is inferred from progress cursors, actions or producer-local snapshots.

`RuleFeatureExecutionDto.Diagnostics` is a typed collection, empty for historical rows.
`UpdateRuleFeatureExecutionProgressDto.Diagnostics` replaces it under the same optimistic version
check as progress; null preserves and an empty collection clears it. Stable codes describe waits,
no match, suppression, expiry, connection/audience availability and unsupported delivery.
`SourceUnavailable` and `FallbackUsed` preserve the shared renderer's codes, optional token key
and source name. Rule/action IDs identify the scope; detail is display text, not a reason to infer.
Observed timestamps are supplied by the producer. Existing action DTOs remain authoritative for
fragment success, failure and uncertainty.

Limits are 256 diagnostics, 1024 characters of detail, 128-character rule/action IDs,
256-character token keys and 64-character source names. Invalid input is rejected, never silently
truncated. Producers deduplicate evidence across retries; if more than 256 distinct entries are
needed, retain 255 and add `DiagnosticsOmitted` with an exact positive `OmittedCount` and an
explicit warning. Other codes must not carry an omitted count.

`MessageChannelBudget.UseCodColorCodes` defaults to true for existing CoD callers. Set it false
for channels where caret-digit sequences are literal, such as Source direct chat; both atomic
colour escapes and colour continuation are then disabled. Preview and delivery must use the same
budget flag. This does not advertise a Source rules-native adapter.

Native protocol routes owned by server-events are `POST /rules/evaluate`,
`POST /rules/outcomes`, and `POST /rules/poll`. The evaluate request body is the trigger envelope;
the outcome body is a result; the poll body includes the connection safety identity and execution
IDs. Evaluate response shape is `{ protocolVersion, commands, executionIds, retryTrigger }`.
`retryTrigger` is always serialized as a boolean and defaults to `false`. Evaluation sets it to
`true` only when a feature provider fails before starting a durable execution; healthy commands and
execution IDs remain in the same response. The plugin consumes those healthy results and retries the
same observation/occurrence on its existing backoff, stopping at the original 120-second deadline or
earlier connection/IP invalidation.

Every trigger, command, and result has `protocolVersion: 1`. JSON uses camelCase. A trigger
contains `observationId`, `triggerId`, `triggerOccurrenceId`, `occurredAtUtc`, `gameServerId`,
`gameType` as a string enum (`CallOfDuty2`, `CallOfDuty4`, `CallOfDuty5`, `CallOfDuty4x`),
`connectionId`, `connectionGeneration` (uint64), optional `playerGuid`, `username`,
`playerIpAddress`, `slotId`, and actual runtime identity/version/capabilities.

The canonical game-type numeric values are from Repository Abstractions `GameType`:
`CallOfDuty2=1`, `CallOfDuty4=2`, `CallOfDuty5=3`, and `CallOfDuty4x=24`. The protocol serializes
the enum names, matching established game-server event and plugin configuration strings.

The `runtime` descriptor is present on every action command and preserves the producer
`id`, `version`, `protocolVersion`, `identityModel`, `instanceId`, `startedAtUtc`, and
capabilities. `identityModel` is `PluginRuntimeGeneration` for `cod4x-plugin` or
`AgentObservedConnection` for `server-agent`. Plugin commands carry a non-null
`connectionGeneration`; agent commands carry an agent-observed UUID and a null generation because
the agent/RCON path has no native generation. The RCON path must not treat that identity as
atomically generation-safe.

Example native DropPlayer command:

```json
{
  "protocolVersion": 1,
  "executionId": "f83b1c8b-25c4-4a2d-bfb1-c765131a1c87",
  "actionId": "drop-player",
  "logicalEffectId": "d5c0ca6c55c6e509e1cf9f10821300142b1996fe507d498b39a9cbb956f3a978",
  "correlation": {
    "triggerId": "player.connected",
    "triggerOccurrenceId": "08b3cb2f-8189-4ad0-8409-47fb9a6f52c4",
    "connectionId": "9d1c17f1-b208-4fe4-9065-c7990c8600b8",
    "featureId": "vpn-protection",
    "ruleId": "high-risk",
    "ruleSetRevision": "1bf1b0bb4b2340a91df4f7f8e259bbafc58e83deabb663c9084474b2d7074978",
    "actionId": "drop-player"
  },
  "gameServerId": "19ce66bd-723f-4bb3-9eb3-149aa7f31af9",
  "runtime": {
    "id": "cod4x-plugin",
    "version": "1.0.0",
    "protocolVersion": 1,
    "identityModel": "PluginRuntimeGeneration",
    "instanceId": "1abec5bf-4079-4856-b8a8-19b0391926ed",
    "startedAtUtc": "2026-11-24T12:00:00Z",
    "capabilities": ["cod4x.player.drop"]
  },
  "slotId": 4,
  "playerGuid": "0123456789abcdef",
  "connectionId": "9d1c17f1-b208-4fe4-9065-c7990c8600b8",
  "connectionGeneration": 7,
  "expiresAtUtc": "2026-11-24T14:30:00Z",
  "mode": "Enforce",
  "effect": {
    "type": "DropPlayer",
    "reason": "Matched high-risk"
  }
}
```

Result values are `Dispatched`, `Applied`, `Stale`, `Failed`, `SkippedUnsupported`,
`SkippedDependency`, `WouldExecute`, and `OutcomeUnknown`. Results echo `gameServerId`, correlation,
execution, action, and logical-effect IDs so repository updates can address the owning execution.
`Dispatched` means the game API call was issued, not that the player was dropped. `DryRun` must
return `WouldExecute` without external effects. Native effects are `DropPlayer`, `PublicMessage`,
and `PrivateMessage`; persistent bans and moderation records are cloud-owned, with enforcement
through existing ban synchronization.

## Repository persistence APIs

The connection-binding client is `IRuleConnectionBindingsApi`:

- `ObserveSnapshot(gameServerId, RuleConnectionStatusSnapshotDto)` uses
  `POST /v1/game-servers/{gameServerId}/rule-connection-status`.
- `GetCurrentBinding(gameServerId, slotId, playerGuid)` uses
  `GET /v1/game-servers/{gameServerId}/rule-connections/{slotId}/{playerGuid}`.
- `GetCurrentCapabilities(gameServerId)` uses
  `GET /v1/game-servers/{gameServerId}/rule-capabilities`.

Snapshots are accepted only when observed within the prior two minutes and no more than 30 seconds
in the future; expiry is calculated from `observedAtUtc`. Sequence must increase within an
immutable runtime instance/start identity. A new runtime is accepted only with a later
`startedAtUtc`. `Connected` requires an agent/plugin connection UUID; plugin identity additionally
requires a generation, while agent identity explicitly stores a null generation. `Disconnected`
updates only an exact UUID, nullable generation, runtime identity, and newer sequence match.
`Unknown` rows and absent rows never change a binding. Reads return only fresh `Connected`
bindings, include the runtime identity model, and compare the requested GUID case-insensitively.
The RCON adapter must still recheck slot/GUID immediately before sending and report UDP dispatch as
unconfirmed; the repository binding is not an atomic RCON generation check.

V1 Repository API signatures live in `IRuleExecutionsApi`:

- `SearchRuleActions(RuleActionAuditQueryDto)` returns paginated action records only within the
  required caller-supplied game-server scope, with optional feature, Siege session, and time filters.
  Pagination counts are calculated only inside that server scope. Results expose the logical
  action/rule/execution identities, server/session/connection and player-GUID/slot correlation,
  execution mode, source occurrence time, and persisted update time.
  `filteredCount` reflects all selected filters, while `totalCount` covers the server scope before
  those filters. Audit results include the execution's game type and a current `playerId` only when
  exactly one player matches that game type and GUID. They also include `observedIpAddress`,
  `observedIpSource`, and `observedIpRecordedAtUtc` when an IP was retained. `Trigger` uses the
  trigger occurrence time; `FactSnapshot` and `FactSnapshotEnrichment` use the snapshot capture
  or enrichment time respectively and do not establish that the address was present at trigger time.
- `StartExecution(gameServerId, StartRuleFeatureExecutionDto)` freezes the original trigger and
  rule set and gets/creates the canonical execution for that server, connection, feature, and
  optional Siege session. Repeated starts return the existing execution without replacing its
  original frozen trigger, rule set, or cursor.
- `GetExecution(gameServerId, executionId)` returns frozen trigger, rules, cursor, decision, and
  the complete action claims/outcomes and prepared plans from one coordinated read. Concurrent player
  deletion or Siege pruning either waits for that read or makes the execution unavailable. A failed
  read or conflict is not evidence that no actions exist. Separately requested fact snapshots are not
  frozen by this read.
- `UpdateProgress(gameServerId, executionId, UpdateRuleFeatureExecutionProgressDto)` persists
  non-match, Unknown, stop, decision state, and optional `contextTrigger` using an expected version.
  When an action is pending, only a decision-snapshot-only update with an unchanged cursor/state and
  fact snapshot is accepted; the pending command is not changed.
- `ClaimAction(gameServerId, executionId, ClaimRuleActionDto)` validates the correlation against the
  persisted context trigger and claims the frozen logical action type/parameters separately from its
  native effect.
- `EnsureRuleActionAdminAction(gameServerId, executionId, actionId, EnsureRuleActionAdminActionDto)`
  atomically creates and links a moderation record for a claimed action.
- `UpdateActionOutcome(gameServerId, executionId, actionId, UpdateRuleActionOutcomeDto)` atomically
  records the result and next cursor using an expected version. The body can also link an existing
  moderation record with `AdminActionId` and persist a separate, fully correlated `NativeEvidence`
  result.
- `CreateFactSnapshot(gameServerId, RuleFactSnapshotRequestDto)` snapshots GUID/profile/tag facts
  before player writes, then adds the IP fact before the corresponding IP observation write.

The moderation writer route is
`POST /v1/game-servers/{gameServerId}/rule-executions/{executionId}/actions/{actionId}/admin-action`.
Its body contains `expectedVersion`, `logicalEffectId`, `type` (`Observation`, `Kick`, `TempBan`, or
`Ban`),
`text`, optional `expires`, and optional `adminId`. The player, feature, and rule are resolved from
the persisted command/correlation. A new record and its one-to-one `AdminActionId` link are saved
inside the same serializable transaction while the action is `Claimed`; command expiry is checked
inside that transaction. An already-linked record is returned idempotently even after expiry. This
operation does not advance the execution cursor or increment its version, so the caller may use the
same expected version for the subsequent outcome update. `logicalEffectId` disambiguates repeated
action IDs in different rules and executions.

Executions persist the frozen trigger/rules, decision snapshot, progress cursor, and monotonically
increasing version. Progress, first action claims, and cursor-moving outcomes require the current
expected version; stale versions conflict. Idempotent evidence/link updates may use an older version
but reject versions ahead of the current execution and never change its cursor or version. A feature
execution cannot advance while its current action is `Claimed` or `Dispatched`; completed/stopped
executions are terminal. A logical effect ID is a unique database key across executions.
Action `UpdatedAtUtc` records the repository write time separately from the native source
`OccurredAtUtc`; evidence-only updates refresh the former without changing the execution cursor.
The first claim is atomic and dispatchable; a repeated claim returns the original action with
`ShouldDispatch=false`, even when the later trigger occurrence or rules revision differs. Outcomes
must echo the claimed server, execution, action, logical-effect, and correlation identities and
must use a terminal outcome. Outcome and cursor advancement are committed together.
Native `OccurredAtUtc` is retained as source evidence and is not required to be later than the
cloud claim timestamp. Enforced native evidence allows up to 30 seconds of source-clock skew around
the claim/expiry window and receipt time; late evidence is accepted only for an already-known
correlated action and never rewinds the cursor.

An `AdminActionId` link is one-to-one and idempotent; it references an Observation, Kick, TempBan,
or Ban record for the same player GUID and game type, with matching automation source, feature, and
rule ID. The writer accepts Observation only with an Enforce command whose native effect is
`Unknown`; the record itself is the complete action. Its aggregate outcome may become `Applied`
after the repository record is created. DryRun creates no admin record and reports
`WouldExecute`.
The optional `NativeEvidence` is a separate enforced native `Applied` result whose identities match
the claimed command and whose occurrence is between claim time and command expiry. It may accompany
the normal terminal aggregate update; in that case the aggregate result advances the cursor once and
the native evidence is persisted alongside it. If the aggregate is already `OutcomeUnknown`, an
evidence-only update echoes the current aggregate result and never changes the aggregate outcome,
execution state, or cursor. In particular, a native Drop result does not imply that a Ban reached the
server's ban cache; the host must leave the aggregate unknown until it explicitly confirms full
enforcement.
A late `Applied` result for an unlinked native action is accepted only when it occurred before
command expiry; it does not reopen or advance an already terminal execution. For an action linked to
an `AdminAction`, `Applied` is treated as the host's explicit aggregate confirmation. Repeated
identical evidence is idempotent and conflicting evidence is rejected.

Fact snapshots are keyed by server and connection, and return GUID-per-game and IP-global
first-seen timestamps, earliest pre-observation connected-profile link time (the available profile
history timestamp in this schema), `TagIds`, and explicit source-availability flags.
History lookups are strictly earlier than a 10 ms precision guard before `ObservedAtUtc`; this
accounts for legacy `DATETIME` rounding and keeps the current connection/IP observation from
establishing its own first-seen fact. The first GUID/profile/tag facts are immutable across
retries; IP enrichment adds the first resolved IP fact once. First-seen means earliest observation
still in repository retention, not a claim about events older than retained data. Siege activation
captures baseline membership timestamps from the observed player/IP history; rule snapshots expose
the selected session's GUID/IP baseline timestamps separately from observed-history timestamps.
Existing baseline rows are backfilled from retained player/IP observations, falling back to session
activation time when older records lack a source timestamp. New baseline records capture the
earliest observation timestamp available at activation. Ended or expired session baselines are removed by Siege maintenance pruning; they are not
guaranteed to remain for the full lifetime of retained session history.

Siege session and baseline API signatures are in `ISiegeModeApi`: `GetBaseline(gameServerId,
sessionId, SiegeBaselineRequestDto)` reads the captured baseline for a GUID/IP; `RecordCheck`
stores an aggregate check outcome. `IRuleExecutionsApi.ClaimAction` and `UpdateActionOutcome`
durably track rule actions, including Siege actions. `IRuleExecutionsApi.CreateFactSnapshot`
provides the timestamped GUID/IP baseline and observed-history facts used by the shared matcher.
Session `actionCount` counts generic rule action claims associated with the session, across all
outcomes.

`ISiegeModeApi.GetCurrentSessions(CurrentSiegeSessionsQueryDto)` posts
`{"gameServerIds":["<authorized-server-id>"]}` to `v1/siege-sessions/current`.
The explicit scope must contain 1-1000 nonempty GUIDs; omitted, null, empty, malformed
or oversized scope returns 400 and never means all servers. Duplicate IDs are treated
as one scope. Callers must authorize each server before supplying its ID; the API
retains the ServiceAccount role requirement. Web callers with no authorized servers
should skip the request.

The response is `ApiResponse<CollectionModel<SiegeSessionDto>>` (`data.items`), with no
pagination. It contains only unended sessions whose expiry is strictly after the
read's captured UTC time, on nondeleted servers whose current game type matches the
session. This matches `GetCurrentSession`; servers with no qualifying session,
including unknown IDs, contribute no item. Multiple qualifying sessions for a server
remain an error, not an arbitrary selection. The bounded lookup uses one scoped
database query, including action counts, with cancellation and no cache. An empty
successful collection means no current sessions in that scope; an HTTP, transport or
database failure must not be presented as an empty successful result. Historical
`SearchSessions` is not a substitute for this current-session lookup.

### Legacy Siege action retirement

The separate Siege action claim, outcome, list, search and summary endpoints and their V1 SDK
methods/DTOs are removed in package version 5. Use the generic rule execution APIs and
`SearchRuleActions` with `featureId: "siege-mode"` and optional `siegeSessionId`.
The session, baseline, check and session-event APIs remain available.

Production inventory on 2026-11-26 found no `SiegeActions` rows; the deployed web audit uses
`RuleActionExecutions`, and the preceding 30 days of request telemetry had no legacy action
route-name matches. These checks do not prove that unknown external clients never use the old
surface: such clients must migrate, and the removed HTTP routes return 404.

The first deployment retained `SiegeActions` while retiring the old V1 host and its action APIs.
Following that V1 deployment, the SQL post-deployment script drops the table and deletes any rows
then present. Production inventory after the V1 upgrade found no rows on 2026-11-26; this is a
point-in-time observation, not a guarantee about later deployments. The interim cleanup code is
removed in the same follow-up. `SiegeChecks`, session events, rule action history and their
existing retention remain.

The clean-slate reset removes only old VPN/Siege configuration and obsolete feature-owned
execution data. It does not remove `AdminActions`, existing bans, or unrelated player data.
