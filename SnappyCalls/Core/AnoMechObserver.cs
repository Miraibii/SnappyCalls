using System.Globalization;

namespace SnappyCalls.Core;

// Interprets observed client data only. It never reads AnoMech's private state or chooses its RNG.
internal sealed class AnoMechObserver(PlayerRole role)
{
    private readonly Dictionary<uint, ActorSnapshot> previousActors = [];
    private readonly Dictionary<(uint Actor, uint Status), ushort> bossStatuses = [];
    private readonly Dictionary<(uint Id, uint Source), float> localStatuses = [];
    private readonly Dictionary<(uint Actor, bool Thunder), LockonObservation> latestMarkers = [];
    private readonly Dictionary<(uint Actor, uint Marker), double> markerTimes = [];
    private readonly HashSet<string> announcedRows = [];
    private readonly List<PendingTell> pending = [];
    private int exdeathWave;
    private double lastFrame;
    private bool initialized;
    private bool synchronized;
    private bool missingHookReported;
    private readonly HashSet<string> finalAnnounced = [];
    private readonly Dictionary<(uint Actor, bool Thunder), double> chargeStartedAt = [];
    internal List<CalloutEvent> Events { get; } = [];

    private sealed record PendingTell(uint Actor, uint Action, double StartedAt);
    internal EncounterState State { get; } = new();
    internal string Status => !synchronized ? "LIVE TEST: waiting for a fresh Kefka Says opener; raw observations remain in the trace"
        : State.Fault != null ? "LIVE TEST: " + State.Fault : $"LIVE TEST: Exdeath {State.ExdeathCount}/2, debuffs {State.SelectionCount}/2";

    internal List<string> Observe(CombatSnapshot frame)
    {
        var messages = new List<string>();
        Events.Clear();
        void Emit(CalloutKind kind, string text, int set = -1, bool? real = null, string? element = null,
            KefkaHintPhase phase = KefkaHintPhase.Mystery, double? sourceTime = null)
        {
            messages.Add(text);
            Events.Add(new(kind, text, set, real, element, phase, sourceTime ?? frame.TimeSeconds));
        }
        void Final()
        {
            if (!synchronized || State.Fault != null) return;
            var lines = State.KefkaLines(false);
            foreach (var line in lines)
                if (line.Key != "fault" && finalAnnounced.Add(line.Key))
                    Emit(CalloutKind.FinalResolution, "Final resolution: " + line.Text,
                        real: line.Text.EndsWith(" REAL", StringComparison.Ordinal), element: line.Key);
        }
        if (initialized && synchronized && frame.TimeSeconds - lastFrame > 1)
        { State.Fail("Observation gap; resolutions paused until the next exercise."); synchronized = false; }
        lastFrame = frame.TimeSeconds;
        initialized = true;

        var bosses = frame.Actors.Where(a => AnoMechP4Ids.IsBoss(a.BaseId)).ToArray();
        // The opener synchronizes the wave count. Starting capture mid-exercise must not guess wave 1.
        var opener = bosses.FirstOrDefault(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener && NewCast(a));
        if (opener != null)
        {
            State.Reset(); exdeathWave = 0; bossStatuses.Clear(); localStatuses.Clear();
            latestMarkers.Clear(); markerTimes.Clear(); pending.Clear(); announcedRows.Clear();
            chargeStartedAt.Clear(); finalAnnounced.Clear();
            synchronized = opener.ElapsedSeconds <= 0.75f;
            Emit(CalloutKind.Opener, synchronized ? "Kefka Says: new exercise detected" : "Kefka Says observed late: hints only; restart the exercise for set assignments");
        }

        foreach (var actor in bosses)
        {
            foreach (var status in actor.Statuses.Where(s => s.StatusId == AnoMechP4Ids.TruthStatus))
            {
                var key = (actor.EntityId, status.StatusId);
                var fresh = !bossStatuses.TryGetValue(key, out var param) || param != status.Param;
                bossStatuses[key] = status.Param;
                if (!fresh) continue;
                if (actor.BaseId == AnoMechP4Ids.Exdeath)
                {
                    var real = status.Param == AnoMechP4Ids.ExdeathReal;
                    if (!real && status.Param != AnoMechP4Ids.ExdeathFake)
                    { Emit(CalloutKind.Warning, $"Exdeath: unknown truth parameter {status.Param}"); State.Fail("Unknown Exdeath truth parameter."); continue; }
                    exdeathWave++;
                    Emit(CalloutKind.Exdeath, $"Exdeath hint {(synchronized ? exdeathWave.ToString() : "(unsynchronized)")}: {(real ? "REAL" : "FAKE")}" +
                        (synchronized && exdeathWave <= 2 ? (real ? " / LOOK AWAY" : " / LOOK") : ""),
                        synchronized && exdeathWave <= 2 ? exdeathWave - 1 : -1, real);
                    if (synchronized && exdeathWave <= 2) State.Apply(real ? Trigger.ExDeathReal : Trigger.ExDeathFake);
                    if (synchronized && exdeathWave == 2 && State.Fault == null && State.UniformBombReal is { } bombs)
                        Emit(CalloutKind.UniformBombs, bombs ? "ALL BOMBS ARE STILLNESS" : "ALL BOMBS ARE MOTION");
                }
                else if (actor.BaseId == AnoMechP4Ids.Chaos)
                    Emit(CalloutKind.ChaosTruth, status.Param switch
                    {
                        AnoMechP4Ids.ChaosReal => "Chaos hint: REAL", AnoMechP4Ids.ChaosFake => "Chaos hint: FAKE",
                        _ => $"Chaos: unknown truth parameter {status.Param}",
                    });
            }
        }
        foreach (var key in bossStatuses.Keys.Where(k => !bosses.Any(a => a.EntityId == k.Actor && a.Statuses.Any(s => s.StatusId == k.Status))).ToArray()) bossStatuses.Remove(key);

        foreach (var owner in bosses.Where(a => a.BaseId == AnoMechP4Ids.Kefka))
            foreach (var thunder in new[] { true, false })
            {
                var id = thunder ? AnoMechP4Ids.ThunderCharged : AnoMechP4Ids.BlizzardCharged;
                if (owner.Statuses.Any(s => s.StatusId == id) &&
                    (!previousActors.TryGetValue(owner.EntityId, out var previousOwner) || !previousOwner.Statuses.Any(s => s.StatusId == id)))
                    chargeStartedAt[(owner.EntityId, thunder)] = frame.TimeSeconds;
            }
        foreach (var marker in frame.Lockons)
        {
            if (!bosses.Any(a => a.EntityId == marker.EntityId && a.BaseId == AnoMechP4Ids.Kefka)) continue;
            if (marker.MarkerId is not (AnoMechP4Ids.ThunderReal or AnoMechP4Ids.ThunderFake or AnoMechP4Ids.BlizzardReal or AnoMechP4Ids.BlizzardFake)) continue;
            var key = (marker.EntityId, marker.MarkerId);
            if (markerTimes.TryGetValue(key, out var time) && Math.Abs(marker.TimeSeconds - time) < 0.25) continue;
            markerTimes[key] = marker.TimeSeconds;
            var thunder = marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.ThunderFake;
            latestMarkers[(marker.EntityId, thunder)] = marker;
            var real = marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.BlizzardReal;
            var owner = bosses.First(a => a.EntityId == marker.EntityId && a.BaseId == AnoMechP4Ids.Kefka);
            var chargedId = thunder ? AnoMechP4Ids.ThunderCharged : AnoMechP4Ids.BlizzardCharged;
            var charged = owner.Statuses.Any(s => s.StatusId == chargedId);
            var chargeCast = thunder ? AnoMechP4Ids.ThunderCharge : AnoMechP4Ids.BlizzardCharge;
            var newlyCharged = charged && (owner.ActionId == chargeCast ||
                chargeStartedAt.TryGetValue((owner.EntityId, thunder), out var at) && frame.TimeSeconds - at <= 1);
            var bothCharged = owner.Statuses.Any(s => s.StatusId == AnoMechP4Ids.ThunderCharged) && owner.Statuses.Any(s => s.StatusId == AnoMechP4Ids.BlizzardCharged);
            var phase = newlyCharged ? KefkaHintPhase.Charge : bothCharged ? KefkaHintPhase.Release : charged ? KefkaHintPhase.Charge : KefkaHintPhase.Mystery;
            Emit(CalloutKind.KefkaHint, $"Kefka {(thunder ? "THUNDER" : "BLIZZARD")} visible hint: {(real ? "REAL" : "FAKE")}",
                real: real, element: thunder ? "Thunder" : "Blizzard", phase: phase, sourceTime: marker.TimeSeconds);
            if (synchronized && phase == KefkaHintPhase.Charge)
                State.Apply(thunder ? (real ? Trigger.ThunderReal : Trigger.ThunderFake) : (real ? Trigger.BlizzardReal : Trigger.BlizzardFake));
            if (synchronized && phase == KefkaHintPhase.Release)
            {
                State.Apply(thunder ? (real ? Trigger.LastThunderReal : Trigger.LastThunderFake) :
                    (real ? Trigger.LastBlizzardReal : Trigger.LastBlizzardFake));
                Final();
            }
        }

        foreach (var actor in bosses.Where(a => a.ActionId != 0 && NewCast(a)))
        {
            if (actor.BaseId == AnoMechP4Ids.Chaos && actor.ActionId is AnoMechP4Ids.Inferno or AnoMechP4Ids.Tsunami ||
                actor.BaseId == AnoMechP4Ids.Kefka && actor.ActionId is AnoMechP4Ids.ThunderCharge or AnoMechP4Ids.BlizzardCharge or AnoMechP4Ids.ManaRelease)
                pending.Add(new(actor.EntityId, actor.ActionId, frame.TimeSeconds));
        }
        foreach (var tell in pending.ToArray())
        {
            var actor = bosses.FirstOrDefault(a => a.EntityId == tell.Actor);
            var resolved = false;
            if (tell.Action is AnoMechP4Ids.Inferno or AnoMechP4Ids.Tsunami)
            {
                var status = actor?.Statuses.FirstOrDefault(s => s.StatusId == AnoMechP4Ids.TruthStatus);
                if (status is { Param: AnoMechP4Ids.ChaosReal or AnoMechP4Ids.ChaosFake })
                {
                    var real = status.Value.Param == AnoMechP4Ids.ChaosReal;
                    var inferno = tell.Action == AnoMechP4Ids.Inferno;
                    Emit(CalloutKind.ChaosResolution, inferno ? (real ? "INFERNO TWISTER" : "INFERNO DONUT") : (real ? "TSUNAMI DONUT" : "TSUNAMI TWISTER"),
                        real: real, element: inferno ? "Inferno" : "Tsunami");
                    if (synchronized) State.Apply(inferno ? (real ? Trigger.InfernoReal : Trigger.InfernoFake) : (real ? Trigger.TsunamiReal : Trigger.TsunamiFake));
                    resolved = true;
                }
            }
            else if (tell.Action == AnoMechP4Ids.ManaRelease)
            {
                var thunder = RecentMarker(tell, true); var blizzard = RecentMarker(tell, false);
                if (thunder.HasValue && blizzard.HasValue)
                {
                    if (synchronized)
                    {
                        State.Apply(thunder.Value ? Trigger.LastThunderReal : Trigger.LastThunderFake);
                        State.Apply(blizzard.Value ? Trigger.LastBlizzardReal : Trigger.LastBlizzardFake);
                        Final();
                    }
                    resolved = true;
                }
            }
            else
            {
                var thunder = tell.Action == AnoMechP4Ids.ThunderCharge;
                var real = RecentMarker(tell, thunder);
                if (real.HasValue)
                {
                    if (synchronized) State.Apply(thunder ? (real.Value ? Trigger.ThunderReal : Trigger.ThunderFake) : (real.Value ? Trigger.BlizzardReal : Trigger.BlizzardFake));
                    resolved = true;
                }
            }
            if (resolved) pending.Remove(tell);
            else if (frame.TimeSeconds - tell.StartedAt > 1)
            {
                Emit(CalloutKind.Warning, $"Missing truth/visual hint for cast {tell.Action}; no resolution guessed");
                pending.Remove(tell);
            }
        }

        var newDebuffs = new List<StatusObservation>();
        foreach (var status in frame.LocalStatuses)
        {
            var kind = AnoMechP4Ids.Debuff(status.StatusId);
            if (!kind.HasValue || !float.IsFinite(status.RemainingSeconds) || status.RemainingSeconds <= 0) continue;
            var key = (status.StatusId, status.SourceId);
            var fresh = !localStatuses.TryGetValue(key, out var previous) || status.RemainingSeconds > previous + 1;
            localStatuses[key] = status.RemainingSeconds;
            if (!fresh) continue;
            Emit(CalloutKind.Debuff, $"Debuff {kind}: {status.RemainingSeconds.ToString("F1", CultureInfo.InvariantCulture)}s");
            newDebuffs.Add(status);
        }
        if (synchronized && State.AwaitingDebuff && newDebuffs.Count > 1)
            State.Fail("Multiple new mechanic debuffs in one observation; set assignment is ambiguous.");
        foreach (var status in newDebuffs)
        {
            var kind = AnoMechP4Ids.Debuff(status.StatusId)!.Value;
            if (!synchronized || !State.AwaitingDebuff || exdeathWave is < 1 or > 2) continue;
            var expectedShort = exdeathWave == 1 ? AnoMechP4Ids.FirstWaveShort : AnoMechP4Ids.SecondWaveShort;
            var expectedLong = exdeathWave == 1 ? AnoMechP4Ids.FirstWaveLong : AnoMechP4Ids.SecondWaveLong;
            var isShort = Math.Abs(status.RemainingSeconds - expectedShort) <= AnoMechP4Ids.DurationToleranceSeconds;
            var isLong = Math.Abs(status.RemainingSeconds - expectedLong) <= AnoMechP4Ids.DurationToleranceSeconds;
            if (isShort == isLong)
            { State.Fail($"Unexpected wave {exdeathWave} debuff duration {status.RemainingSeconds.ToString("F1", CultureInfo.InvariantCulture)}s."); continue; }
            State.Apply(Mechanics.DebuffTrigger(kind, isShort));
        }
        foreach (var key in localStatuses.Keys.Where(k => !frame.LocalStatuses.Any(s => s.StatusId == k.Id && s.SourceId == k.Source)).ToArray()) localStatuses.Remove(key);
        if (synchronized && State.Fault == null)
        {
            foreach (var line in State.SetLines(0, role).Concat(State.SetLines(1, role)))
                if ((line.Key.EndsWith(":body") || line.Key.EndsWith(":move")) && announcedRows.Add(line.Key))
                    Emit(CalloutKind.SetInstruction, $"[{(line.Set == 0 ? "1st" : "2nd")}] {line.Text}", line.Set);
        }
        if (State.Fault != null && announcedRows.Add("fault")) Emit(CalloutKind.Warning, "Set resolutions paused: " + State.Fault);
        previousActors.Clear();
        foreach (var actor in bosses) previousActors[actor.EntityId] = actor;
        return messages;
    }

    internal string? ReportMissingHeadmarkers()
    {
        if (missingHookReported) return null;
        missingHookReported = true;
        return "Headmarker observation unavailable: Kefka hints cannot be read. Boss statuses and debuffs are still observed.";
    }

    private bool NewCast(ActorSnapshot actor) => actor.ActionId != 0 && (!previousActors.TryGetValue(actor.EntityId, out var last) || last.ActionId != actor.ActionId || actor.ElapsedSeconds + 0.1f < last.ElapsedSeconds);

    private bool? RecentMarker(PendingTell tell, bool thunder)
    {
        if (!latestMarkers.TryGetValue((tell.Actor, thunder), out var marker) || marker.TimeSeconds < tell.StartedAt - 0.75 || marker.TimeSeconds > tell.StartedAt + 1) return null;
        return marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.BlizzardReal;
    }
}
