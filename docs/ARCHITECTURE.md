# Architecture

## Scope and evidence

SnappyCalls 0.7.0.0 contains one dedicated UMAD P4 observer and six basic-cast packs. These are separate observation paths with shared output-selection rules. Basic packs announce named, source-reviewed mechanics; they do not infer player positions, assignment priority or a complete fight phase machine. Every current encounter remains unverified on the real server through this plugin.

The original SnazzyP4 reference was inspected at `4a3c59cf2956134017ee9615a4b168f80020a2a0`. Its support/DPS resolutions, P4 text and final inversion rules informed the original independent implementation. No source files or assets were copied. The user's historical `[0.1.1]` annotations were not treated as an upstream git tag.

## Data flow

```mermaid
flowchart TD
  F[Framework update] --> G[Master and duplicate-caller gate]
  G --> P[Explicit AnoMech practice / silent replay]
  G --> R[Territory-selected basic pack]
  G --> U[Dedicated UMAD observer]
  R --> S[Value-only cast snapshots]
  U --> M[Cast / status snapshots and normalized markers]
  P --> M
  S --> C[UltimateCastObserver]
  M --> D[RaidCalloutSolver]
  C --> O[Output-only module / phase / call selection]
  D --> O
  O --> E[Local Echo]
  O --> Q[Bounded native Party queue]
  Q --> N[Framework-thread game shell]
  S --> A[Bounded recording]
  M --> A
```

`Plugin` serializes UI/framework state with a gate, owns subscriptions and the `/snappycalls` command. It imports old data before constructing controllers. `Services` receives current Dalamud interfaces with PluginService: plugin interface, log, client state, object table, framework, chat, commands, conditions, duty, native interop and party list.

`LiveController` pumps completed saves before gating output. Master-off or a loaded plugin whose InternalName is `SnazzyReworked` stops live dispatch, suspends observers and requests an active practice save. This prevents two renamed identities sending simultaneously without modifying another plugin. Diagnostic/replay mode suspends real controllers. A supported enabled basic pack owns its territory; otherwise UMAD or the advanced legacy adapter runs.

## Generic Ultimate packs

`UltimateCatalog` supplies stable encounter, phase-group and call IDs; territory; actor BaseIds; action IDs; exact text; coverage; and pinned source references. It has 50 basic rules and 6 UMAD descriptors. Rule groups are source metadata, not runtime phase recognition. UCOB reused tankbusters are explicitly shared.

`SnapshotReader` reads visible battle NPCs on the framework thread at 50 ms intervals. It prioritizes action IDs for a generic pack and the three known bosses for UMAD. Values are copied; native wrappers do not escape the update. Actor/status/marker bounds apply.

`UltimateCastObserver` requires territory, combat, matching actor and action, finite positive timer, first observed elapsed <= 0.75 seconds and at least 1 second remaining. It coalesces same-rule helper onsets within 0.75 seconds and deduplicates stable frames. A legitimate later cast can announce again. Unknown/late/ambiguous data produces no inferred instruction. Last recognized rule group is exposed with any omission issue.

`UltimateSession` arms before a fresh pull, owns the cast observer and records bounded snapshots. It resets on combat end, territory/module changes, duty reset and unload. Enabling or resetting during combat waits for a new pull. Phase/call flags are applied only after observation, so muting an early call does not shift later state.

## UMAD and practice

`RaidCalloutSolver` retains six keys: `gaze:0`, `gaze:1`, `inferno`, `tsunami`, `thunder`, `ice`. A fresh Kefka Says opener establishes synchronization. Fresh Grand Cross casts plus known recent truth identify the first two gazes. Chaos cast IDs plus truth identify Inferno/Tsunami. Kefka charge status onsets, observed charge casts and matching marker cues establish final element truth. Final elements are independent. Personal debuffs affect optional panels/raw trace, not group truth.

Truth is status 2056 with Exdeath real 1122 / fake 1121 and Chaos real 1120 / fake 1119. Charge statuses are Thunder 1485 and Ice 1484. Canonical marker IDs are Ice fake 675 / real 676 and Thunder fake 677 / real 678. Final real = stored charge real XOR inverse release truth. An unknown charge is never assumed real.

`HeadmarkerObserver` owns a read-only generated actor-control hook through the current SDK. It observes category 0x22 markers and forwards native events unchanged. It disposes/unsubscribes on stop. No private AnoMech state is read. `HeadmarkerCalibration` uses the independently reviewed first-marker baseline 218; the first observed baseline must target a known player before P4. Late or invalid calibration suppresses dependent output for the pull. Enable real mode before P1.

`DiagnosticSession` runs an explicit live AnoMech capture. Its Party choice is separate from real-mode output. A simulated-only roster cannot authorize Party: AnoMech PartyHud preserves an existing real PartyId but otherwise uses sentinel 0xFFFFFFFF, which is rejected with zero. A retained party ID permits a send request, not proof of receipt. Practice never self-marks. Replay validates a saved capture and updates only local UI transcript; it cannot send chat.

The latest complete reviewed 0.1.4 capture has 6313 frames and six calls: Look Away / Tsunami Donut / Look Away / Inferno AOE / Thunder FAKE / Ice REAL. Later BB22, BB24, BAA1 and BA98 helper casts corroborate Chaos/final results. Final requests preceded estimated Mana Release end by 6.753 seconds; queue simulation leaves more than 5.5 seconds for the second final. Instant gaze resolution, chat render latency, real server delivery and player mistakes are not measured. The newest old-name file ends after one gaze and is not a full sequence. Gaze/Chaos answers are stored much earlier than resolution; no timed reminders are added.

## Output policy and lifecycle

`CalloutSelection` handles master/module/phase/call eligibility. Observers always advance before selection. Phase/call changes clear pending transport without resetting observation. Pack changes are restricted outside combat and reset the active pull. `RaidChatOutbox` preserves original cue time and call ID, has 24 entries, 1.1-second pacing and 3-second expiry. Clear also resets the queue clock, fixing suppression after a new capture resets relative time to zero. Dispatch checks selection again. A native failure drains still-fresh pending instructions to Echo instead of losing the rest of the batch.

`GameCommandBridge` uses the SDK's generated UIModule/RaptureShellModule/Utf8String APIs, requires the framework update thread, allows only `/p` and the optional legacy `/mk`, rejects control characters and bounds UTF-8 length. No custom offset or signature is embedded. The game supplies sender identity. A native return means requested execution, not acknowledged server delivery. All current native paths need in-game validation.

The optional legacy ID-profile adapter and isolated manual simulator remain available. They are separate from catalog packs. New packs never mark players or manipulate movement. There is no IPC or network sync.

## Preset and timeline layer added in 0.3.0

`Core/Presets` owns portable public models, strict validation, built-in copies, text projection, JSON codec and atomic user-profile storage. FightCategory groups Ultimate, ExtremeTrial and Savage; grouping alone is not encounter coverage. Seven built-in templates contain 50 basic overrides and 12 exact-result UMAD variants. User profiles reference a territory and stable fight ID; only one profile is active per territory. Known catalog identity and territory bindings cannot be redirected in the workspace.

`PresetWorkspace` reads `Presets/Presets.json`, preserves corrupt existing files and publishes validated deep copies only after a successful atomic Save. UI drafts are detached and immutable built-ins must be cloned. Import gives a fresh user ID; selecting/saving profiles is blocked during combat/practice. Existing schema-1 configuration gains optional active-profile and enabled-custom-fight sets. New custom fights remain disabled until enabled under Encounters. Records add an inert profile ID/JSON snapshot without changing the existing recording schema; older files remain valid. User profiles are not moved into the DLL or fetched from the network.

`PresetCalloutProjection` runs after the original observer and output selection. A resolved-call rule matches the stable key and optional exact original answer. It can mute, rename or prefer a destination; it cannot change the UMAD truth calculation. Original text and destination metadata survive queueing for dispatch validation. Global Echo always overrides imported Party/Yell/Shout preferences. Cast/status/marker/time rules are explicitly additional instructions, not replacements of the dedicated solver.

`TimelineSession` owns one bounded collector/custom engine and an inspector-only marker hook outside shared UMAD/practice observation. Supplied snapshots are rebased onto a monotonic wall clock. Local game Action/Status sheets provide action names; no character names are read for the timeline. Standalone native icons remain raw/unresolved. Shared calibrated UMAD markers and explicit practice markers are normalized observations. Raw-only and late observations remain visible but are excluded from custom trigger evaluation.

`TimelineCollector` deduplicates cast onsets, status gains, markers and computed answers. It retains up to 1000 observed rows, allows 256 actors and 512 new events per update; the shared UMAD snapshot adapter remains bounded to 64 actors. Rows carry typed IDs, names, source/holder BaseId, occurrence and pull/phase times. A mid-combat load identifies observation time rather than pretending to know pull start. Last-fight history can remain inspectable after leaving the duty. The UI can copy observations and the last 40 custom output-request strings to diagnostic JSON; that export is not a preset file. Custom request history is not merged into the separate solver recording clock.

`CustomTimelineEngine` evaluates typed event rules and explicit expected phase-relative times. Unique cast/actor anchors establish later phases. No arbitrary cactbot jumps, raw text imports or automatic unseen future-ID discovery is implemented. Phase mute does not stop anchor advancement. Profile changes/phase changes clear incompatible delays, late instructions are omitted, and fresh AnoMech openers reset custom P4 timing. Default templates do not add event/timer instructions. Negative offsets are restricted to expected-time rules; observed events cannot fire before their cue exists.

All native `/p` sources share `PartyDispatchBudget` on the framework thread. Existing solver queues drain before custom traffic; a pending solver instruction blocks custom dispatch from taking its next slot. Custom requests use their ready time for the transport TTL so a valid user delay longer than three seconds is not immediately expired. Expiry/overflow counts are visible. Rule output Echo stays local. Native failures keep still-valid requests local. No preview component owns a game/chat service.

`SilentPresetReplay` re-evaluates a detached profile against the bounded observed window on a background task; it does not simulate server delivery or validate omitted earlier anchors. The saved AnoMech replay also projects current profile texts and custom rules without sending. Built-in profile projection is covered against all three real P4 fixture windows: six unchanged answers and keys, exact-variant customization, per-phase muting, repeated frames, original queue selectors and global route restrictions. Current integration tests also cover competing queues and repeated practice openers.

User JSON bounds are 1 MiB per import, 64 profiles/8 MiB per collection, 32 phases, 512 rules and 350 UTF-8 bytes per message. Unknown properties/enums, ambiguous anchors, unsafe controls/commands, invalid references, nonfinite times and unsupported template tokens are rejected. `{default}` expands generally and `{set}` expands only with observed UMAD set metadata; no script or native command is imported. Source status for all new runtime/UI paths remains Built/Automatically tested where applicable; actual rendering, data-sheet availability and native chat behavior still require game testing.

## Configuration and persistence

Schema 1 configuration retains old fields and adds enabled pack IDs plus disabled phase/call sets. New packs default off and their output defaults Echo. Master switches apply to every live path. Personal panels default hidden and can be re-enabled.

`LegacyDataMigration` reads sibling SnazzyReworked.json only when SnappyCalls.json is absent. It accepts a bounded 1 MiB UTF-8 object with Version 1, treating `$type` as inert text. Plugin deserializes with System.Text.Json into the new configuration and saves through Dalamud using the new identity. Existing new preferences win. Invalid legacy input fails visibly. EncounterIds.json copies create-new only; old settings and recordings are untouched. The UI displays the legacy recording path.

Recordings are schema 1 JSON, containing numeric IDs/timers/markers and generated output requests, never other players' chat or character names. Saves use unique paths and immutable snapshots. Real/basic owners allow at most two pending saves; backlog overflow is logged and bounded. Practice prevents a new start while its save is pending. Active practice requests saving on unload and does not send queued messages. Completion work is pumped while paused.

Limits: 12000 frames, estimated 32 MiB per capture,64 actors,60 statuses,4096 recorded requests and bounded marker streams. At 20 Hz, captures cover roughly 10 minutes. Long fights truncate audit frames while calls continue; they cannot prove full late-phase correctness. Native hooks can fail after game updates. Polling misses instantaneous/invisible/transient events.

## Source references and licensing

* [SnazzyP4 reference](https://github.com/snazzysosnazzy/SnazzyP4/tree/4a3c59cf2956134017ee9615a4b168f80020a2a0): original resolution behavior.
* [Maintained cactbot](https://github.com/OverlayPlugin/cactbot/tree/36b206c78a6615bbedfaa9e0b74be24e0d2a9175): territories and trigger facts, Apache2.
* [BossMod](https://github.com/awgil/ffxiv_bossmod/tree/e1da3f58d13b0da1ebfe8b4d96495bf40f382e26): actor/action IDs and cast behavior, BSD3. Per-call pinned files are in UltimateCatalog.
* [AnoMech 0.5.3.0 P4](https://github.com/anomek/AnoMech/tree/75bbf5edf2ba6e57d27283f8f7d491df1c218e28/AnoMech/Scenarios/Umad/P4KefkaSays): simulation cues, timers, truth/inversion and selected supports-N/DPS-S formation.
* [Lemegeton UMAD](https://github.com/paissaheavyindustries/Lemegeton/blob/f20fb7fb6905b0c9a5a8ae03ec4a02b4f661a053/Lemegeton/Content/UltDancingMad.cs) and [DMU helper](https://github.com/Nainaiowo/dmu-p4-debuff-helper/blob/467929ed9d71d19e76ed488787de4ee3a759a091/DMUP4DebuffHelper/Plugin.cs): independent source corroboration of UMAD facts and marker offset.
* [Lemegeton UWU](https://github.com/paissaheavyindustries/Lemegeton/blob/f20fb7fb6905b0c9a5a8ae03ec4a02b4f661a053/Lemegeton/Content/UltWeaponsRefrain.cs), MIT: gaol reference collects action-effect target IDs 0x2B6B / 0x2B6C, sorts three unique targets by agreed priorities, then marks. Local Fetters 292 is insufficient for equivalent early assignments. No uniquely identified plugin named Melon has been verified.

Encounter implementations use factual references rather than copied third-party solver implementations. The Atelier UI source and assets were adapted from the owner's Epithet project with explicit authorization. The owner selected MIT for SnappyCalls. External runtime dependencies keep their own licenses and are not included in the plugin ZIP.

## Verification

### Real duty evidence added in 0.2.1

`tools/UmadReplayAudit` uses the locally installed BossMod operation decoder without executing its replay world/module builder. It decoded 2,279,028 operations from a December 1 duty replay and generated three value-only P4 fixture windows at 50 ms. Transient entity IDs are remapped; names are not retained. The fixtures are labeled `ImportedBossMod`, and their queued outputs `SimulatedPartyRequest`. Evidence JSON retains independent later cast effects and source-file hash.

All three runs emit six distinct calls. Runs 1 and 3 contain independent Gaze/Chaos and final hit variants matching every answer. Run 2 wipes before final hits and therefore has no independent final impact confirmation. Final estimated Mana Release lead after queue pacing exceeds 6.6 seconds for Thunder and 5.4 seconds for Ice. These are offline estimates, not actual chat-render or server-delivery measurements.

This replay exposed the stale 237 baseline bug. Current [cactbot UMAD](https://github.com/OverlayPlugin/cactbot/blob/36b206c78a6615bbedfaa9e0b74be24e0d2a9175/ui/raidboss/data/07-dt/ultimate/dancing_mad.ts) defines the first P1 tankbuster as 0xDA, and [BossMod UMAD enums](https://github.com/awgil/ffxiv_bossmod/blob/e1da3f58d13b0da1ebfe8b4d96495bf40f382e26/BossMod.Ultimate/Dawntrail/Ultimate/UMAD/UMADEnums.cs) corroborates 218. The real first-player marker is 218 in all three pulls; the current canonical P4 markers remain 675-678. Baseline 237 created offset -19 and incorrectly shifted them to 694-697. Baseline is now 218 with a non-self-referential regression. ACT and decoded replay icons do not by themselves prove the direct native-hook argument's scrambling stage.

Before-entry loading and repeated-pull behavior are reviewed in `RealUmadSession`: idle duty entry arms observation, false-to-true combat creates fresh solver/calibration/origin, combat-end/wipe clears queued outputs, and mid-combat load waits for a new pull. Component tests verify changed offsets and clocks do not leak across pulls. The imported replay does not execute actual Dalamud ICondition, native hooks or chat. Any combat-flag drop across a phase transition remains a runtime concern.

**Built:** solution and plugin build against the installed API 15 with 0 warnings / 0 errors.

**Automatically tested:** 175 groups link production pure-core sources, including legacy/profile migration, sanitized AnoMech/real duty captures, six-call truth and timing, generic actor/action scopes, presets/import/storage/overrides, timeline boundaries, phase anchors, silent preview, duplicates, output policy, reset clocks and shared-budget queue priority.

**Runtime tested by user:** prior-name UI and AnoMech observation/captures. The newly renamed plugin and all new packs have not been runtime-tested. The claimed latest Party run had no new saved file available at inspection.

**Unverified:** complete fight coverage, strategy assignments, real UMAD execution, every new pack's in-game timing, packet/native compatibility and server Party delivery. Production release requires those runtime checks; a successful build or replay does not replace them. The owner has selected MIT; hosted publication and in-game validation remain separate steps.

## Epithet-derived UI in 0.4.0

`UI/Atelier` adapts Epithet's reusable theme, font, paint, motion, background and control components. Embedded ambient textures are local; no remote image requests or new packages are used. Fonts are Dalamud-managed and disposed with PluginUi. Shared texture references and motion caches are cleared on unload; borrowed texture wraps are not disposed by the plugin.

`WorkspaceShell` owns the custom frame, labelled/compact navigation, page transitions, header dragging and origin-based resizing. `ShellGeometry` is shared directly with the regression program. `WorkspacePages` groups live switches on Overview, encounter cards by difficulty, practice/replay tools and progressively disclosed settings. `UiKit` provides themed actions, switches, segments and measured cards. Existing editor/timeline actions remain connected to the same runtime services.

Only UI preferences (`UiTheme`, `ReduceUiMotion`, `CompactNavigation`) were added to configuration. Missing fields use existing-safe defaults. Profile schema, solver truth, output routing, queue budgets and replay safety remain unchanged. Actual rendering and game interactions remain Unverified.

## Single Midnight theme in 0.4.1

The theme catalog now contains only Midnight. Retired or missing IDs resolve to Midnight, and configuration normalization persists the current identity on the next save. Appearance retains reduced motion, navigation and window controls without a theme picker. The palette and ambient gradient follow the supplied dark blue/violet reference. Encounter logic and output behavior are unchanged.

## Mixed-channel output in 0.5.0

PresetOutput appends Yell and Shout without changing existing enum values. PresetOutputPolicy resolves the global shared-output cap and the separate default-off public-channel permission before enqueue and again at dispatch. The fixed command builder accepts plain bounded text only. GameCommandBridge shares its monotonic budget across all three chat commands. Replay has no transport access. Existing party membership, practice sentinel and calibration guards remain in force.

RaidCallout and QueuedRaidMessage retain observed set metadata. The solver attaches a set number from Grand Cross context without changing original answer strings or truth logic. Projection expands the scoped `{set}` token. Timeline resolved rows and silent previews retain that context; unknown context cannot fabricate a number. The separate mixed UMAD profile is staged in the editor and does not replace the default or an existing user preset.

P3 LC has only a feasibility audit in this version. A read-only native-operation decoder found 24 number markers and 24 BAE3 effects across three real P3 windows, including position/heading and both rotation signs. No P3 live solver or strategy-to-waymark mapping is published. Pure P4 replay tests cover default stability and mixed channel/set formatting; actual native public-chat delivery is Unverified.

`tools/UmadLimitCutAudit` is an offline-only numeric decoder. It derives initial direction and rotation from BAE3 effect positions, requires consistent 45-degree steps, and maps the opposite player rotation into DN/Zenith adjacent-waymark labels. It reports observed player angles at BAE4 separately from the computed assignments. Three real windows contain all eight number markers and all eight final effects; observed player angular errors were at most 7.7 degrees, with 12.18-12.22 seconds from final number to first final effect. These data corroborate geometry offline. Live SnappyCalls does not yet observe the action-effect spatial stream or publish LC assignments.

## Explicit LC practice observer in 0.6

`LimitCutObserver` consumes dedicated value-only clone-position and numbered-marker frames. It fits consecutive stable clone placements and computes the opposite player rotation with the DN/Zenith half-step offset. At least three known placements and all eight unique number owners are required. The observer never sends chat, guesses a missing number, or depends on the P4 solver.

`LimitCutTestSession` arms on the framework thread, reads known LC actors/status context at 50ms intervals and uses the existing read-only marker hook. It exposes Echo only and a one-exercise bounded capture. All public/native chat choices are ignored by this adapter. Recording persistence runs on immutable values; silent replay uses no transport. Start/Stop and replay entry points in LiveController isolate LC from P4 practice and real dispatch. The global custom inspector is paused during explicit LC capture. No automatic real-duty LC module is enabled.

LC frame and file bounds are validated before replay. A lost marker stream is retained as an unreliable frame so replay cannot turn a suppressed capture into a successful-looking output. Capture overflow stops/saves with truncation marked. New captures replace the observer, never old files. Font/theme UI is unchanged; Settings navigation was removed and its controls relocated to Overview or Practice > Diagnostics.

166 regression groups pass. Twelve LC groups cover the screenshot sequence, all 16 start/rotation cases, three reconstructed real-position windows, eight-key deduplication, approximate reference timing, context/ID scope, early/late starts, gaps, stream loss, incomplete/contradictory markers and recording bounds. The installed AnoMech binary contains the scenario type, but its runtime position/status/hook delivery has not been exercised by the agent. This remains an explicit test build.

## GitHub build and publication

`global.json` selects .NET 10 with stable feature-band roll-forward. `Directory.Build.props` enables package locks for all projects; `NuGet.Config` uses the public NuGet feed. SDK 15 remains pinned in the plugin project. Normal `tools/ReleaseBuilder` uses the local Dalamud installation; `-DownloadDalamud` downloads the official moving development archive into a new ignored cache directory and points `DALAMUD_HOME` there for restore/build only. The previous environment value is restored afterward. No generated client libraries are committed or bundled.

Build.ps1 validates source version/identity, rejects a mismatched release tag before network/build operations, restores in locked mode, builds Release and executes the regression program. Verify-Package.ps1 checks exact root entries, bounded sizes, manifest/API identity and actual DLL assembly name/version. Build output includes SHA-256 checksums, reference hash metadata and changelog-derived release notes. The public index is generated only when a validated GitHub owner/repository identifier is available; local builds cannot retain an earlier generated index accidentally.

`New-RepositoryIndex.ps1` derives version-specific install/update URLs and RepoUrl from the actual GitHub repository. The stable installer URL is printed in release notes. `repo.json` is a release asset, not a checked-in file requiring manual account edits. A published public non-prerelease is required for its stable latest URL. Existing versions are not overwritten.

GitHub's build workflow has read-only repository permission and uploads artifacts. The release workflow repeats build/tests, then a separate job with contents-write permission downloads only those artifacts and creates a draft using GitHub CLI. It does not publish automatically. Official actions are pinned to verified commit SHAs; checkout credentials are not persisted, and no pull-request-target or untrusted workflow-run publication path is used. Hosted execution remains Unverified until first upload. Local verification ran against installed and freshly downloaded Dalamud references, plus eight adverse-input packaging checks and actionlint workflow syntax validation.

The root Git repository is initialized on main without a commit, remote or push. GitHub Desktop owns the initial commit/publication. Ignore rules keep local agent instructions, caches, build outputs, work backups, personal recordings and credentials out of the publication file list. MIT LICENSE and source-controlled package locks are included. No game/runtime behavior changed for this publication preparation.


## Automatic practice (0.7)

`AutomaticAnoMechSession.Prepare` runs before timeline ownership is chosen. It arms the existing read-only marker hook while AnoMech is loaded outside a bound server duty. The chat callback copies only bounded local SystemMessage announcements through an atomic mailbox; it never changes native state or sends commands. Start text maps the supported zone/scenario. Reserved simulated NPC IDs with known boss/action/status evidence provide a fallback. AnoMech being loaded alone is insufficient to identify a scenario. No IPC contract or reflection into AnoMech is assumed.

Source reference: [AnoMech d3a0bdf](https://github.com/anomek/AnoMech/tree/d3a0bdf68f92c47ea03a8d2e4aebaefb7790e6d5), `Core/Game/ScenarioSession.cs`, `Core/Scenarios/IScenario.cs` and `Core/Native/Implementations/BattleCharas.cs`. Observed message/actor contracts may change in later AnoMech versions. No AnoMech source is embedded.

`AutomaticPracticeLifecycle` assigns each announced run a new generation, even when client territory, actors and InCombat are unchanged. Missing actors expire ownership. LC aura loss re-arms LC separately. Preparing a generation clears old solver/queue/timeline state. The Update step uses the existing six-call P4 solver, basic cast observer or LC position observer. Practice frames carry the recognized encounter territory and an explicit practice combat clock; the client may still report its inn territory and InCombat=false. The server-duty adapters retain their existing polling and calibration rules.

Manual P4/LC recording and replay suspend automatic practice. Disabling the master/automatic switch, unloading AnoMech, logging out or entering a server duty clears queued messages and removes its hook. Echo/Party selection on Home updates the existing route fields together. An existing mixed configuration is not silently rewritten. Native output still requires actual server party membership, the native bridge and shared pacing. LC output remains local Echo. Preset preferences never override those permissions. Replay sends no chat.

Automatic observation does not save continuous recordings. Tools retains explicit bounded capture and silent replay. Loading halfway through P4 waits for a new opening cast. Missing marker evidence suppresses final answers; unknown scenarios do not gain inferred mechanics. Basic packs need to be enabled and cover only their listed actor/action rules. Current-client automatic detection, native chat delivery and the new layout remain unverified in game.

The UI retains the Epithet-derived custom Midnight shell. Its four visible destinations are Home, Fights & callouts, Timeline and Tools; the previous Presets/Help destinations route into fight editing/tools. Nine additional pure-core regression groups exercise the automatic lifecycle and recorded six-call preservation. Hosted builds and live UI execution are separate from these checks.


## Build implementation

Version 0.7 replaces the published PowerShell build scripts with `tools/ReleaseBuilder`, a dependency-free .NET 10 console program. It performs locked restore, Release build, the 175 regression groups, strict ZIP/assembly checks and negative package checks. It generates the repository index and release assets. GitHub workflows invoke it through Bash; no PowerShell files are published. Retired scripts remain local and ignored.


## Selected UMAD channel migration (0.7.1)

Built-in UMAD resolved rules now use Party for Tsunami, Shout for Inferno and Yell for both Gaze calls and Thunder/Ice. At startup, PresetWorkspace copies the selected user UMAD document and applies only these six resolved-key route mappings. Text, disabled flags, profile identity and unrelated event rules remain unchanged. PresetStore validates and saves atomically with Presets.json.bak before configuration records UmadChannelLayoutVersion=1. Malformed/unreadable presets are preserved rather than rewritten. Later reloads honor the migration flag, so subsequent editor choices are not reset. Existing Echo, actual-party and public-channel permissions continue to govern dispatch. Two migration regression groups bring the total to 177.


## Real P3 LC Echo adapter (0.7.2)

RealUmadSession owns this adapter within its existing fresh-pull/territory/master gates. It reuses the already normalized marker stream and a separate RealLimitCutObserver; no additional native hook is installed. P3 is anchored by the observed early 0xC3F7 cast on BaseId 19504, corroborated by three existing numeric CST+ events (2.7-second cast). The simulation aura trigger is not assumed to be a verified real-server status trigger.

The adapter collects sequential known clone positions only after that phase anchor. Every numbered marker must belong to one of eight distinct living party members also visible as player objects. Missing calibration, unreliable markers, missing roster members or foreign owners fail closed. The existing position solver requires three stable consecutive placements and all eight numbers. Every result is sent directly through RealUmadSession.Echo; the shared outbox, preset channel overrides and native command bridge cannot receive LC assignments. P4 keeps its previous route/queue/calibration behavior. Resets clear both observers, and observing the P4 opener ends LC ownership.

RealLimitCutEcho defaults on within the enabled UMAD module; DisabledPhases umad/p3 can also suppress it. The module must be loaded before a fresh pull from P1. A reload in combat does not reconstruct synchronization retrospectively. DN Zenith orientation and radius-19 outer targets remain assumptions; actual placed waymarks and subsequent player movement are not validated. Player death after an issued plan can invalidate the strategy and does not cause a retarget solver to invent another answer.

183 offline groups pass. The real-adapter tests use three reconstructed recorded position windows and multiple normalized offsets, plus roster/stream/phase/reset guards. They verify the adapter and pure math, not real native object delivery or server execution. Current-client live validation remains required.


## Real LC Party transport (0.7.3)

RealLimitCutPartyChat defaults true. The legacy-named RealLimitCutEcho field remains the module enable flag so old saved preferences survive. RealUmadSession owns an independent RaidChatOutbox with a ten-second lifetime; ordinary queues retain three seconds. The eight computed assignments and optional separator are enqueued once with explicit Party output. Delivery requires Home Party, the native bridge and RealLimitCutObserver.CanDeliver. It uses TryShared with a fixed Party destination and never runs LC messages through preset projection, Yell/Shout or Echo fallback. Setting the LC Party option false selects the previous private Echo path.

CanDeliver checks reliable calibration/markers, P3 context and the same eight living party identities that owned the numbers. It becomes false on disablement, roster loss or P4 entry. Any loss clears the Party queue. The controller treats pending LC traffic as pending solver output, so custom timeline traffic cannot take its native slot. The common monotonic 1.1-second native budget still governs every send.

The supplied reference is https://pastebin.com/XPd2LZLT. Its 16 macro variants contain 128 position lines; the committed fixture retains only factual positions, not executable commands. Macro labels 1A/2B/3C/4D are rendered from the existing geometric sector identities A1/B2/C3/D4. Exact comparisons preserve all 128 outputs. Three transport/roster tests plus that reference test bring the total to 187 groups. Timing after the reconstructed position window is simulated; current-client hook/native/server delivery remains unverified.

## Guided preset editing and arena diagrams (0.7.4)

PresetEditorUi tracks the saved source identity separately from a detached draft. Built-in documents are automatically cloned in memory and are never saved on view or edit. Save validates, persists and selects the personal copy. Discard restores the original saved source, including observation-driven edits. Combat/practice save locks and output permissions are unchanged.

PresetEventBinding maps an observed event into its own ID domain and clears incompatible prior selectors/timing. It rejects unresolved markers and cast events without a verified NPC BaseId before modifying the draft. It preserves rule identity, phase, message, channel and arena target. Phase cast anchors are selected from the current territory's observed history. No future mechanics or IDs are inferred.

Schema 1 gains optional Arena and TargetAreaId fields, omitted when null. Old documents remain readable; older plugin builds reject documents using the new fields. Arena diagrams contain at most 64 named circles/rectangles in normalized -1..1 north-up diagram coordinates. They are not world-coordinate geometry or spatial runtime triggers. Validation bounds shape sizes, names, unique identities and rule references. Deleting a target in the editor expands its name into referencing messages before removing the reference, so instructions remain visible and editable.

PresetResolver.RenderRule supplies a referenced area's name for `{area}` expansion. Both existing solver overrides and CustomTimelineEngine use this path; the final plain-text length and command guards remain authoritative. Diagrams, rules and targets are copied, imported and atomically saved together. No actor sampling or movement-based mechanic detection was added.

## General callout workspace (0.7.5)

The main navigation contains Start, Presets and Activity. Diagnostics is anchored separately at the bottom. ReadableNavigationApplied migrates existing icon-only navigation once; compact mode can be reselected afterwards. Content surfaces no longer draw ambient particles. The theme, fonts, custom controls and window interaction remain unchanged.

Start reads the current client territory or automatic practice target instead of a last-observed/UMAD fallback. It shows practice output, manual session ownership and the active preset. End manual session saves active diagnostic captures or closes replay. Fight enabling lives alongside preset selection, with combat/practice locks preserved. Existing module and mute controls remain under Diagnostics > Encounter modules.

Recordings and the UMAD trigger simulator are collapsed diagnostic tools. Automatic recognition runs independently in IFramework.Update, regardless of which page is open or whether the window is visible.

AutomaticPracticeLifecycle retains an explicitly unsupported announcement and blocks fallback from lingering actors until another announced exercise or reset. Anonymous initial actor detection remains available when no unsupported exercise has been declared. No new encounter mappings, live IDs or solvers were added. Two lifecycle regressions bring the offline total to 196.
