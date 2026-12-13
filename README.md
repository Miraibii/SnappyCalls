# SnappyCalls

FFXIV Dalamud plugin for encounter callouts, fight/phase presets and a live combat timeline.

Windows x64 · Dalamud API 15 · .NET 10 · MIT · Version 0.7.0.0

## Install

Copy this URL into `/xlsettings` → **Experimental → Custom Plugin Repositories**:

```text
https://raw.githubusercontent.com/Miraibii/SnappyCalls/main/repo.json
```

Install through `/xlplugins`, then open `/snappycalls`. The public repository index selects the published release; a local build does not update it.

## Use

- **Home:** enable callouts and select Echo or Party for real fights and automatic AnoMech practice.
- **Fights & callouts:** choose Ultimate, Extreme Trial or Savage; enable a fight, change phase/call switches or edit a preset.
- **Timeline:** inspect observed IDs, mechanic names and times.
- **Tools:** optional recordings, silent replay, simulator, help and diagnostics.

**AnoMech:** automatic detection is on by default. Start a supported exercise in AnoMech; no Start Test button is needed. UMAD P4 uses the six group calls. Other Ultimates use their enabled basic-cast rules. Each announced restart resets the observer. P3 Limit Cut uses DN/Zenith waymarks and stays Echo-only. If loaded halfway through P4, restart the exercise so the opening cast can synchronize it. Manual recordings and replay pause automatic detection.

For real UMAD, enable the encounter before a fresh pull from P1 for calibration. Closing the window keeps observation active. Start with Echo, then select Party after verification. Actual server party membership is required for public output. Yell/Shout preset rules also need the explicit permission under Home > More options. Existing preferences and presets are preserved.

## Coverage

Six UMAD P4 group calls, including Real/Fake resolution. UCOB, UWU, TEA, DSR, TOP and FRU provide basic-cast packs, not complete fight solvers. Custom presets support JSON import/export and per-rule chat channels. Unsupported AnoMech mechanics do not gain automatic solvers. Real-duty LC is not enabled.

Real-duty recognition, automatic practice detection, native chat delivery and the new UI still require current-client validation. Offline tests do not guarantee live accuracy. See [architecture and evidence](docs/ARCHITECTURE.md) and [changelog](CHANGELOG.md).

## Build

Install the .NET 10 SDK:

```text
dotnet run --project tools/ReleaseBuilder -- --download
```

Includes 175 offline test groups and package validation. `artifacts/latest.zip` contains the DLL, plugin manifest and dependency description. For developer loading, use the absolute path to `SnappyCalls/bin/Release/SnappyCalls.dll`; keep adjacent files and disable older copies.

The GitHub Prepare release workflow generates verified release assets and a reviewable draft. Update the public repository index to the matching manifest/download when publishing a new version. Do not upload personal configuration, logs or recordings. Check `/xllog` and the Home status when diagnosing missing output.

[MIT](LICENSE). The custom Midnight frontend/assets were adapted from the owner's Epithet plugin with authorization. Runtime dependencies retain their own licenses.
