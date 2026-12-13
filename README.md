# SnappyCalls

FFXIV Dalamud plugin for encounter callouts, fight/phase presets and a live combat timeline.

Windows x64 · Dalamud API 15 · .NET 10 · MIT · Version 0.7.5.0

## Install

Copy this URL into `/xlsettings` → **Experimental → Custom Plugin Repositories**:

```text
https://raw.githubusercontent.com/Miraibii/SnappyCalls/main/repo.json
```

Install through `/xlplugins`, then open `/snappycalls`. The public repository index selects the published release; a local build does not update it.

## Use

- **Start:** enable callouts and select Echo or Party for real fights and automatic AnoMech practice.
- **Presets:** choose Ultimate, Extreme Trial or Savage; enable a fight and edit its mechanics, messages or arena targets.
- **Activity:** create callouts from observed mechanics; IDs are copied automatically.
- **Diagnostics:** optional recordings, silent replay and troubleshooting. No recording is required for automatic practice.

**AnoMech:** automatic detection is on by default. Start a supported exercise in AnoMech; no Start Test button is needed. UMAD P4 uses the six group calls. Other Ultimates use their enabled basic-cast rules. Each announced restart resets the observer. P3 Limit Cut uses DN/Zenith waymarks and stays Echo-only. If loaded halfway through P4, restart the exercise so the opening cast can synchronize it. Manual recordings and replay pause automatic detection.

Recognition needs a matching preset or built-in mechanic; this is not a complete solver for every fight.

For real UMAD, enable the encounter before a fresh pull from P1 for calibration. Closing the window keeps observation active. Start with Echo, then select Party after verification. Actual server party membership is required for public output. Yell/Shout preset rules also need the explicit permission under Start > Options. Existing preferences and presets are preserved.


[MIT](LICENSE). The custom Midnight frontend/assets were adapted from the owner's Epithet plugin with authorization. Runtime dependencies retain their own licenses.
