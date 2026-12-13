using System.Text.Json.Serialization;

namespace SnappyCalls.Core.Presets;

/// <summary>Top-level fight list category. It does not imply any implemented encounter coverage.</summary>
public enum FightCategory
{
    /// <summary>Ultimate duties.</summary>
    Ultimate,
    /// <summary>Extreme trials.</summary>
    ExtremeTrial,
    /// <summary>Savage raids.</summary>
    Savage,
}

/// <summary>Observable or explicitly scheduled condition for a user callout.</summary>
public enum PresetTriggerKind
{
    /// <summary>Changes an existing solver's answer after its mechanics have been resolved.</summary>
    ResolvedCall,
    /// <summary>A newly observed NPC cast start.</summary>
    CastStart,
    /// <summary>A newly observed status or parameter change.</summary>
    StatusGain,
    /// <summary>An observed marker event.</summary>
    Marker,
    /// <summary>A user-configured expected time relative to the selected phase anchor.</summary>
    Timeline,
}

/// <summary>Callout destination preference; runtime still enforces master, native and party checks.</summary>
public enum PresetOutput
{
    /// <summary>Use the active live/practice destination.</summary>
    Inherit,
    /// <summary>Keep this instruction local.</summary>
    Echo,
    /// <summary>Request party output only when the runtime permits it.</summary>
    Party,
    /// <summary>Request yellow Yell output when public preset channels are explicitly allowed.</summary>
    Yell,
    /// <summary>Request orange Shout output when public preset channels are explicitly allowed.</summary>
    Shout,
}

/// <summary>Portable, data-only callout profile for a single fight and its phase groups.</summary>
public sealed class EncounterPreset
{
    /// <summary>Supported document schema, currently one.</summary>
    public int Version { get; set; } = 1;
    /// <summary>Stable profile identity. Imported or cloned documents receive a new user identity.</summary>
    public string Id { get; set; } = "user-" + Guid.NewGuid().ToString("N");
    /// <summary>Display name of this strategy or profile.</summary>
    public string Name { get; set; } = "New preset";
    /// <summary>Stable fight identity, distinct from the user profile identity.</summary>
    public string EncounterId { get; set; } = "custom-" + Guid.NewGuid().ToString("N");
    /// <summary>Fight display name.</summary>
    public string FightName { get; set; } = "New fight";
    /// <summary>Parent category in the encounter list.</summary>
    public FightCategory Category { get; set; } = FightCategory.Ultimate;
    /// <summary>Verified TerritoryType row ID. Zero is invalid.</summary>
    public uint TerritoryId { get; set; }
    /// <summary>Ordered phase groups; the first group starts at pull zero unless it has an explicit anchor.</summary>
    public List<PresetPhase> Phases { get; set; } = [new()];
    /// <summary>Enabled and disabled custom instructions or existing-answer overrides.</summary>
    public List<PresetRule> Rules { get; set; } = [];
    /// <summary>Optional north-up strategy diagram, in normalized coordinates rather than live world positions.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PresetArena? Arena { get; set; }
    /// <summary>Whether this identity belongs to the immutable built-in namespace; not trusted from imported data.</summary>
    [JsonIgnore]
    public bool IsBuiltIn => Id?.StartsWith("builtin-", StringComparison.Ordinal) == true;
}

/// <summary>Phase label and optional observed cast anchor. Names alone do not detect a phase transition.</summary>
public sealed class PresetPhase
{
    /// <summary>Stable phase identity within the profile.</summary>
    public string Id { get; set; } = "p1";
    /// <summary>Display name.</summary>
    public string Name { get; set; } = "Phase 1";
    /// <summary>Mutes this phase's outputs without stopping anchor or observer progression.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Cast action that establishes this phase's time zero, or zero when no anchor is configured.</summary>
    public uint StartActionId { get; set; }
    /// <summary>Required actor BaseId for the phase anchor; must be nonzero when StartActionId is set.</summary>
    public uint SourceBaseId { get; set; }
}

/// <summary>Data-only rule. It cannot execute commands, scripts, marking or movement.</summary>
public sealed class PresetRule
{
    /// <summary>Stable instruction identity within this profile.</summary>
    public string Id { get; set; } = "rule-" + Guid.NewGuid().ToString("N");
    /// <summary>Existing phase group identity.</summary>
    public string PhaseId { get; set; } = "p1";
    /// <summary>Mechanic label for the editor and expected timeline.</summary>
    public string Label { get; set; } = "New callout";
    /// <summary>Whether this instruction may be emitted.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Condition source.</summary>
    public PresetTriggerKind Trigger { get; set; } = PresetTriggerKind.CastStart;
    /// <summary>Existing solver key, such as gaze:0 or ice, when Trigger is ResolvedCall.</summary>
    public string ResolvedCallId { get; set; } = "";
    /// <summary>Optional exact original answer. Null applies to every answer for this key.</summary>
    public string? ExpectedResult { get; set; }
    /// <summary>Required cast action for CastStart rules.</summary>
    public uint ActionId { get; set; }
    /// <summary>Required NPC BaseId for casts, or optional actor filter for status/marker rules.</summary>
    public uint SourceBaseId { get; set; }
    /// <summary>Required status ID for StatusGain rules.</summary>
    public uint StatusId { get; set; }
    /// <summary>Optional exact status parameter.</summary>
    public ushort? StatusParam { get; set; }
    /// <summary>Required observed marker ID for Marker rules.</summary>
    public uint MarkerId { get; set; }
    /// <summary>Expected time in seconds from phase zero, used by Timeline rules.</summary>
    public double AtSeconds { get; set; }
    /// <summary>Delay from observed event; only Timeline rules may use a negative offset.</summary>
    public double OffsetSeconds { get; set; }
    /// <summary>Instruction text. Supports {default}, plus {set} for resolved UMAD set mechanics.</summary>
    public string Text { get; set; } = "{default}";
    /// <summary>Preferred destination; live runtime guards remain authoritative.</summary>
    public PresetOutput Output { get; set; } = PresetOutput.Inherit;
    /// <summary>Optional named diagram target expanded by the {area} message token.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetAreaId { get; set; }
}

/// <summary>Portable strategy diagram; does not detect safe zones or trigger on player movement.</summary>
public sealed class PresetArena
{
    /// <summary>Round boundary when true, square otherwise.</summary>
    public bool Round { get; set; } = true;
    /// <summary>Named target regions, at most 64.</summary>
    public List<PresetArenaArea> Areas { get; set; } = [];
}

/// <summary>A circle or rectangle in normalized -1..1 diagram space; north is negative Y.</summary>
public sealed class PresetArenaArea
{
    /// <summary>Stable identity referenced by rules.</summary>
    public string Id { get; set; } = "area-" + Guid.NewGuid().ToString("N");
    /// <summary>Plain callout destination name.</summary>
    public string Name { get; set; } = "New area";
    /// <summary>Circle when true, rectangle otherwise.</summary>
    public bool Round { get; set; } = true;
    /// <summary>Horizontal center.</summary>
    public float X { get; set; }
    /// <summary>Vertical center.</summary>
    public float Y { get; set; }
    /// <summary>Horizontal half-size; also circle radius.</summary>
    public float RadiusX { get; set; } = .15f;
    /// <summary>Vertical half-size for rectangles.</summary>
    public float RadiusY { get; set; } = .15f;
}

/// <summary>A resolved answer after optional profile overrides. Does not itself send chat.</summary>
/// <param name="Enabled">False suppresses this instruction.</param>
/// <param name="Text">Plain validated message.</param>
/// <param name="Output">Requested route.</param>
/// <param name="RuleId">Matched rule, or empty for the unchanged answer.</param>
public sealed record PresetResolution(bool Enabled, string Text, PresetOutput Output, string RuleId);
