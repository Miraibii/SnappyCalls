namespace SnappyCalls.Core;

// Value-only observations; no names, chat contents, game wrappers or pointers are recorded.
internal sealed record ActorSnapshot(uint EntityId, uint BaseId, uint ActionId, float ElapsedSeconds, float TotalSeconds, StatusObservation[] Statuses);
internal readonly record struct LockonObservation(double TimeSeconds, uint EntityId, uint MarkerId);
internal sealed record CombatSnapshot(double TimeSeconds, uint Territory, bool InCombat, uint LocalPlayerId,
    ActorSnapshot[] Actors, StatusObservation[] LocalStatuses, LockonObservation[] Lockons)
{
    /// <summary>Original server marker IDs for audit; the solver consumes only normalized Lockons.</summary>
    public LockonObservation[] RawLockons { get; init; } = [];
}
internal sealed record RecordedCallout(double ObservedAtSeconds, double EchoRequestedAtSeconds, string Text, string Destination = "Echo");

internal sealed class CombatRecording
{
    /// <summary>Recording schema version.</summary>
    public int Version { get; set; } = 1;
    /// <summary>Plugin version that captured the snapshots.</summary>
    public string PluginVersion { get; set; } = "0.6.0.0";
    /// <summary>Source revision used to interpret the AnoMech exercise.</summary>
    public string AnoMechSourceCommit { get; set; } = AnoMechP4Ids.SourceCommit;
    /// <summary>Capture start time in UTC.</summary>
    public DateTimeOffset StartedUtc { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>True when the frame limit was reached while live echoes continued.</summary>
    public bool Truncated { get; set; }
    /// <summary>Role selection used for the captured personal callouts.</summary>
    public bool IsSupport { get; set; }
    /// <summary>Whether raw diagnostics were selected for Echo output.</summary>
    public bool DetailedEcho { get; set; }
    /// <summary>Generated plugin messages and the times at which Echo output was requested. Does not contain other chat.</summary>
    public RecordedCallout[] Callouts { get; set; } = [];
    /// <summary>Capture context: AnoMech or UMAD.</summary>
    public string CaptureMode { get; set; } = "AnoMech";
    /// <summary>Selected profile identity when this capture was saved. Empty for older files.</summary>
    public string PresetId { get; set; } = "";
    /// <summary>Validated data-only profile snapshot for later diagnosis, not executable configuration.</summary>
    public string PresetSnapshotJson { get; set; } = "";
    /// <summary>Offset subtracted from raw server headmarker IDs, when calibrated.</summary>
    public long? HeadmarkerOffset { get; set; }
    /// <summary>Snapshots in increasing relative-time order.</summary>
    public CombatSnapshot[] Frames { get; set; } = [];

    internal void Validate()
    {
        if (PresetId == null || PresetId.Length > 128 || PresetSnapshotJson == null ||
            System.Text.Encoding.UTF8.GetByteCount(PresetSnapshotJson) > 1024 * 1024)
            throw new InvalidDataException("Invalid recorded preset metadata.");
        if (Version != 1 || Frames == null || Frames.Length is 0 or > 12000) throw new InvalidDataException("Invalid recording version or frame count.");
        if (Callouts == null || Callouts.Length > 4096 || Callouts.Any(c => c == null || !double.IsFinite(c.ObservedAtSeconds) ||
                !double.IsFinite(c.EchoRequestedAtSeconds) || c.ObservedAtSeconds > c.EchoRequestedAtSeconds + .001 || c.Text == null || c.Text.Length > 2000))
            throw new InvalidDataException("Invalid recorded callout.");
        double previous = -1;
        foreach (var frame in Frames)
        {
            if (frame == null || !double.IsFinite(frame.TimeSeconds) || frame.TimeSeconds < 0 || frame.TimeSeconds < previous || frame.Actors == null || frame.Actors.Length > 64 ||
                frame.LocalStatuses == null || frame.LocalStatuses.Length > 60 || frame.Lockons == null || frame.Lockons.Length > 4096)
                throw new InvalidDataException("Invalid recording frame.");
            if (frame.RawLockons == null || frame.RawLockons.Length > 4096 || frame.RawLockons.Any(m => !double.IsFinite(m.TimeSeconds)))
                throw new InvalidDataException("Invalid original marker observations.");
            foreach (var actor in frame.Actors)
                if (actor == null || actor.Statuses == null || actor.Statuses.Length > 60 || !float.IsFinite(actor.ElapsedSeconds) || !float.IsFinite(actor.TotalSeconds))
                    throw new InvalidDataException("Invalid actor snapshot.");
            if (frame.Lockons.Any(m => !double.IsFinite(m.TimeSeconds)) || frame.LocalStatuses.Any(s => !float.IsFinite(s.RemainingSeconds)))
                throw new InvalidDataException("Invalid observation time.");
            previous = frame.TimeSeconds;
        }
    }
}
