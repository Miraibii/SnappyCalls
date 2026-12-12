# SnappyCalls

FFXIV Dalamud plugin for encounter callouts, custom fight/phase presets and a live combat timeline.

## Install

Copy this URL into `/xlsettings` → **Experimental → Custom Plugin Repositories**:

```text
https://raw.githubusercontent.com/Miraibii/SnappyCalls/main/repo.json
```

Save, open `/xlplugins`, install **SnappyCalls**, then use `/snappycalls`.

## Features

- Six UMAD P4 calls, including Real/Fake resolution.
- Basic-cast packs for UCOB, UWU, TEA, DSR, TOP and FRU.
- Editable presets, JSON import/export and Echo/Party output, with optional Yell/Shout rules.
- Live timeline with event IDs, names and times.
- AnoMech P3 Limit Cut Echo test; automatic real-duty LC is not enabled.

Enable the desired encounter before a fresh pull. For real UMAD, arm before P1 for calibration. Start with Echo, then select Party after verification. Real-duty recognition and native chat delivery still require in-game validation; basic packs are not complete fight solvers.

## Build

Requires Windows x64, .NET 10 SDK and PowerShell 7. Targets Dalamud API 15.

```powershell
./scripts/Build.ps1 -DownloadDalamud
```

Includes 166 offline test groups. See [architecture](docs/ARCHITECTURE.md) and [changelog](CHANGELOG.md). [MIT license](LICENSE).
