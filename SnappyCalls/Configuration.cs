using Dalamud.Configuration;
using SnappyCalls.Core;

namespace SnappyCalls;

/// <summary>Persisted local UI and output preferences. Runtime encounter state is never persisted.</summary>
[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    /// <summary>Configuration schema version.</summary>
    public int Version { get; set; } = 1;

    /// <summary>Whether to use the support positions A/D instead of the DPS positions C/B.</summary>
    public bool IsSupport { get; set; }

    /// <summary>Enables live observation inside configured territories.</summary>
    public bool LiveEnabled { get; set; } = true;

    /// <summary>Shows the three independent, movable encounter panels.</summary>
    public bool ShowPanels { get; set; }

    /// <summary>Records the one-time migration to hidden personal panels. Users may re-enable them afterwards.</summary>
    public bool ChatOnlyLayoutApplied { get; set; }

    /// <summary>Automatically observes supported AnoMech exercises without starting a recording.</summary>
    public bool AutoAnoMech { get; set; } = true;

    /// <summary>Explicitly sends live AnoMech practice callouts to an actual party. Replay never sends chat.</summary>
    public bool AnoMechPartyChat { get; set; }

    /// <summary>Enables local echo callouts, or party output if explicitly selected.</summary>
    public bool ChatEnabled { get; set; }

    /// <summary>Sends callouts to party chat instead of local echo. Requires the native command bridge.</summary>
    public bool PartyChat { get; set; }

    /// <summary>Enables the native bridge for party messages and self marking.</summary>
    public bool NativeCommands { get; set; }

    /// <summary>Marks only the local player when a personal spread is resolved.</summary>
    public bool SelfMarking { get; set; }
    /// <summary>Retained for older configurations. Raw diagnostics now remain in the trace rather than normal chat.</summary>
    public bool DetailedTestEcho { get; set; }
    /// <summary>Enables the built-in server-duty observer. Enable before a fresh pull; server execution remains unverified.</summary>
    public bool EnableRealUmad { get; set; }
    /// <summary>Sends the six real-duty group callouts via /p from the local character. Practice has its own output choice.</summary>
    public bool UmadPartyChat { get; set; }
    /// <summary>Adds a separator after each group-callout batch.</summary>
    public bool SeparateCallouts { get; set; } = true;

    /// <summary>Enabled basic-cast packs, by stable encounter ID. Newly added packs remain disabled.</summary>
    public HashSet<string> EnabledUltimatePacks { get; set; } = [];

    /// <summary>Disabled phase keys in the form encounter/phase. Observation still runs to retain state.</summary>
    public HashSet<string> DisabledPhases { get; set; } = [];

    /// <summary>Disabled individual call keys in the form encounter/call.</summary>
    public HashSet<string> DisabledCallouts { get; set; } = [];

    /// <summary>Requests real party output for the basic-cast packs; default is private Echo.</summary>
    public bool UltimatePartyChat { get; set; }

    /// <summary>Shows whether preferences were imported from the previous plugin name.</summary>
    public bool ImportedLegacyConfiguration { get; set; }

    /// <summary>Active profile identity per territory. Existing solver and module switches remain authoritative.</summary>
    public Dictionary<uint, string> ActivePresets { get; set; } = [];

    /// <summary>Explicitly enables user-created fights that have no built-in solver. Newly created fights remain muted.</summary>
    public HashSet<uint> EnabledCustomFights { get; set; } = [];

    /// <summary>Collects bounded, observed NPC events for the timeline. Does not itself enable chat.</summary>
    public bool TimelineEnabled { get; set; } = true;

    /// <summary>Compatibility preference; all saved theme IDs are migrated to Midnight.</summary>
    public string UiTheme { get; set; } = "midnight";

    /// <summary>Disables decorative UI transitions and ambient movement.</summary>
    public bool ReduceUiMotion { get; set; }

    /// <summary>Uses the compact icon rail instead of labelled navigation.</summary>
    public bool CompactNavigation { get; set; }
    /// <summary>One-time migration to readable navigation; compact mode stays available afterwards.</summary>
    public bool ReadableNavigationApplied { get; set; }

    /// <summary>Allows explicit per-rule Yell/Shout overrides when live/practice shared output is enabled. Echo stays private.</summary>
    public bool AllowPublicPresetChannels { get; set; }

    /// <summary>One-time migration of the selected UMAD profile to the requested Party/Shout/Yell layout.</summary>
    public int UmadChannelLayoutVersion { get; set; }

    /// <summary>Legacy-named enable flag for real UMAD P3 LC assignments after fresh-pull calibration.</summary>
    public bool RealLimitCutEcho { get; set; } = true;

    /// <summary>Sends real P3 LC through Party only, with no Echo fallback. Home must also allow Party.</summary>
    public bool RealLimitCutPartyChat { get; set; } = true;

    internal bool Allows(string encounter, string phase, string call)
        => CalloutSelection.Allows(LiveEnabled, encounter == "umad" ? EnableRealUmad : EnabledUltimatePacks.Contains(encounter),
            DisabledPhases, DisabledCallouts, encounter, phase, call);

    internal bool AllowsUmadCall(string call, bool practice = false)
        => CalloutSelection.Allows(LiveEnabled, practice || EnableRealUmad, DisabledPhases, DisabledCallouts, "umad", "p4", call);

    internal void Normalize()
    {
        UiTheme = "midnight";
        EnabledUltimatePacks ??= [];
        DisabledPhases ??= [];
        DisabledCallouts ??= [];
        ActivePresets ??= [];
        EnabledCustomFights ??= [];
    }

    internal PlayerRole Role => IsSupport ? PlayerRole.Support : PlayerRole.Dps;
}
