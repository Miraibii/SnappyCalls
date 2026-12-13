using System.Diagnostics;
using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

namespace SnappyCalls.Live;

// Optional observation-only integration. No reflection into AnoMech or control of its runs.
internal sealed class AutomaticAnoMechSession : IDisposable
{
    private readonly Configuration config;
    private readonly PresetWorkspace presets;
    private readonly TimelineSession timeline;
    private readonly AutomaticPracticeLifecycle lifecycle = new();
    private readonly RaidChatOutbox outbox = new();
    private HeadmarkerObserver? markers;
    private RaidCalloutSolver solver = new();
    private UltimateCastObserver? basic;
    private LimitCutObserver lc = new();
    private int generation = -1;
    private double nextRead;
    private uint territory;
    private bool previousParty;
    private bool blocked;
    private bool loaded;
    private double nextPluginCheck;
    private string? pendingAnnouncement;
    private (CombatSnapshot Frame, PracticeTarget Target)? prepared;

    internal bool Active => lifecycle.Target != null;
    internal bool IsLimitCut => lifecycle.Target?.LimitCut == true;
    internal bool IsAvailable => loaded;
    internal string? EncounterId => lifecycle.Target?.EncounterId;
    internal uint? EncounterTerritory => lifecycle.Target?.Territory;
    internal bool UnsupportedScenario => lifecycle.UnsupportedScenario;
    internal string Status { get; private set; } = "AnoMech: automatic detection ready";
    internal string OutputStatus { get; private set; } = "Private Echo";
    internal List<string> History { get; } = [];
    internal bool HasPendingOutput => outbox.Count > 0;
    internal string? HookIssue => markers?.Error;

    internal AutomaticAnoMechSession(Configuration config, PresetWorkspace presets, TimelineSession timeline)
    {
        this.config = config; this.presets = presets; this.timeline = timeline;
        Services.Chat.ChatMessageUnhandled += OnChat;
    }

    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    private bool Allowed => config.LiveEnabled && config.AutoAnoMech && loaded && Services.ClientState.IsLoggedIn &&
        !Services.Condition[ConditionFlag.BoundByDuty] && !blocked;

    private void OnChat(IChatMessage message)
    {
        if ((uint)message.LogKind != (uint)XivChatType.SystemMessage) return;
        var text = message.Message.TextValue;
        if (text.Length > 300 || !text.StartsWith("[AnoMech] Starting: ", StringComparison.Ordinal)) return;
        // The callback stores values only. All session/hook changes happen on Update.
        Interlocked.Exchange(ref pendingAnnouncement, text);
    }

    internal void Suspend()
    {
        lifecycle.Reset(); outbox.Clear(); markers?.Dispose(); markers = null;
        Interlocked.Exchange(ref pendingAnnouncement, null); generation = -1; prepared = null;
    }

    internal void OptionsChanged() => outbox.Clear();

    internal void Prepare(bool manualSession)
    {
        prepared = null;
        blocked = manualSession;
        var now = Now();
        if (now >= nextPluginCheck)
        {
            loaded = Services.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "AnoMech" && p.IsLoaded);
            nextPluginCheck = now + 1;
        }
        if (!Allowed)
        {
            if (Active || markers != null) Suspend();
            else Interlocked.Exchange(ref pendingAnnouncement, null);
            Status = !config.AutoAnoMech ? "AnoMech automatic detection off" : blocked ? "Manual recording / replay active"
                : !loaded ? "AnoMech not loaded" : "AnoMech: waiting outside a server duty";
            return;
        }
        // Arm while idle so first-frame visual markers are retained before any casts.
        markers ??= new(); markers.Enable();
        if (territory != Services.ClientState.TerritoryType)
        {
            territory = Services.ClientState.TerritoryType; lifecycle.Reset(); outbox.Clear();
        }
        if (now < nextRead) return;
        nextRead = now + .05;
        var events = markers.Drain();
        var frame = SnapshotReader.Read(now, events);
        if (Interlocked.Exchange(ref pendingAnnouncement, null) is { } announcement)
        {
            lifecycle.Start(AutomaticPractice.ParseStart(announcement), now);
            // An unknown scenario must not inherit the previous run's computed answers.
            outbox.Clear();
        }
        var target = lifecycle.Observe(frame, true);
        if (target == null)
        {
            outbox.Clear(); markers.ResetLossCounter();
            Status = lifecycle.UnsupportedScenario ? "No callouts for this exercise" : "Waiting for an exercise";
            return;
        }
        if (generation != lifecycle.Generation)
        {
            generation = lifecycle.Generation; solver = new(); lc = new();
            basic = UltimateCatalog.Find(target.EncounterId) is { Kind: UltimateModuleKind.CastPack } pack ? new(pack) : null;
            outbox.Clear(); History.Clear(); timeline.Reset(true);
        }
        if (!AutomaticPractice.HasContext(target, frame)) { outbox.Clear(); return; }
        prepared = (frame, target);
    }

    internal void Tick()
    {
        if (prepared is not { } observation || !Allowed) return;
        var (frame, target) = observation;
        prepared = null;
        var now = frame.TimeSeconds;
        frame = frame with { Territory = target.Territory, InCombat = true };
        var party = config.AnoMechPartyChat && config.NativeCommands && Services.Party.Length > 1 &&
            RaidOutputPolicy.HasPracticeServerParty(Services.Party.PartyId);
        if (previousParty != party) { outbox.Clear(); previousParty = party; }
        OutputStatus = target.LimitCut ? "Limit Cut: private Echo" : party ? "Shared chat (Party / preset channels)"
            : config.AnoMechPartyChat ? "Echo fallback: real party / native output unavailable" : "Private Echo";
        if (target.LimitCut) { ObserveLimitCut(frame); return; }
        timeline.ObserveSnapshot(frame, true, target.Territory);
        List<RaidCallout> calls;
        if (target.EncounterId == "umad")
        {
            var synchronized = solver.Synchronized;
            calls = solver.Observe(frame);
            if (synchronized && frame.Actors.Any(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener)) outbox.Clear();
            if (markers!.Dropped > 0) { solver.Invalidate("Marker stream lost events"); calls.Clear(); }
            calls.RemoveAll(c => !config.AllowsUmadCall(c.Key, practice: true));
            Status = "AnoMech · UMAD P4 · " + (solver.Fault ?? (solver.Synchronized ? "observing early hints" : "waiting for the opening cast"));
            if (solver.Fault != null) outbox.Clear();
        }
        else
        {
            calls = basic!.Observe(frame).Where(c => config.Allows(c.EncounterId, c.PhaseId, c.CallId))
                .Select(c => new RaidCallout(c.CallId, c.Text, c.ObservedAtSeconds)).ToList();
            Status = "AnoMech · " + target.EncounterId.ToUpperInvariant() + (config.EnabledUltimatePacks.Contains(target.EncounterId)
                ? " · enabled basic-cast rules" : " · pack disabled (pause on Home, then enable in Fights & callouts)");
        }
        foreach (var call in calls) timeline.RecordResolved(target.EncounterId, call, target.EncounterId == "umad" ? "p4" : basic?.CurrentPhaseId ?? "");
        calls = presets.Apply(target.Territory, calls);
        foreach (var call in calls.Where(c => !PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels))) Echo(call.Text);
        if (party) outbox.Enqueue(calls.Where(c => PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels)), config.SeparateCallouts);
        else
        {
            outbox.Clear();
            if (config.SeparateCallouts && calls.Count > 0) Echo(EchoCalloutFormatter.Separator);
        }
        if (party && GameCommandBridge.CanSendParty && outbox.Take(now) is { } queued)
        {
            var ruleAllowed = queued.Key.Length == 0 || (target.EncounterId == "umad"
                ? config.AllowsUmadCall(queued.Key, practice: true)
                : UltimateCatalog.Find(target.EncounterId)?.Calls.Any(c => c.Id == queued.Key && config.Allows(target.EncounterId, c.PhaseId, c.Id)) == true);
            if (!ruleAllowed || !PresetOutputPolicy.UseParty(queued.Output, party, config.AllowPublicPresetChannels) || !presets.StillEnabled(target.Territory, queued)) { outbox.Clear(); return; }
            try
            {
                if (GameCommandBridge.Send(PresetOutputPolicy.ChatCommand(queued.Output, queued.Text))) AddHistory(queued.Text);
                else Fallback(queued, now);
            }
            catch (InvalidOperationException ex)
            {
                config.NativeCommands = false; Services.PluginInterface.SavePluginConfig(config);
                Services.Log.Error(ex, "Automatic AnoMech shared output failed; Echo used"); Fallback(queued, now);
            }
        }
    }

    private void ObserveLimitCut(CombatSnapshot snapshot)
    {
        if (config.DisabledPhases.Contains("umad/p3")) { Status = "AnoMech · P3 Limit Cut disabled"; return; }
        var clones = Services.Objects.Where(a => a.BaseId == UmadLimitCutIds.Clone)
            .Select(a => new LimitCutClone(a.EntityId, a.BaseId, a.Position.X, a.Position.Z)).Take(17).ToArray();
        var contexts = snapshot.Actors.Count(a => a.BaseId == UmadLimitCutIds.Boss && a.Statuses.Any(s =>
            s.StatusId == UmadLimitCutIds.ContextStatus && s.Param == UmadLimitCutIds.ContextParam));
        var calls = lc.Observe(new(snapshot.TimeSeconds, contexts == 1, snapshot.LocalPlayerId, clones,
            snapshot.Lockons, markers!.Error == null && markers.Dropped == 0 && clones.Length <= 16));
        Status = "AnoMech · P3 Limit Cut · " + (lc.Issued ? "eight assignments issued; waiting for the next run" : lc.Status);
        foreach (var call in calls) Echo(call.MacroText);
        if (calls.Length > 0 && config.SeparateCallouts) Echo(EchoCalloutFormatter.Separator);
    }

    private void Fallback(QueuedRaidMessage first, double now)
    {
        foreach (var message in new[] { first }.Concat(outbox.DrainValid(now))) Echo(message.Text);
        OutputStatus = "Echo fallback: native shared output unavailable";
    }
    private void Echo(string text) { Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text }); AddHistory(text); }
    private void AddHistory(string text) { History.Add(text); if (History.Count > 40) History.RemoveAt(0); }

    public void Dispose() { Services.Chat.ChatMessageUnhandled -= OnChat; Suspend(); }
}
