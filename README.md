# SnappyCalls

A configurable FFXIV Dalamud plugin with encounter callouts, fight/phase presets and a live combat timeline.

Windows x64 · Dalamud API 15 · .NET 10 · MIT

## Features

- Six UMAD P4 calls: two Gaze calls, Inferno, Tsunami, Thunder and Ice, including Real/Fake resolution.
- Basic-cast packs for UCOB, UWU, TEA, DSR, TOP and FRU. These are not complete fight solvers.
- Editable presets, JSON import/export and per-rule chat channels.
- Live inspection of visible event IDs, names and times.
- Explicit AnoMech P3 Limit Cut Echo test. Automatic real-duty LC is not enabled.

Real-duty recognition and native chat delivery still require in-game validation. Offline tests do not guarantee live accuracy. See [architecture and evidence](docs/ARCHITECTURE.md).

## Install and use

After a public, non-prerelease is published, copy the Dalamud repository URL from its release notes into `/xlsettings` > Experimental > Custom Plugin Repositories. Install through `/xlplugins`.

Open `/snappycalls`. Enable callouts and the desired encounter on Overview/Encounters. Start with Private Echo, then select Party after verification. Arm real UMAD before a fresh pull from P1 for marker calibration. Loading during combat waits for a new pull. Closing the window keeps observation active; a new pull resets state.

Clone a preset under Encounters to edit phase rules and callout text. Save the draft to apply edits. Global Echo stays private. Yell/Shout rules also require the explicit public-channel permission. Disable an older developer/plugin copy to avoid duplicate callers. Replay is silent; P3 LC practice is Echo-only.

Configuration and recordings stay in Dalamud's plugin configuration directory. Do not upload personal configuration, logs or recordings. Check the status line and `/xllog` if output is missing.

## Build

Install .NET 10 SDK and PowerShell 7, then run:

```powershell
./scripts/Build.ps1 -DownloadDalamud
./scripts/Test-Publishing.ps1 -ArchivePath artifacts/latest.zip
```

This restores locked dependencies, builds Release, runs 166 test groups and verifies the package. `artifacts/latest.zip` contains only the plugin DLL, manifest and dependency description. Dalamud runtime libraries are not redistributed. The official development reference download can change as Dalamud updates.

For developer loading, add the absolute path to `SnappyCalls/bin/Release/SnappyCalls.dll` in Dalamud's developer plugin locations. Keep adjacent files and reload outside combat.

## Publish

1. Extract this source folder. In GitHub Desktop choose File > New Repository and select its parent as Local Path, using `SnappyCalls` as the name. This initializes Git in the existing folder. Do not generate another README, license or ignore file.
2. Review and commit the source, then Publish repository with public visibility.
3. GitHub Actions runs Build and test. To prepare installation files, run Actions > Prepare release > Run workflow.
4. Review the draft release and publish it as a stable release. Its notes contain the generated Dalamud repository URL. No repository URL needs to be edited in source.

For later releases, update the project/manifest versions together and add a changelog entry. Existing releases are not overwritten. GitHub workflows have been checked locally; hosted execution starts after upload.

## Contribute and license

Run the build and publishing checks before proposing changes. Describe the affected fight, output mode and any game behavior still unverified. Attach only sanitized evidence.

[MIT](LICENSE). The frontend and background assets were adapted from the owner's Epithet plugin with authorization. Runtime dependencies retain their own licenses.

Build conventions follow [Dalamud SamplePlugin](https://github.com/goatcorp/SamplePlugin) and [custom repository documentation](https://dalamud.dev/plugin-publishing/custom-repositories/).