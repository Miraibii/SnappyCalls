# Changelog

## 0.7.5.0 - 2026-12-13

- Use Start, Presets and Activity as main navigation, with Diagnostics anchored separately below. Enable labelled navigation once; compact mode remains optional.
- Move recordings, replay, simulator and compatibility settings into collapsed diagnostic sections. Remove tutorial footers, theme marketing text and decorative content backgrounds.
- Show the actual fight, active preset and automatic AnoMech state. Add End manual session and put fight enable directly in the preset editor.
- Block stale actor recognition after unsupported exercise announcements; resume after a supported restart or observer reset.
- Preserve existing combat IDs, six-call UMAD P4 behavior, LC routing and saved presets. Automatic practice coverage has not expanded to arbitrary custom fights.
- Pass 196 offline test groups. Visual interaction and actual chat delivery still require current-client checks.

## 0.7.4.0 - 2026-12-13

- Simplify the custom Midnight workspace into Start, Presets, Observations and Advanced; move explanatory and technical details behind tooltips and disclosure controls.
- Edit bundled templates directly as detached personal copies, preserving the original on discard. Keep explicit Save and existing fight/output permissions.
- Select observed cast/status/marker/computed events and phase anchors by name instead of typing IDs. Preserve message, phase and channel when rebinding a mechanic.
- Add portable north-up arena diagrams with named circles/rectangles, drag placement, per-rule targets and `{area}` message expansion. These are authored strategy targets, not spatial detection or automatic safe-zone prediction.
- Pass 194 offline test groups; staged build only. Current-client visual layout and native chat delivery still need in-game verification.


## [0.7.3.0] - 2026-12-13

### Changed

* Real UMAD P3 LC defaults to Party-only output through a dedicated paced queue. All eight numbered lines use /p, independent of P4 preset routes. No Yell/Shout or Echo fallback is used in Party mode. Home Party permission, native availability, calibrated markers and roster guards still apply.
* LC uses a ten-second bounded queue, keeping the existing three-second limit for other callouts. Reset, pause, invalid roster/stream and P4 entry cancel pending LC lines. An optional separator uses the same Party channel.
* LC text matches the supplied DN Zenith macro spelling: 1A, 2B, 3C and 4D. Geometry and number allocation are unchanged. All 16 macro variants and 128 lines are checked against the supplied reference.

### Added

* Three Party transport/roster tests and one exact-macro reference test. Total 187 groups. Reconstructed windows with simulated native-slot contention retain over three seconds before the first charge for the final numbered line.

AnoMech LC stays Echo-only. Current-client Party delivery and real encounter recognition still require live validation. Simulated queue timing is not a server delivery acknowledgement.

## [0.7.2.0] - 2026-12-13

### Added

* Experimental real UMAD P3 LC Echo adapter using the existing DN/Zenith solver. Requires a fresh pull, calibrated server markers, the observed P3 entry cast (0xC3F7 on BaseId 19504), sequential clone placement and eight living party players.
* LC number owners are checked against the actual party/player roster. Unknown/foreign owners, missing calibration, marker loss or incomplete parties suppress output. The real adapter does not depend on the simulation-only aura trigger.
* Six real-adapter regression groups cover three reconstructed position windows with multiple server offsets, preserved lead, no duplicates, foreign roster rejection, missing synchronization, resets and P4 transition. Total 183 groups.

### Changed

* Real P3 LC is enabled by default within the enabled UMAD module, with its own Echo-only switch under Fights & callouts. LC bypasses all preset/shared routing and never sends Party, Yell or Shout. P4 routing is unchanged.

Current-client server position observation and marker delivery remain unverified. Offline fixtures reconstruct placement onset from recorded effects. This does not guarantee live success or handle a dead player's random charge retarget. Loading/reloading during combat waits for a new pull from P1.

## [0.7.1.0] - 2026-12-13

### Changed

* UMAD mixed-channel preset: Tsunami uses Party, Inferno uses Shout, both Gaze calls and Thunder/Ice use Yell. Text, solver timing and section separators are preserved. On first load, the selected UMAD profile receives only those channel changes; text, mute flags, profile identity and other custom rules are preserved. The previous preset file is backed up as Presets.json.bak. Echo/public-channel permissions remain authoritative.
* Two migration regression groups verify idempotence, JSON roundtrip, retained text/mutes and unrelated rule/fight isolation. Total 177 groups.

## [0.7.0.0] - 2026-12-13

### Added

* Automatic AnoMech observation, enabled by default. Supported exercises no longer require Start Test or recording. Local scenario-start messages and simulated actor evidence select the existing UMAD P4, P3 LC or Ultimate basic-cast observer.
* Automatic reset on announced restarts, supported scenario changes and lost simulation context. Manual recordings/replay take exclusive ownership. A server duty never uses the automatic practice path.
* Nine regression groups for scenario mapping, client-combat-independent recognition, all six pack scopes, repeated runs, lost context, LC aura gating and six-call captured P4 replays. Total 175 groups.

### Changed

* Replaced published PowerShell build scripts with a C# release builder. GitHub workflows keep build/test/package validation without PowerShell files.
* Four navigation sections: Home, Fights & callouts, Timeline and Tools. Fight selection displays one detailed fight; preset editing stays in the same section.
* Home provides one Echo/Party choice for real fights and automatic practice, a clear current status and six recent calls. Existing saved route choices are preserved until a route is selected.
* Recording, replay, simulator and diagnostics are optional tools. Appearance and public-channel options are collapsed on Home. Midnight remains the only theme.
* The practice timeline uses the recognized fight territory instead of always identifying practice as UMAD.

Automatic practice uses existing supported rules, not a complete solver for every AnoMech scenario. P3 LC remains Echo-only; real-duty LC is not enabled. Current-client automatic detection, layout and native chat delivery still need in-game validation.

## [0.6.0.0] - 2026-12-12

### Added

* GitHub Desktop publication preparation: MIT license, package locks, .NET SDK selection, issue/PR templates, read-only build CI and a separate draft-release workflow.
* Build/package/index scripts, exact ZIP/assembly checks, automatic repository/release URLs, checksums and eight publishing smoke checks. GitHub Actions syntax checked with actionlint; hosted execution remains pending first upload.
* Explicit P3 Limit Cut Echo test under Practice & Replay. Recognizes known LC clone placement order and all eight numbered markers, then displays DN/Zenith adjacent-waymark targets once.
* Bounded numeric LC captures, local request timing, silent replay and recording-path copy. No public/native LC output or automatic real-duty LC activation.
* Twelve LC regression groups and three reconstructed real-position fixtures. Total 166 groups.

### Changed

* Removed Settings from sidebar navigation. Display/panel controls moved to Overview; advanced ID/output tools moved to Practice & Replay > Diagnostics. Preferences remain intact.
* P4 and LC practice/replay modes are mutually exclusive. Starting capture requires leaving combat and arming before an exercise.

Actual AnoMech object/marker delivery and the new UI remain Unverified. Reconstructed fixtures approximate clone placement timing from recorded appearance effects; they are not a live capture.

## [0.5.0.0] - 2026-12-12

### Added

* Per-rule Party, Yell and Shout destinations in presets, with a default-off public-channel switch. Global Echo stays private. All channels use one pacing budget and actual-party guards.
* Optional Puddles / Lines / Cones UMAD profile: Shout for Inferno/Tsunami, Yell for final element results and unchanged Gaze. The original default profile remains intact.
* Observed UMAD `{set}` metadata for correct 1/2 numbering even when Tsunami precedes Inferno.
* Seven regression groups for route permissions, fixed command construction, import/queue metadata, real-capture set order, missing-context rejection, silent preview and mixed-channel timing. Total 154 groups.

### Changed

* Section separators follow their final instruction's channel. Native output histories retain the requested channel name.

P3 Limit Cut feasibility was checked against three existing real replay windows. Number markers and Blaster positions/headings exist, but LC is not integrated into live callouts in this build. Actual Yell/Shout delivery remains Unverified.

## [0.4.1.0] - 2026-12-12

### Changed

* Kept only Midnight and removed the theme picker. Existing theme preferences resolve and normalize to Midnight.
* Updated Midnight to deep blue-violet surfaces, lavender controls and a soft purple background shimmer based on the supplied Discord screenshot.
* Retained reduced motion, compact navigation and window controls. Encounter logic and callouts are unchanged.


## [0.4.0.0] - 2026-12-11

### Changed

* Replaced the settings tab strip with an Epithet-derived Atelier workspace: custom frame, labelled navigation, six themes, typography, ambient backgrounds, animated controls and cards.
* Consolidated the master switch and live Echo/Party route on Overview. Kept practice output separate.
* Separated preset callouts, fight metadata and JSON transfer. Callout text comes first; trigger conditions are expandable.
* Added encounter search and difficulty selection, a compact timeline table with event details, and dedicated practice/settings/help pages.
* Kept all existing solver, preset, recording, simulator, marking and output controls. Optional personal panels use the same theme.

### Added

* Appearance settings for themes, reduced motion and compact navigation. No dependency or target-framework changes.
* Five regression groups for theme availability/contrast, resize anchoring, stable corner resizing, header reachability and background cropping. Total 147 groups.

Built and automatically tested; actual in-game UI rendering and interaction remain Unverified. Existing 0.3.0.0 archives remain available for rollback.

## [0.3.0.0] - 2026-12-11

### Added

* Preset editor with detached drafts, read-only built-in profiles, cloning, phases, custom texts, conditions, channels and validated JSON import/export.
* Ultimate / Extreme Trial / Savage fight lists. Unknown user fights can be created and explicitly enabled; no unsupported fight solver is implied.
* Seven built-in presets containing 50 basic overrides and 12 exact-result UMAD variants. The default UMAD solver still emits its six original instructions.
* Bounded live timeline with names from game data, hex/decimal IDs, pull/phase times, cast durations, status parameters, sources and occurrences.
* Explicit phase cast anchors, delayed observed rules and separately labeled expected time rules.
* Silent selected-preset replay against observed history, diagnostic JSON clipboard export and selected-profile metadata in recordings.
* Thirty-eight regression groups for preset safety/storage, timeline rules, UMAD projection, shared output budget and lifecycle boundaries. Total 142 groups.

### Changed

* All native Party sources share a 1.1-second budget. Existing solver queues take priority over additional custom traffic.
* Global Echo cannot be overridden by imported Party preferences. Unsafe/ambiguous presets are rejected before application.
* Raw/unresolved markers remain visible but cannot trigger custom rules. Marker rules use verified normalized adapters only.
* Profile/phase changes clear stale custom delays; fresh AnoMech openers reanchor custom P4 timing.

### Fixed

* Inspection remains available when real UMAD was loaded mid-combat, while its outgoing calls correctly wait for a fresh pull.
* Computed answers retain their original result selector for editing and queued validation.

The new interface and data lookup have been built and automatically tested where pure-core execution applies. Actual UI rendering and Party delivery remain unverified. Expected timeline rows are user-configured predictions, not automatically discovered future actions.
## [0.2.1.0] - 2026-12-10

### Fixed

* Corrected the real-UMAD first-marker baseline from stale 237 to current 218 (P1 tankbuster 0xDA). The former constant could report successful calibration while shifting all Kefka markers away from their known IDs and suppressing final calls.

### Added

* Offline BossMod replay audit tool using the locally installed parser, without a plugin dependency or game/chat execution.
* Three sanitized real-UMAD P4 replay windows from an existing December 1 duty recording. Each produces six unique instructions and six simulated Party requests. Two complete final resolutions independently corroborate all six answers; one wipe does not contain final impact evidence.
* Nine regression groups for the actual baseline, per-pull calibration/queue reset, repeated snapshots, real attack variants and final lead after Party pacing. Total 104 groups.

Final simulated requests retain more than 6.6 seconds / 5.4 seconds before estimated Mana Release end. Actual native hook arguments, ICondition continuity through phase transitions and server Party delivery remain unverified. Imported events are resampled value snapshots, not a new game-memory capture.

## [0.2.0.0] - 2026-12-10

**Identity change:** SnazzyReworked is now SnappyCalls. Disable the old developer plugin entry and use the new DLL and `/snappycalls` command. The source folder, solution, projects, manifest, assemblies and namespaces were renamed. Legacy settings import create-new only; original files and recordings remain unchanged.

### Added

* Main panel with a true master switch, Echo/Party selection, live status and output history.
* Encounter catalog with phase-group and individual-call switches for seven Ultimates.
* Fifty source-reviewed basic cast rules: UCOB8, UWU7, TEA6, DSR11, TOP10 and FRU8. All default disabled. UMAD retains its six-call P4 solver.
* Actor/action matching, fresh-onset deduplication, helper coalescing, late-cast rejection, queued output and bounded numeric recordings for the new packs.
* Legacy JSON/profile migration and duplicate-old-plugin protection.
* Twenty-four test groups for migration, catalog facts, generic observation, output selection, fallback and time-origin reset.

### Changed

* Phase/call switches filter output after observation; muting does not corrupt solver progression.
* Native failures fall back to all still-valid queued local instructions. Basic/UMAD saves allow two bounded captures pending instead of losing a second capture during an earlier write.
* Active practice requests a save on unload. Save completion is processed even while master output is paused.

### Fixed

* Master-off now gates the real UMAD route and practice as well as the legacy route.
* Resetting the party queue clears its old time origin, so a new exercise can announce early calls.
* Pending queue metadata retains call identity and is checked before dispatch.

The new packs are basic cast announcements, not full encounter/position solvers. UWU gaol assignments need an action-target feed and are not implemented. Real execution, strategy timing and Party delivery remain unverified; this is a validation build, not a production release.

## [0.1.5.0] - 2026-12-10

### Added

* Explicit AnoMech Practice Echo / Party selection. Live practice can send real `/p` requests from the local character; replay remains silent.
* Five test groups using a second sanitized user capture to check all six instructions, later attack variants, party pacing, route guards and incomplete captures.
* Rejection of AnoMech's simulated-only party ID when choosing practice party output.

### Changed

* Normal Echo and legacy callouts no longer include the plugin name. Practice startup no longer prints an informational chat line.
* Personal panels are hidden by default and once for existing configurations. Users can re-enable them in General; positions remain saved.
* Practice recordings retain actual output destinations and original cue times when party requests are queued.

### Fixed

* Documentation now distinguishes early stored Gaze/Chaos answers from instructions to move immediately, and separate final-element lines from paired output.

The latest complete 0.1.4 capture has six correct cue-based requests. Final results match later helpers with 6.753 seconds of estimated Mana Release lead. Instant gaze resolution, player mistakes, real-duty execution and party server delivery remain unverified.

## [0.1.4.0] - 2026-12-10

### Added

* Experimental real-UMAD observer with fresh-pull arming, first-marker offset calibration and automatic P4 recording.
* Echo/Party selection for real-duty group calls and an explicit manual party-output test.
* Nineteen test groups for limited raid output, missing data, offset calibration, party queue policy and comparison with later observed attack variants.

### Changed

* Normal practice and real-duty chat now has at most six mechanic instructions: two gazes, Inferno, Tsunami, Thunder and Ice.
* Personal debuffs, Mystery Magic and charge intermediates remain in panels/trace instead of group chat.
* Group wording uses the requested `AOE (MOVE)` and `Ice` labels. Separators remain optional.
* Party requests contain only the instruction; FFXIV supplies the character's sender identity.
* Native game commands require the framework update thread.

### Fixed

* Personal-debuff parsing failures no longer affect independently observed group truth.
* A late Grand Cross cannot shift the second gaze into the first slot.
* Queued party instructions expire instead of being sent after a long pause, and preserve their original observation timestamps.

Server-duty behavior and native party delivery remain unverified. Practice/replay never send party messages.

## [0.1.3.0] - 2026-12-10

### Added

* `--------------` after each important normal-chat callout section.
* Optional raw diagnostic chat and a separate raw trace view.
* Generated-callout observation/request timestamps in new recordings; existing recordings remain readable.
* Eleven regression groups, including a sanitized replay of an actual AnoMech exercise.

### Changed

* Normal Echo uses original SnazzyP4 announcement wording and combines known body/movement instructions.
* Kefka messages identify numbered tells, charge values and final results.
* No scheduled reminders; each result is announced when its required observations are known.

### Fixed

* Final Kefka resolution no longer waits for the Mana Release cast or the other element's cue.
* Raw combined release hints no longer appear beside the calculated result in normal chat.
* Charge status arriving before its visual cue is still recognized as charge data.

## [0.1.2.0] - 2026-12-09

### Added

* Live Test / Echo tab for AnoMech's Kefka Says exercise, without manual ID-profile setup.
* Immediate local Echo for newly observed boss truth statuses, local mechanic debuffs and Kefka visual hints.
* Read-only native headmarker observation, with visible setup errors and bounded event buffering.
* Numeric observation recording, asynchronous saving and silent replay of the last saved recording.
* Fifteen source-derived test groups for the new observer and recording format.

### Fixed

* AnoMech real/fake recognition reads boss status parameters instead of assuming distinct cast IDs.
* AnoMech short/long assignment uses the first-wave 51/76s and second-wave 36/61s durations.
* Mid-exercise capture echoes visible hints without guessing first/second set assignments.

### Changed

* Test mode suppresses regular party messages and self marking. It always uses local Echo.
* The legacy configured cast adapter remains available but is explicitly not a verified P4 profile.

Native observation and live mechanic accuracy remain unverified in game.

## [0.1.1.0] - 2026-12-09

### Added

* Live cast/status snapshot adapter for configured Kefka phase 4 actors and territories.
* Support/DPS resolutions in three movable, chronological panels.
* Automatic Last Fake XOR from mapped initial tells and final cues.
* Versioned, validated encounter ID profile and short/long threshold.
* Optional local Echo, party callouts and self marking.
* Isolated out-of-combat simulator and observation replay tests.
* Wipe, duty completion, combat exit and session reset handling.

### Changed

* Current Dalamud compatibility uses API 15 and .NET 10 instead of the requested .NET 8.

### Fixed

* None; initial implementation.

### Removed

* None; initial implementation.

Live encounter behavior remains unverified. No production encounter IDs are supplied.
