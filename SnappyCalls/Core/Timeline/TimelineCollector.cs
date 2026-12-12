namespace SnappyCalls.Core.Timeline;

/// <summary>Bounded, value-only event inspector. It reports observation rather than claiming unseen encounter coverage.</summary>
internal sealed class TimelineCollector
{
    private const int MaximumHistory = 1000;
    private readonly List<TimelineEvent> history = [];
    private readonly Dictionary<uint, ActorSnapshot> previousActors = [];
    private readonly Dictionary<(uint Owner, uint Status, uint Source, ushort Param), float> previousStatuses = [];
    private readonly Dictionary<(uint Owner, uint Marker), double> markerTimes = [];
    private readonly Dictionary<(TimelineEventKind Kind, uint Id, uint Owner, string Call), int> occurrences = [];
    private readonly Dictionary<string, double> resolvedTimes = [];
    private bool sawIdle;
    private uint territory;
    private double lastFrame = -1;
    private long sequence;
    private string phaseId = "";
    private double phaseStartedAt;

    internal IReadOnlyList<TimelineEvent> History => history;
    internal bool Active { get; private set; }
    internal bool PullClockKnown { get; private set; }
    internal double OriginSeconds { get; private set; }
    internal string? Issue { get; private set; }

    /// <summary>Clears the pull and history. Observe an idle frame before combat to establish a reliable pull clock.</summary>
    internal void Reset()
    {
        history.Clear(); previousActors.Clear(); previousStatuses.Clear(); markerTimes.Clear(); occurrences.Clear(); resolvedTimes.Clear();
        Active = PullClockKnown = sawIdle = false; territory = 0; lastFrame = -1; sequence = 0;
        phaseId = ""; phaseStartedAt = 0; OriginSeconds = 0; Issue = null;
    }

    /// <summary>Updates the observed phase label. Existing rows since the new anchor are annotated consistently.</summary>
    internal void SetPhase(string id, double startedAt)
    {
        if (!double.IsFinite(startedAt) || startedAt < 0 || phaseId == id && Math.Abs(phaseStartedAt - startedAt) < .000001) return;
        phaseId = id; phaseStartedAt = startedAt;
        for (var i = 0; i < history.Count; i++)
            if (history[i].TimeSincePull >= startedAt)
                history[i] = history[i] with { PhaseId = id, TimeSincePhase = history[i].TimeSincePull - startedAt };
    }

    /// <summary>Consumes visible casts/statuses and supplied marker observations. Newly seen late casts remain inspectable but are flagged.</summary>
    internal List<TimelineEvent> Observe(CombatSnapshot frame, Func<TimelineEventKind, uint, string>? names = null)
    {
        var result = new List<TimelineEvent>();
        if (!double.IsFinite(frame.TimeSeconds) || frame.TimeSeconds < 0) { Issue = "Invalid inspector clock; frame omitted."; return result; }
        if (territory != 0 && territory != frame.Territory) Reset();
        territory = frame.Territory;
        if (!frame.InCombat)
        {
            Active = false; sawIdle = true; previousActors.Clear(); previousStatuses.Clear(); markerTimes.Clear(); resolvedTimes.Clear();
            lastFrame = frame.TimeSeconds; return result;
        }
        var initial = !Active;
        if (initial)
        {
            var reliable = sawIdle;
            history.Clear(); previousActors.Clear(); previousStatuses.Clear(); markerTimes.Clear(); occurrences.Clear(); resolvedTimes.Clear(); sequence = 0;
            OriginSeconds = frame.TimeSeconds; Active = true; PullClockKnown = reliable;
            phaseId = ""; phaseStartedAt = 0; Issue = reliable ? null : "Loaded during combat; times are since observation start, not a confirmed pull start.";
        }
        if (!initial && frame.TimeSeconds < lastFrame)
        {
            Issue = "Inspector clock moved backwards; waiting for a fresh pull.";
            Active = false; sawIdle = false; return result;
        }
        var gap = !initial && frame.TimeSeconds - lastFrame > 1;
        lastFrame = frame.TimeSeconds;
        if (gap) Issue = "Observation gap; unseen events cannot be reconstructed.";
        if (frame.Actors.Length > 256 || frame.Actors.Select(a => a.EntityId).Distinct().Count() != frame.Actors.Length)
        { Issue = "Ambiguous or oversized inspector snapshot; frame omitted."; return result; }
        var now = frame.TimeSeconds - OriginSeconds;
        foreach (var actor in frame.Actors)
        {
            if (actor.EntityId == 0) continue;
            if (actor.ActionId != 0 && float.IsFinite(actor.ElapsedSeconds) && float.IsFinite(actor.TotalSeconds) &&
                actor.ElapsedSeconds >= 0 && actor.TotalSeconds > 0 &&
                (!previousActors.TryGetValue(actor.EntityId, out var previous) || previous.BaseId != actor.BaseId ||
                 previous.ActionId != actor.ActionId || actor.ElapsedSeconds + .1f < previous.ElapsedSeconds))
                Add(TimelineEventKind.CastStart, actor.ActionId, actor.BaseId, actor.EntityId, null, actor.TotalSeconds,
                    now, actor.ElapsedSeconds > .75f || gap, "", null);
        }
        var currentStatuses = new Dictionary<(uint Owner, uint Status, uint Source, ushort Param), float>();
        foreach (var actor in frame.Actors)
            AddStatuses(actor.EntityId, actor.BaseId, actor.Statuses);
        if (frame.LocalPlayerId != 0 && !frame.Actors.Any(a => a.EntityId == frame.LocalPlayerId))
            AddStatuses(frame.LocalPlayerId, 0, frame.LocalStatuses);
        previousStatuses.Clear(); foreach (var status in currentStatuses) previousStatuses[status.Key] = status.Value;
        foreach (var marker in frame.Lockons)
        {
            if (!double.IsFinite(marker.TimeSeconds) || marker.EntityId == 0 || marker.MarkerId == 0) continue;
            var key = (marker.EntityId, marker.MarkerId);
            if (markerTimes.TryGetValue(key, out var last) && marker.TimeSeconds <= last + .001) continue;
            if (markerTimes.Count >= 4096) markerTimes.Clear();
            markerTimes[key] = marker.TimeSeconds;
            var actorBase = frame.Actors.FirstOrDefault(a => a.EntityId == marker.EntityId)?.BaseId ?? 0;
            var raw = frame.RawLockons.FirstOrDefault(m => m.EntityId == marker.EntityId && Math.Abs(m.TimeSeconds - marker.TimeSeconds) < .001);
            Add(TimelineEventKind.Marker, marker.MarkerId, actorBase, marker.EntityId, null, 0,
                Math.Max(0, marker.TimeSeconds - OriginSeconds), gap || frame.TimeSeconds - marker.TimeSeconds > .75,
                "", raw.MarkerId == 0 ? null : raw.MarkerId);
        }
        foreach (var raw in frame.RawLockons)
        {
            if (!double.IsFinite(raw.TimeSeconds) || raw.EntityId == 0 || raw.MarkerId == 0 ||
                frame.Lockons.Any(m => m.EntityId == raw.EntityId && Math.Abs(m.TimeSeconds - raw.TimeSeconds) < .001)) continue;
            var key = (raw.EntityId, raw.MarkerId);
            if (markerTimes.TryGetValue(key, out var last) && raw.TimeSeconds <= last + .001) continue;
            if (markerTimes.Count >= 4096) markerTimes.Clear();
            markerTimes[key] = raw.TimeSeconds;
            if (result.Count >= 512) { Issue = "Inspector event batch limit reached; some observations were omitted."; break; }
            var actorBase = frame.Actors.FirstOrDefault(a => a.EntityId == raw.EntityId)?.BaseId ?? 0;
            var item = Make(TimelineEventKind.Marker, raw.MarkerId, $"Raw marker 0x{raw.MarkerId:X}", actorBase,
                raw.EntityId, null, 0, Math.Max(0, raw.TimeSeconds - OriginSeconds),
                gap || frame.TimeSeconds - raw.TimeSeconds > .75, "", raw.MarkerId, true);
            result.Add(item);
        }
        previousActors.Clear(); foreach (var actor in frame.Actors) previousActors[actor.EntityId] = actor;
        return result;

        void AddStatuses(uint owner, uint actorBase, StatusObservation[] statuses)
        {
            foreach (var status in statuses.Take(60))
            {
                if (status.StatusId == 0 || !float.IsFinite(status.RemainingSeconds)) continue;
                var key = (owner, status.StatusId, status.SourceId, status.Param);
                currentStatuses[key] = status.RemainingSeconds;
                if (!previousStatuses.TryGetValue(key, out var remaining) || status.RemainingSeconds > remaining + 1)
                    Add(TimelineEventKind.StatusGain, status.StatusId, actorBase, owner, status.Param, 0, now, initial || gap, "", null);
            }
        }

        void Add(TimelineEventKind kind, uint id, uint actorBase, uint owner, ushort? param, float duration,
            double at, bool late, string callId, uint? raw)
        {
            if (result.Count >= 512) { Issue = "Inspector event batch limit reached; some observations were omitted."; return; }
            var name = names?.Invoke(kind, id);
            var item = Make(kind, id, string.IsNullOrWhiteSpace(name) ? $"{kind} 0x{id:X}" : name, actorBase, owner,
                param, duration, at, late, callId, raw);
            result.Add(item);
        }
    }

    /// <summary>Adds an existing solver's original answer for inspection, not another callout trigger.</summary>
    internal TimelineEvent? RecordResolved(string callId, string text, double timeSincePull, string? resolvedPhaseId = null, int setNumber = 0)
    {
        if (!Active || string.IsNullOrWhiteSpace(callId) || !double.IsFinite(timeSincePull) || timeSincePull < 0) return null;
        if (resolvedTimes.TryGetValue(callId, out var last) && timeSincePull <= last + .001) return null;
        if (resolvedTimes.Count >= 4096) resolvedTimes.Clear();
        resolvedTimes[callId] = timeSincePull;
        var item = Make(TimelineEventKind.ResolvedCall, 0, text, 0, 0, null, 0, timeSincePull, false, callId, null);
        item = item with { PhaseId = resolvedPhaseId ?? item.PhaseId, SetNumber = setNumber };
        history[^1] = item;
        return item;
    }

    private TimelineEvent Make(TimelineEventKind kind, uint id, string name, uint actorBase, uint owner, ushort? param,
        float duration, double at, bool late, string callId, uint? raw, bool rawOnly = false)
    {
        var key = (kind, id, owner, callId);
        if (occurrences.Count >= 4096 && !occurrences.ContainsKey(key)) occurrences.Clear();
        var count = occurrences.GetValueOrDefault(key) + 1; occurrences[key] = count;
        var item = new TimelineEvent(++sequence, at, Math.Max(0, at - phaseStartedAt), phaseId, kind, id,
            name, actorBase, owner, param, duration, count, late, callId, raw, rawOnly);
        history.Add(item); if (history.Count > MaximumHistory) history.RemoveAt(0);
        return item;
    }
}
