using SnappyCalls.Core.Presets;

namespace SnappyCalls.Core;

internal sealed record RaidCallout(string Key, string Text, double ObservedAtSeconds,
    PresetOutput Output = PresetOutput.Inherit, string OriginalText = "", int SetNumber = 0);

// Only six group instructions. Personal debuff parsing cannot invalidate or change group truth.
// Boss truth + cast context and charge/release visual observations are required; unknown never means real.
internal sealed class RaidCalloutSolver
{
    private readonly Dictionary<uint, ActorSnapshot> previous = [];
    private readonly Dictionary<(uint Actor, uint Status), (ushort Param, double At)> truths = [];
    private readonly List<(uint Actor, uint Action, int Gaze, double At, int SetNumber)> pending = [];
    private readonly Dictionary<(uint Actor, bool Thunder), double> chargeOnsets = [];
    private readonly Dictionary<(uint Actor, bool Thunder), double> chargeEnds = [];
    private readonly Dictionary<(uint Actor, bool Thunder), LockonObservation> latestMarkers = [];
    private readonly Dictionary<bool, bool> chargeReal = [];
    private readonly HashSet<bool> unreliableElements = [];
    private readonly HashSet<string> sent = [];
    private int grandCross;
    private double lastFrame;
    private bool initialized;

    internal bool Synchronized { get; private set; }
    internal string? Fault { get; private set; }
    internal string? Issue { get; private set; }
    internal int CalloutCount => sent.Count;
    internal void Invalidate(string reason) => Fault ??= reason;

    internal void Reset()
    {
        previous.Clear(); truths.Clear(); pending.Clear(); chargeOnsets.Clear(); chargeEnds.Clear(); latestMarkers.Clear();
        chargeReal.Clear(); unreliableElements.Clear(); sent.Clear(); grandCross = 0;
        initialized = false; Synchronized = false; Fault = Issue = null;
    }

    internal List<RaidCallout> Observe(CombatSnapshot frame)
    {
        var result = new List<RaidCallout>();
        var bosses = frame.Actors.Where(a => AnoMechP4Ids.IsBoss(a.BaseId)).ToArray();
        var opener = bosses.FirstOrDefault(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener && NewCast(a));
        if (opener != null)
        {
            Reset();
            Synchronized = opener.ElapsedSeconds <= .75f;
            if (!Synchronized) Fault = "P4 opener observed late; group calls are suppressed until a fresh opener.";
        }
        if (initialized && Synchronized && frame.TimeSeconds - lastFrame > 1)
            Fault ??= "Observation gap; group calls suppressed until a fresh opener.";
        initialized = true; lastFrame = frame.TimeSeconds;
        if (Synchronized && bosses.GroupBy(a => a.BaseId).Any(g => g.Count() > 1))
            Fault ??= "Multiple matching boss actors; group truth is ambiguous.";

        foreach (var actor in bosses)
        {
            var status = actor.Statuses.FirstOrDefault(s => s.StatusId == AnoMechP4Ids.TruthStatus);
            var key = (actor.EntityId, AnoMechP4Ids.TruthStatus);
            if (status.StatusId == 0) truths.Remove(key);
            else if (!truths.TryGetValue(key, out var old) || old.Param != status.Param)
                truths[key] = (status.Param, frame.TimeSeconds);
            foreach (var thunder in new[] { true, false })
            {
                var id = thunder ? AnoMechP4Ids.ThunderCharged : AnoMechP4Ids.BlizzardCharged;
                if (actor.BaseId == AnoMechP4Ids.Kefka && actor.Statuses.Any(s => s.StatusId == id) &&
                    (!previous.TryGetValue(actor.EntityId, out var last) || !last.Statuses.Any(s => s.StatusId == id)))
                    chargeOnsets[(actor.EntityId, thunder)] = frame.TimeSeconds;
            }
        }
        if (Synchronized && Fault == null)
        {
            foreach (var actor in bosses.Where(a => NewCast(a)))
            {
                if (!float.IsFinite(actor.ElapsedSeconds) || !float.IsFinite(actor.TotalSeconds) || actor.ElapsedSeconds > .75f)
                {
                    if (actor.BaseId == AnoMechP4Ids.Exdeath && actor.ActionId == AnoMechP4Ids.GrandCross && grandCross < 2)
                        Fault = "Grand Cross observed late; its set index cannot be trusted. Group calls suppressed.";
                    else Issue = "A tell cast was first observed late; its callout is suppressed.";
                    continue;
                }
                if (actor.BaseId == AnoMechP4Ids.Exdeath && actor.ActionId == AnoMechP4Ids.GrandCross)
                {
                    var index = grandCross++;
                    if (index < 2) pending.Add((actor.EntityId, actor.ActionId, index, frame.TimeSeconds, index + 1));
                }
                if (actor.BaseId == AnoMechP4Ids.Chaos && actor.ActionId is AnoMechP4Ids.Inferno or AnoMechP4Ids.Tsunami)
                    pending.Add((actor.EntityId, actor.ActionId, -1, frame.TimeSeconds, grandCross is 1 or 2 ? grandCross : 0));
                if (actor.BaseId == AnoMechP4Ids.Kefka && actor.ActionId is AnoMechP4Ids.ThunderCharge or AnoMechP4Ids.BlizzardCharge)
                    chargeEnds[(actor.EntityId, actor.ActionId == AnoMechP4Ids.ThunderCharge)] = frame.TimeSeconds + actor.TotalSeconds - actor.ElapsedSeconds;
            }
            foreach (var tell in pending.ToArray())
            {
                if (truths.TryGetValue((tell.Actor, AnoMechP4Ids.TruthStatus), out var truth) && truth.At >= tell.At - 1)
                {
                    if (tell.Gaze >= 0)
                    {
                        if (truth.Param is AnoMechP4Ids.ExdeathReal or AnoMechP4Ids.ExdeathFake)
                            Emit($"gaze:{tell.Gaze}", $"[{(tell.Gaze == 0 ? "1st" : "2nd")}] Gaze - {(truth.Param == AnoMechP4Ids.ExdeathReal ? "Look Away" : "Look")}", tell.SetNumber);
                        else Issue = "Unknown Exdeath truth parameter; gaze callout omitted.";
                    }
                    else if (truth.Param is AnoMechP4Ids.ChaosReal or AnoMechP4Ids.ChaosFake)
                    {
                        var inferno = tell.Action == AnoMechP4Ids.Inferno;
                        var move = inferno == (truth.Param == AnoMechP4Ids.ChaosReal);
                        Emit(inferno ? "inferno" : "tsunami", $"{(inferno ? "Inferno" : "Tsunami")} - {(move ? "AOE (MOVE)" : "Donut (STAY)")}", tell.SetNumber);
                    }
                    else Issue = "Unknown Chaos truth parameter; Chaos callout omitted.";
                    pending.Remove(tell);
                }
                else if (frame.TimeSeconds - tell.At > 1)
                { Issue = "Missing fresh boss truth; callout omitted."; pending.Remove(tell); }
            }

            foreach (var marker in frame.Lockons)
                if (marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.ThunderFake or AnoMechP4Ids.BlizzardReal or AnoMechP4Ids.BlizzardFake &&
                    bosses.Any(a => a.EntityId == marker.EntityId && a.BaseId == AnoMechP4Ids.Kefka))
                    latestMarkers[(marker.EntityId, marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.ThunderFake)] = marker;

            foreach (var owner in bosses.Where(a => a.BaseId == AnoMechP4Ids.Kefka))
                foreach (var thunder in new[] { true, false })
                {
                    if (!latestMarkers.TryGetValue((owner.EntityId, thunder), out var marker) ||
                        frame.TimeSeconds - marker.TimeSeconds > .75 || marker.TimeSeconds > frame.TimeSeconds + .01) continue;
                    var charged = owner.Statuses.Any(s => s.StatusId == (thunder ? AnoMechP4Ids.ThunderCharged : AnoMechP4Ids.BlizzardCharged));
                    var real = marker.MarkerId is AnoMechP4Ids.ThunderReal or AnoMechP4Ids.BlizzardReal;
                    if (charged && chargeOnsets.TryGetValue((owner.EntityId, thunder), out var onset) &&
                        marker.TimeSeconds >= onset - .25 && frame.TimeSeconds - onset <= 1)
                    {
                        if (chargeReal.TryGetValue(thunder, out var stored) && stored != real)
                        { unreliableElements.Add(thunder); Issue = "Conflicting charge hints; affected final callout omitted."; }
                        else chargeReal[thunder] = real;
                        continue;
                    }
                    var bothCharged = owner.Statuses.Any(s => s.StatusId == AnoMechP4Ids.ThunderCharged) && owner.Statuses.Any(s => s.StatusId == AnoMechP4Ids.BlizzardCharged);
                    if (bothCharged && chargeEnds.TryGetValue((owner.EntityId, true), out var thunderEnd) &&
                        chargeEnds.TryGetValue((owner.EntityId, false), out var iceEnd) && marker.TimeSeconds > Math.Max(thunderEnd, iceEnd) + .5 &&
                        chargeReal.TryGetValue(thunder, out var basis) && !unreliableElements.Contains(thunder))
                        Emit(thunder ? "thunder" : "ice", $"{(thunder ? "Thunder" : "Ice")} - {((basis ^ !real) ? "REAL" : "FAKE")}");
                }
        }
        previous.Clear(); foreach (var actor in bosses) previous[actor.EntityId] = actor;
        return result;

        void Emit(string key, string text, int setNumber = 0)
        {
            if (Fault == null && sent.Count < 6 && sent.Add(key)) result.Add(new(key, text, frame.TimeSeconds, SetNumber: setNumber));
        }
    }

    private bool NewCast(ActorSnapshot actor) => actor.ActionId != 0 && (!previous.TryGetValue(actor.EntityId, out var old) ||
        old.ActionId != actor.ActionId || actor.ElapsedSeconds + .1f < old.ElapsedSeconds);
}
