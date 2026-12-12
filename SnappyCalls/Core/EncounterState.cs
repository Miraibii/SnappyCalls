namespace SnappyCalls.Core;

// Framework-thread confined. This class knows nothing about Dalamud, chat or the simulator.
internal sealed class EncounterState
{
    private readonly List<bool> exdeath = [];
    private readonly List<Selection> selections = [];
    private bool? inferno;
    private bool? tsunami;
    private bool? thunder;
    private bool? blizzard;
    private bool? lastThunderFake;
    private bool? lastBlizzardFake;

    internal string? Fault { get; private set; }
    internal int ExdeathCount => exdeath.Count;
    internal int SelectionCount => selections.Count;
    internal bool AwaitingDebuff => exdeath.Count > selections.Count;
    internal bool Complete => selections.Count == 2;
    internal bool Started => exdeath.Count > 0;
    internal int Revision { get; private set; }
    internal bool? UniformBombReal => exdeath.Count == 2 && exdeath[0] == exdeath[1] ? exdeath[0] : null;

    internal void Reset()
    {
        exdeath.Clear();
        selections.Clear();
        inferno = tsunami = thunder = blizzard = lastThunderFake = lastBlizzardFake = null;
        Fault = null;
        Revision++;
    }

    internal void Fail(string reason)
    {
        if (Fault != null) return;
        Fault = reason;
        Revision++;
    }

    internal bool Apply(Trigger trigger)
    {
        if (Fault != null) return false;
        if (trigger is Trigger.ExDeathReal or Trigger.ExDeathFake)
        {
            if (exdeath.Count >= 2) return false;
            if (AwaitingDebuff)
            {
                Fail("Second Exdeath arrived before the first debuff. Wait for the next pull.");
                return false;
            }
            exdeath.Add(trigger == Trigger.ExDeathReal);
        }
        else if (Mechanics.IsDebuff(trigger))
        {
            if (!AwaitingDebuff) return false;
            var ordinal = (int)trigger - (int)Trigger.LightningShort;
            var selection = new Selection((DebuffKind)(ordinal / 2), ordinal % 2 == 0, exdeath[^1]);
            if (selections.Any(s => s.Kind == selection.Kind || (s.Kind != DebuffKind.Acceleration && selection.Kind != DebuffKind.Acceleration)))
            {
                Fail("Conflicting debuffs: expected one body debuff and one acceleration per pull.");
                return false;
            }
            selections.Add(selection);
        }
        else
        {
            if (!Started) return false;
            switch (trigger)
            {
                case Trigger.InfernoReal: if (!SetOnce(ref inferno, true)) return false; break;
                case Trigger.InfernoFake: if (!SetOnce(ref inferno, false)) return false; break;
                case Trigger.TsunamiReal: if (!SetOnce(ref tsunami, true)) return false; break;
                case Trigger.TsunamiFake: if (!SetOnce(ref tsunami, false)) return false; break;
                case Trigger.ThunderReal: if (!SetOnce(ref thunder, true)) return false; break;
                case Trigger.ThunderFake: if (!SetOnce(ref thunder, false)) return false; break;
                case Trigger.BlizzardReal: if (!SetOnce(ref blizzard, true)) return false; break;
                case Trigger.BlizzardFake: if (!SetOnce(ref blizzard, false)) return false; break;
                case Trigger.LastThunderReal: if (!SetOnce(ref lastThunderFake, false)) return false; break;
                case Trigger.LastThunderFake: if (!SetOnce(ref lastThunderFake, true)) return false; break;
                case Trigger.LastBlizzardReal: if (!SetOnce(ref lastBlizzardFake, false)) return false; break;
                case Trigger.LastBlizzardFake: if (!SetOnce(ref lastBlizzardFake, true)) return false; break;
                default: return false;
            }
        }
        Revision++;
        return true;
    }

    private bool SetOnce(ref bool? slot, bool value)
    {
        if (slot.HasValue)
        {
            if (slot != value) Fail("Contradictory real/fake observations. Check the ID profile.");
            return false;
        }
        slot = value;
        return true;
    }

    internal List<Resolution> SetLines(int set, PlayerRole role)
    {
        if (Fault != null) return [new("fault", "UNRESOLVED: " + Fault)];
        var shortSet = set == 0;
        var lines = new List<Resolution>();
        var body = selections.FirstOrDefault(s => s.Short == shortSet && s.Kind != DebuffKind.Acceleration);
        // The reference defaults the other set to stack only after both personal selections are known.
        if (body != null || Complete)
        {
            var spread = body != null && (body.Kind == DebuffKind.Lightning ? body.Real : !body.Real);
            var letter = (role, spread) switch
            {
                (PlayerRole.Support, true) => "D", (PlayerRole.Support, false) => "A",
                (PlayerRole.Dps, true) => "B", _ => "C",
            };
            lines.Add(new($"{set}:body", $"{(spread ? "Spread" : "Stack")} on {letter}", spread, set, body?.Kind));
        }
        var acceleration = selections.FirstOrDefault(s => s.Short == shortSet && s.Kind == DebuffKind.Acceleration);
        if (acceleration != null)
            lines.Add(new($"{set}:move", acceleration.Real ? "STAND STILL" : "MOVE", Set: set, Debuff: DebuffKind.Acceleration));
        if (exdeath.Count > set)
            lines.Add(new($"{set}:gaze", exdeath[set] ? "Gaze REAL / LOOK AWAY" : "Gaze FAKE / LOOK", Set: set));
        var chaos = set == 0 ? inferno : tsunami;
        if (chaos.HasValue)
            lines.Add(new($"{set}:chaos", set == 0
                ? (chaos.Value ? "INFERNO TWISTER" : "INFERNO DONUT")
                : (chaos.Value ? "TSUNAMI DONUT" : "TSUNAMI TWISTER"), Set: set));
        return lines;
    }

    internal List<Resolution> KefkaLines(bool includePending = true)
    {
        if (Fault != null) return [new("fault", "UNRESOLVED: " + Fault)];
        var lines = new List<Resolution>();
        Add("Thunder", thunder, lastThunderFake);
        Add("Blizzard", blizzard, lastBlizzardFake);
        return lines;

        void Add(string name, bool? basis, bool? lastFake)
        {
            if (basis.HasValue && lastFake.HasValue)
                lines.Add(new(name, $"{name.ToUpperInvariant()} {((basis.Value ^ lastFake.Value) ? "REAL" : "FAKE")}"));
            else if (includePending)
                lines.Add(new(name + ":pending", $"{name.ToUpperInvariant()}: waiting for {(basis.HasValue ? "final cue" : "initial cast")}"));
        }
    }
}
