# Moshpit coding guidelines

Use these rules for Moshpit code, content and tests. Follow the
[SS14 conventions](https://docs.spacestation14.com/en/general-development/codebase-info/conventions.html)
for details they leave open. See [MOSHPIT.md](../MOSHPIT.md) for design decisions and upstream changes.

Two questions guide review. **Can a designer change a valid content choice without editing code or tests?**
**If an upstream change breaks a dependency, where will we find out?**

## Design for Moshpit

Moshpit is a no-roleplay fork. Make objectives, interactions and outcomes understandable through play.
Support competitive modes and fully cooperative modes where everyone is on one team. Keep assumptions
about opposing teams, victory conditions and elimination inside the modes that need them. Read the
[mode documentation](gamemodes/) before changing a mode's behavior.

## Make upstream changes visible

Prefer a merge conflict that requires a decision over a clean merge that silently drops a feature.

- When changing an existing upstream prototype, edit its definition in place. **Do not use partial
  prototypes.** For example, put `HubPointValue` on the item that grants points. If upstream deletes
  or replaces that item, we want to review the change at the same time.
- Apply the same rule to code, maps, UI, resources and build configuration. When changing an existing
  decision, edit the place that makes it. Avoid shadow copies, load-order overrides, patches that match
  source text and lookups that quietly do nothing when a required target disappears.
- Keep independent features in `Content.Moshpit.Client`, `Content.Moshpit.Shared`, `Content.Moshpit.Server`
  and the corresponding `_Moshpit` resource and test directories. Group files by feature. Use an existing
  event when it expresses the required behavior. If upstream needs a new hook, make the smallest useful
  change at the call site and implement the feature downstream. A C# `partial` class may organize a
  single implementation. Keep the upstream call or required contract explicit.
- A clean merge can still remove a call site or change when an event fires. Use direct references and
  typed IDs so the compiler or linter can catch broken links. Where a link is inherently dynamic, validate
  it at load time or exercise the full path in a behavior test. Report the owner and missing dependency.
  Reserve silent absence for features explicitly designed to be optional.
- Drive-by fixes in upstream code are welcome when a clear correctness bug surfaces during related work.
  Establish the expected behavior from the contract or a reproducer, fix the cause and verify the result.
  Leave unusual behavior alone if it could be intentional. Document the fix under the same notes policy.
- Keep upstream diffs focused. Follow the [per-commit notes policy](../MOSHPIT.md#working-with-upstream)
  and record what to recheck on a merge. Review changed integration points even when Git merges cleanly.

## Let content choose behavior

Components hold data and opt entities into behavior. Systems implement the operation. Store authoritative
state on the entity whose lifetime it follows, including the rule entity for match state. Systems may keep
service dependencies, temporary work buffers and derived caches. Avoid mutable static state across worlds.
If authoritative state genuinely needs to live in a system, document why, who owns it and when it resets.

- Put gameplay values, prototype IDs, assets, sounds and other resource choices on the owning component
  or a typed YAML prototype it references. Systems may resolve supplied references. A typed constant in a
  system still hardcodes a choice. Use CVars for operator or user settings.
- Choose component boundaries by the total complexity of implementing and maintaining the behavior.
  Optionality alone is a weak reason to split. Keep a small feature with its owner when they share a
  lifetime and a simple setting can disable it at negligible cost. For example, a new shop could treat
  an income amount of zero as disabling passive grants. In the existing SpaceBlock shop, removing
  `HubIncome` disables passive grants.
- Split even a single-use feature when keeping it together would be more complex. Look for unrelated
  dependencies, fields that only make sense in certain combinations, or branches scattered across setup,
  updates and cleanup. Weigh those costs against the extra lookups and coordination a split introduces.
  Keep each piece of data on the entity that owns it. A hub reads `HubPointValue` from the deposited item
  so adding a new deposit item only requires YAML changes.
- Use `ProtoId<T>`, `EntProtoId`, `EntProtoId<TComponent>` for entities requiring a component, and `LocId`
  for localization keys. Use `Angle` for bearings and `TimeSpan` for durations and deadlines. Validate
  relationships the type system cannot express, such as requiring a minimum to be at most its maximum.
- Review the shape of the behavior as well as its arguments. A loop that draws a fixed perimeter is a
  map design even if YAML supplies every prototype and the radius. Put fixed layouts on maps. Use typed
  replacements for team variants and components for behavior. Keep genuine procedural generation in code
  with content-defined inputs. During review, try moving a door, changing the shape or adding a second
  turret. Trace the change through setup, cleanup and tests. None should require editing C# for that map.
- Keep algorithmic invariants, numerical tolerances and service bookkeeping in code. If a gameplay value
  or resource genuinely must live in a system, explain the constraint there. Give measurements for a
  performance exception and explain why a component or prototype cannot own the value.

## Give each mutation an owner

Use `Entity<T>` to pass an entity and its resolved component together. Use `Entity<T?>` when the caller
may lack the component and the callee can resolve it. Use a plain `EntityUid` when the identity is enough.

- Route writes that require replication, cache invalidation, UI refresh or other side effects through the
  owning system. Use `[Access]` to restrict writers. Make direct View Variables edits read-only where they
  would bypass invariants. Route any supported admin edits through the same operation.
- Update dependent state when its inputs change. Handle replicated changes on the receiving side too.
  Rebuild derived caches on prototype reload. Keep `TryGet…` a lookup and use `Ensure…` for creation.
- Decide which state survives a map save, pause, disconnect, respawn or round restart. Persist required
  fields with `[DataField]`. Use absolute deadlines and `[AutoPausedField]` with `[AutoGenerateComponentPause]`
  for timers that follow an entity's pause. Copies of a match deadline follow the original clock.
- Undo reversible setup on `ComponentShutdown`, including removal from a living entity. Release subscriptions
  to longer-lived objects on shutdown or disposal. Controls and overlays that survive reconnects must
  reacquire systems from the current world.

## Make event names a contract

Call a known owner directly. Raise an event when independent components can contribute, veto or observe.
Prefer `[ByRefEvent]` record structs raised by `ref` for new local events. Keep one subscription per
component and event pair. Verify the event reaches the intended recipient, especially through equipment,
containers and implants.

| Event name | What a handler may do |
| --- | --- |
| `Can…Event` | Answer an eligibility question. |
| `Get…Event` | Supply information. |
| `Modify…Event` | Adjust the proposed result in the event. |
| `Refresh…Event` | Contribute to a result the owner will cache. Refresh when any input changes. |
| `…AttemptEvent` | Participate in an actual attempt, including cancellation and documented side effects. |
| `…ChangedEvent` | React after the owner has committed a change. |

The first four may change only the event. No component writes, `Dirty`, random draws, popups, sounds or
resource consumption. A preview must be safe to repeat. Make contributions independent of handler order
or declare the required ordering explicitly.

Prefer generated subscriptions for supported handlers. Check the project's generator import, analyzer
usings and actual event delivery before converting a project. Keep explicit subscriptions where needed,
including conditional registration and handlers shared across several subscriptions.

## Respect engine and network boundaries

- Validate requests on the server, including identity, permissions, reach, finite coordinates, indices
  and bounds. Check vectors before normalization. Recheck conditions when delayed work completes.
- Replicate only what the recipient may know. Use `SendOnlyToOwner` for private player state and
  session-specific state where access varies. Invalidate state when permissions change. Hiding a UI
  element cannot protect data already sent to a client.
- Make predicted outcomes repeatable from shared inputs. Guard one-time effects against replay. Check
  acceptance and rejection. Implement client prediction and performance changes in client or shared
  Content using stock WizDen APIs. The client engine stays unchanged. Engine changes and Monolith's
  continuous collision detection belong on the server. Preserve the stock server fallback.
- Choose CVar flags by who sets and reads the value. Use `SERVER | REPLICATED` for server policy read
  by both hosts. Read `SERVERONLY` and `CLIENTONLY` settings only on their respective hosts.
- Start queries with the rarest component and reject cheap mismatches first. Use inherited dependencies
  such as `ProtoMan` and existing entity queries. Keep scratch storage local in concurrent or reentrant
  callbacks, including UI range checks.
- Use deferred removal or deletion when mutating storage under enumeration. `RemCompDeferred` starts
  shutdown immediately. `QueueDel` leaves the entity usable until the queue drains. Check pending deletion
  before accepting a second use. Defer structural work such as moving grids during a split until the
  engine finishes iterating.

## Measure performance

Before optimizing, estimate the expected work from entity counts, update rates and the available tick or
frame budget. Measure representative gameplay and profile the expensive path. Compare wall time, CPU or
GPU time and throughput as appropriate. Investigate order-of-magnitude gaps first, even when tests pass.
Fix the source of unnecessary work and repeat the measurement under the same conditions. Preserve
correctness and the determinism prediction requires. Avoid chasing changes smaller than measurement noise.

## Test behavior independently of content choices

**Tests must never decide which production value, prototype or resource is correct.** A designer should
be able to change a price, roster threshold, drop rate, item, layout or sound without rewriting a test.
This applies to integration tests and snapshots as well as unit tests.

- Arrange controlled inputs through components, fixtures or `[TestPrototypes]`. Give test-only prototypes
  their own IDs. Choose values that expose mistakes, and vary them when a hardcoded implementation could
  otherwise pass. Assert the observable result independently of the implementation.
- Keep production IDs and tuning out of test logic. When exercising real content, enumerate applicable
  definitions or follow their configured references. Check the behavior each definition requests and
  the validity of its dependencies. Never assert that a particular production item must have a component,
  or that a catalogue must contain today's entries in today's order.
- Use the supplied duration or wait for the observable transition with a bounded timeout. For procedural
  behavior, record the seed and check invariants such as reachability or non-overlap. Avoid golden maps
  and copied probability tables. Keep balance decisions and playtest targets in the mode documentation.

For example, give a test hub 15 points of free capacity and a stack of three test items worth 7 each.
Deposit twice. The team should gain 14 points in total and keep one item. Change the fixture to 5 points
per item and all three should fit. These numbers belong to the scenario. The test stays valid if the live
shop changes its capacity, accepts different items or stops granting passive income.

## Verify the change

Use temporary checks for straightforward behavior. Reserve permanent tests for subtle regression risks
such as prediction, state ownership, NPC AI and the properties of generated worlds. For a regression,
reproduce the failure first and confirm the test fails for the intended reason. Restore pooled client
settings, saved files and CVars. Treat zero selected tests, unexpected skips and dirty disposal as
incomplete verification. Rerun affected tests alone and together to check for state leaking between tests.

| Change | Checks |
| --- | --- |
| C# | Build Release for warning policy and run relevant tests in Debug with engine assertions enabled. |
| Client or shared code | Run `SandboxTest`. A successful build alone cannot establish sandbox compatibility. |
| Components, prototypes or localization | Run the YAML linter. For component and prototype changes also run `UninitializedSaveTest` and relevant `PrototypeTests`. |
| Visibility | Enable `CVars.NetPVS` explicitly in pooled tests. Check a permitted recipient and an excluded one. |
| Player interaction or presentation | Exercise the actual client and server path. Playtest changes that depend on appearance or feel. |
| Engine upgrade | Review intervening release notes and upstream fixes. Follow the [engine checks](../MOSHPIT.md#engine-selection) with a packaged stock client. |

Keep concurrent builds in separate output directories. Rebuild the intended configuration before using
`--no-build` when configurations share `bin/`. See the [integration test notes](../Content.IntegrationTests/MOSHPIT.md)
for the Moshpit test hosts and their cleanup behavior.

## Keep text and assets maintainable

Use Fluent for player-facing text. Prefer formatting at the recipient when the API supports it. Keep
instructions useful and derive changing values from component data in examine text or UI. Attribute
imported assets with their authors, license and a source URL pinned to the full commit hash and file or
shared directory. Preserve the [upstream license and attribution requirements](../README.md#license-and-attribution).

## Work with developers and agents

- Give each contributor or subagent the relevant repository instructions, scope, file ownership and
  verification criteria. Assume a fresh session has no shared memory. The maintainer requests parallel
  subagents for independent, non-overlapping tasks when available. Delegate only within the authorized
  scope. Give concurrent writers separate worktrees and build outputs. Keep overlapping changes with one
  writer. Review and verify the combined checkout.
- Preserve unrelated work. For a bug, identify how it arose and fix the mechanism that allowed it.
  Report what changed, what was verified, any unverified behavior and decisions that need playtesting.
- Agents should leave substantive changes uncommitted for maintainer playtesting and approval, especially
  visuals, UI, style and procedural generation. Include the relevant tests and maintenance notes. Trivial
  fixes and simple value or table edits may be committed when there is little to playtest. Keep unrelated
  changes out of each commit. Never push without explicit authorization.

### Local development and playtesting

Use the [local match instructions](../README.md#run-a-local-match) on a fresh checkout. The maintainer's
usual workflow is `dotnet build -c Tools`, then `./rserver~` and `./rclient~` in separate terminals.
Those launchers are local files. When the maintainer is building or testing, leave the launchers and
checkout build outputs untouched. Verify changes in an isolated copy that includes uncommitted work.

For substantial features, consider a live client and server on a fresh, isolated X11 display. For visual
reviews, start with small contact sheets or numeric checks and inspect individual frames where needed.
On the maintainer's workstation, temporary writes under `/tmp` are preauthorized. Use a private temporary
directory and remove only your own output afterward. Follow the operator's permissions on other machines.

For SS14 item and capability lookups on that workstation, use the optional offline field guide in
`~/Documents/SS14-Review-34261045/`. Open `index.html` or use `browse.py` from that directory. For example,
`python3 browse.py items --comp Gun --comp Clothing` finds items with both components. The `spaceblock/`
subdirectory includes a fabrication and loadout planner, `printing.tsv` and `ideas.md`. The guide is a
snapshot of `34261045ce4f`. Verify findings against the current source, which also works without the guide.
