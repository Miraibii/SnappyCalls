using System.Text.Json;
using System.Text.Json.Serialization;
using SnappyCalls.Core;

namespace SnappyCalls;

// These are profile data, not guessed game constants. Empty arrays disable live solving.
// IDs in JSON are decimal; convert hex IDs from ACT before entering them.
internal sealed class EncounterIds
{
    /// <summary>Supported JSON profile schema, currently 1.</summary>
    public int Version { get; set; } = 1;
    /// <summary>TerritoryType row IDs in which live observation is allowed.</summary>
    public uint[] Territories { get; set; } = [];
    /// <summary>Exdeath actor BaseId values (formerly named DataId in Dalamud).</summary>
    public uint[] ExdeathDataIds { get; set; } = [];
    /// <summary>Chaos actor BaseId values, including any verified casting helpers.</summary>
    public uint[] ChaosDataIds { get; set; } = [];
    /// <summary>Kefka actor BaseId values, including any verified casting helpers.</summary>
    public uint[] KefkaDataIds { get; set; } = [];
    /// <summary>First-observed debuff durations below this value are short; unit: seconds.</summary>
    public float ShortLongThresholdSeconds { get; set; } = 18.0f;
    /// <summary>Maximum delay after estimated Exdeath cast completion to accept a new debuff; unit: seconds.</summary>
    public float DebuffCorrelationSeconds { get; set; } = 12.0f;
    /// <summary>Requires a new debuff's SourceId to equal the casting Exdeath's EntityId.</summary>
    public bool RequireMatchingStatusSource { get; set; }
    /// <summary>Verified local lightning status IDs.</summary>
    public uint[] LightningStatusIds { get; set; } = [];
    /// <summary>Verified local drop status IDs.</summary>
    public uint[] DropStatusIds { get; set; } = [];
    /// <summary>Verified local acceleration status IDs.</summary>
    public uint[] AccelerationStatusIds { get; set; } = [];
    /// <summary>Unique cast action IDs mapped to initial tells or final inversion cues.</summary>
    public Dictionary<Trigger, uint[]> Actions { get; set; } = CastTriggers.ToDictionary(t => t, _ => Array.Empty<uint>());

    internal static readonly Trigger[] CastTriggers = Enum.GetValues<Trigger>().Where(t => !Mechanics.IsDebuff(t)).ToArray();
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    internal uint[] Actors(BossKind boss) => boss switch
    {
        BossKind.Exdeath => ExdeathDataIds, BossKind.Chaos => ChaosDataIds, _ => KefkaDataIds,
    };

    internal IEnumerable<(DebuffKind Kind, uint Id)> StatusMappings()
    {
        foreach (var id in LightningStatusIds) yield return (DebuffKind.Lightning, id);
        foreach (var id in DropStatusIds) yield return (DebuffKind.Drop, id);
        foreach (var id in AccelerationStatusIds) yield return (DebuffKind.Acceleration, id);
    }

    internal List<string> Validate()
    {
        var errors = new List<string>();
        if (Version != 1) errors.Add("Unsupported encounter profile version.");
        if (!float.IsFinite(ShortLongThresholdSeconds) || ShortLongThresholdSeconds <= 0) errors.Add("Short/long threshold must be finite and positive.");
        if (!float.IsFinite(DebuffCorrelationSeconds) || DebuffCorrelationSeconds <= 0 || DebuffCorrelationSeconds > 60) errors.Add("Debuff correlation must be in (0, 60] seconds.");
        Check(Territories, nameof(Territories));
        Check(ExdeathDataIds, nameof(ExdeathDataIds));
        Check(ChaosDataIds, nameof(ChaosDataIds));
        Check(KefkaDataIds, nameof(KefkaDataIds));
        Check(LightningStatusIds, nameof(LightningStatusIds));
        Check(DropStatusIds, nameof(DropStatusIds));
        Check(AccelerationStatusIds, nameof(AccelerationStatusIds));
        if (Actions == null) errors.Add("Actions must be an object.");
        else
        {
            foreach (var trigger in CastTriggers)
                Check(Actions.GetValueOrDefault(trigger), "Actions." + trigger);
            if (Actions.Keys.Any(t => !CastTriggers.Contains(t))) errors.Add("Actions contains a status trigger or unknown trigger.");
            // A cast ID must have a single meaning. Initial and final cues need distinct IDs.
            var ids = Actions.Values.Where(a => a != null).SelectMany(a => a).ToArray();
            if (ids.Distinct().Count() != ids.Length) errors.Add("Duplicate action IDs are ambiguous.");
        }
        if (LightningStatusIds != null && DropStatusIds != null && AccelerationStatusIds != null)
        {
            var ids = StatusMappings().Select(s => s.Id).ToArray();
            if (ids.Distinct().Count() != ids.Length) errors.Add("Duplicate status IDs are ambiguous.");
        }
        return errors;

        void Check(uint[]? ids, string name)
        {
            if (ids == null || ids.Length == 0 || ids.Contains(0u)) errors.Add(name + ": enter verified nonzero IDs.");
        }
    }
}

// Shared P4 observation facts first transcribed from anomek/AnoMech at commit
// 75bbf5edf2ba6e57d27283f8f7d491df1c218e28 (0.5.3.0), UmadConstants and P4KefkaSays.
// These values are not silently installed into the user's regular encounter profile.
internal static class AnoMechP4Ids
{
    internal const uint Kefka = 18475, Chaos = 19507, Exdeath = 19510;
    internal const uint Opener = 0xC2DC, GrandCross = 0xBB14, Inferno = 0xBB1E, Tsunami = 0xBB1F;
    internal const uint ThunderCharge = 0xC5DE, BlizzardCharge = 0xBA95, ManaRelease = 0xBAA5;
    internal const uint TruthStatus = 0x808, Lightning = 0x15A8, Drop = 0x15A9, Acceleration = 0x15AA;
    internal const uint ThunderCharged = 0x5CD, BlizzardCharged = 0x5CC;
    internal const ushort ExdeathReal = 1122, ExdeathFake = 1121, ChaosReal = 1120, ChaosFake = 1119;
    internal const uint HeadmarkerCategory = 0x22;
    internal const uint BlizzardFake = 675, BlizzardReal = 676, ThunderFake = 677, ThunderReal = 678;
    internal const float FirstWaveShort = 51, FirstWaveLong = 76, SecondWaveShort = 36, SecondWaveLong = 61;
    internal const float DurationToleranceSeconds = 2;
    internal const string SourceCommit = "75bbf5edf2ba6e57d27283f8f7d491df1c218e28";

    internal static bool IsBoss(uint id) => id is Kefka or Chaos or Exdeath;
    internal static DebuffKind? Debuff(uint id) => id switch
    {
        Lightning => DebuffKind.Lightning, Drop => DebuffKind.Drop, Acceleration => DebuffKind.Acceleration, _ => null,
    };
}

// Independently cross-checked against Lemegeton UltDancingMad.cs at
// f20fb7fb6905b0c9a5a8ae03ec4a02b4f661a053 and dmu-p4-debuff-helper Plugin.cs at
// 467929ed9d71d19e76ed488787de4ee3a759a091. Server-duty execution remains unverified.
internal static class UmadDutyIds
{
    internal const uint Territory = 1363;
    // Current cactbot dancing_mad.ts and BossMod UMADEnums: P1 tankbuster = 0x00DA.
    // Actual ACT captures corroborate 218; the earlier Lemegeton-derived 237 was stale.
    internal const uint FirstPullHeadmarker = 218;
}

// AnoMech UMAD LC constants cross-checked at d3a0bdf68f92c47ea03a8d2e4aebaefb7790e6d5.
// This explicit test reads position placements, not cast/action-effect packets.
internal static class UmadLimitCutIds
{
    // Recorded server P3 entry cast: three numeric CST+ observations, boss BaseId 19504, 2.7s cast.
    internal const uint PhaseStart = 0xC3F7;
    internal const uint Boss = 19504, Clone = 19451, ContextStatus = 0x8E1;
    internal const ushort ContextParam = 0x22B;
    internal const float CenterX = 100, CenterZ = 100;
    internal static int Number(uint marker) => marker switch
    {
        0x150 => 1, 0x151 => 2, 0x152 => 3, 0x153 => 4,
        0x1B5 => 5, 0x1B6 => 6, 0x1B7 => 7, 0x1B8 => 8, _ => 0,
    };
}
