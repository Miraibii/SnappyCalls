using System.Diagnostics;
using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

namespace SnappyCalls.Live;

internal sealed class RealUmadSession(Configuration config, PresetWorkspace presets, TimelineSession timeline) : IDisposable
{
    private HeadmarkerObserver? markers;
    private HeadmarkerCalibration calibration = new();
    private RaidCalloutSolver solver = new();
    private readonly RealLimitCutObserver realLc = new();
    private AnoMechObserver panelObserver = new(config.Role);
    private readonly RaidChatOutbox outbox = new();
    private readonly RaidChatOutbox lcPartyOutbox = new(10);
    private readonly List<CombatSnapshot> frames = [];
    private readonly List<RecordedCallout> requests = [];
    private bool previousCombat = Services.Condition[ConditionFlag.InCombat];
    private bool armed;
    private bool suspended;
    private bool lastParty;
    private bool partyTestRequested;
    private double origin;
    private double nextRead;
    private DateTimeOffset started;
    private readonly List<Task<string>> saving = [];
    private long estimatedBytes;
    private bool truncated;
    private bool recordingP4;

    internal string Status { get; private set; } = "Real UMAD observer disabled";
    internal List<string> History { get; } = [];
    internal string? LastRecording { get; private set; }
    internal string? CalibrationIssue => calibration.Issue;
    internal string? OutputIssue { get; private set; }
    internal EncounterState Panels => panelObserver.State;
    internal bool OwnsDuty => config.EnableRealUmad && Services.ClientState.IsLoggedIn && Services.ClientState.TerritoryType == UmadDutyIds.Territory;
    internal bool ReadyForCustomOutput => armed;
    internal void RequestPartyTest() => partyTestRequested = true;
    internal void ClearPendingOutput() { outbox.Clear(); lcPartyOutbox.Clear(); }
    internal bool HasPendingOutput => outbox.Count > 0 || lcPartyOutbox.Count > 0;
    internal void PollPendingWork() => CompleteSave();

    internal void Suspend()
    {
        partyTestRequested = false;
        if (suspended) return;
        Save(); markers?.Dispose(); markers = null; outbox.Clear(); lcPartyOutbox.Clear();
        solver.Reset(); realLc.Reset(); panelObserver = new(config.Role); calibration = new(); recordingP4 = false;
        armed = false; suspended = true;
    }

    internal void Reset(string reason)
    {
        Save(); solver.Reset(); realLc.Reset(); panelObserver = new(config.Role); outbox.Clear(); lcPartyOutbox.Clear(); calibration = new(); armed = false; recordingP4 = false;
        previousCombat = Services.Condition[ConditionFlag.InCombat];
        markers?.Drain();
        Status = reason + "; waiting for next fresh pull";
    }

    internal void Tick()
    {
        CompleteSave();
        var combat = Services.Condition[ConditionFlag.InCombat];
        if (partyTestRequested)
        {
            partyTestRequested = false;
            if (!combat && Services.ClientState.IsLoggedIn && Services.Party.Length > 1 && config.NativeCommands)
                TryShared("Party output test");
            else Services.Chat.PrintError("Party test not sent: leave combat, join a party and enable native game commands.");
        }
        if (!OwnsDuty)
        {
            if (markers != null)
            {
                Save(); markers.Dispose(); markers = null; outbox.Clear(); lcPartyOutbox.Clear(); solver.Reset(); realLc.Reset();
                panelObserver = new(config.Role); calibration = new(); recordingP4 = false;
            }
            previousCombat = combat; armed = false;
            Status = config.EnableRealUmad ? "UMAD enabled; outside duty 1363" : "Real UMAD observer disabled";
            return;
        }
        if (suspended) { suspended = false; previousCombat = combat; armed = false; }
        if (markers == null) { markers = new(); markers.Enable(); previousCombat = combat; armed = false; }
        if (!combat)
        {
            if (previousCombat) { Save(); solver.Reset(); realLc.Reset(); panelObserver = new(config.Role); outbox.Clear(); lcPartyOutbox.Clear(); recordingP4 = false; }
            previousCombat = false; armed = true; markers.Drain(); markers.ResetLossCounter();
            Status = "UMAD ready; start a fresh pull from P1 (server validation pending)";
            return;
        }
        if (!previousCombat)
        {
            solver = new(); realLc.Reset(); panelObserver = new(config.Role); calibration = new(); outbox.Clear(); lcPartyOutbox.Clear(); frames.Clear(); requests.Clear(); History.Clear();
            estimatedBytes = 0; truncated = false; recordingP4 = false;
            origin = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            started = DateTimeOffset.UtcNow; nextRead = origin;
        }
        previousCombat = true;
        if (!armed)
        {
            Status = "UMAD: enabled/loaded during combat; waiting for a fresh pull";
            var observedAt = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            timeline.ObserveSnapshot(SnapshotReader.Read(observedAt, []) with { RawLockons = markers.Drain() }, false);
            return;
        }
        if (lastParty != config.UmadPartyChat) { outbox.Clear(); lcPartyOutbox.Clear(); lastParty = config.UmadPartyChat; }
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (now < nextRead) return;
        nextRead = now + .05;
        var rawMarkers = markers.Drain().Select(m => m with { TimeSeconds = m.TimeSeconds - origin }).ToArray();
        var frame = SnapshotReader.Read(now - origin, []);
        // Keep audit data even if the server actor BaseId differs from the reviewed profile.
        // An action match starts recording only; it does not authorize any group callout.
        if (frame.Actors.Any(a => a.ActionId == AnoMechP4Ids.Opener)) recordingP4 = true;
        var players = Services.Objects.Where(o => o is IPlayerCharacter).Select(o => o.EntityId).ToHashSet();
        var beforeP4 = !solver.Synchronized && !frame.Actors.Any(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener);
        var normalized = calibration.Normalize(rawMarkers, beforeP4, players);
        if (markers.Dropped > 0 || markers.Error != null) normalized = [];
        frame = frame with { Lockons = normalized, RawLockons = rawMarkers };
        timeline.ObserveSnapshot(frame, false);
        ObserveRealLimitCut(frame, markers.Dropped == 0 && markers.Error == null);
        panelObserver.Observe(frame);
        var calls = solver.Observe(frame);
        foreach (var call in calls) timeline.RecordResolved("umad", call, "p4");
        calls.RemoveAll(c => !config.AllowsUmadCall(c.Key));
        calls = presets.Apply(UmadDutyIds.Territory, calls);
        if (markers.Dropped > 0) { solver.Invalidate("Headmarker stream lost events; group calls suppressed for this pull."); calls.Clear(); }
        var canParty = RaidOutputPolicy.CanSendParty(config.UmadPartyChat, config.NativeCommands, Services.Party.Length, calibration.Ready, false);
        var local = calls.Where(c => !PresetOutputPolicy.UseParty(c.Output, canParty, config.AllowPublicPresetChannels)).ToArray();
        if (solver.Fault == null)
            foreach (var call in local) Echo(call.Text, call.ObservedAtSeconds);
        var partyCalls = calls.Where(c => PresetOutputPolicy.UseParty(c.Output, canParty, config.AllowPublicPresetChannels)).ToArray();
        if (recordingP4)
        {
            var estimate = 256L + frame.Actors.Length * 160L + (frame.Actors.Sum(a => a.Statuses.Length) + frame.LocalStatuses.Length) * 128L + (frame.Lockons.Length + frame.RawLockons.Length) * 96L;
            if (!truncated && frames.Count < 12000 && estimatedBytes + estimate <= 32 * 1024 * 1024) { frames.Add(frame); estimatedBytes += estimate; }
            else truncated = true;
        }
        if (solver.Fault != null) outbox.Clear();
        else if (canParty)
            outbox.Enqueue(partyCalls, config.SeparateCallouts);
        else
        {
            outbox.Clear();
            if (config.SeparateCallouts && calls.Count > 0) Echo(EchoCalloutFormatter.Separator, frame.TimeSeconds);
        }
        if (canParty && solver.Fault == null && GameCommandBridge.CanSendParty)
        {
            var message = outbox.Take(frame.TimeSeconds);
            if (message != null && config.AllowsUmadCall(message.Key.Length == 0 ? "separator" : message.Key) && presets.StillEnabled(1363, message))
            {
                if (PresetOutputPolicy.UseParty(message.Output, true, config.AllowPublicPresetChannels) && TryShared(message.Text, message.Output)) Record(message.Text, message.ObservedAtSeconds, PresetOutputPolicy.ChannelLabel(message.Output));
                else foreach (var pending in new[] { message }.Concat(outbox.DrainValid(frame.TimeSeconds)))
                    if (config.AllowsUmadCall(pending.Key.Length == 0 ? "separator" : pending.Key)) Echo(pending.Text, pending.ObservedAtSeconds);
            }
        }
        var route = canParty ? config.AllowPublicPresetChannels ? "Shared chat (per-rule channels)" : "Party (native /p requests)" : "Echo (local only)";
        Status = solver.Fault != null ? "UMAD: " + solver.Fault :
            $"UMAD experimental: {route}; P4 {(solver.Synchronized ? $"{solver.CalloutCount}/6 calls" : "waiting for opener")}; markers {(calibration.Ready ? "calibrated" : "not calibrated")}";
        if (config.RealLimitCutEcho && !solver.Synchronized) Status += "; " + realLc.Status + (config.RealLimitCutPartyChat ? $"; LC /p queued: {lcPartyOutbox.Count}" : "; LC private Echo");
        if (markers.Error != null) Status += "; headmarker hook unavailable";
        if (solver.Issue != null) Status += "; " + solver.Issue;
    }

    private void ObserveRealLimitCut(CombatSnapshot frame, bool reliable)
    {
        var playerObjects = Services.Objects.OfType<IPlayerCharacter>().Select(p => p.EntityId).ToHashSet();
        var aliveParty = Services.Party.Where(p => p.CurrentHP > 0 && playerObjects.Contains(p.EntityId)).Select(p => p.EntityId).ToHashSet();
        var clones = Services.Objects.Where(a => a.BaseId == UmadLimitCutIds.Clone)
            .Select(a => new LimitCutClone(a.EntityId, a.BaseId, a.Position.X, a.Position.Z)).Take(17).ToArray();
        var calls = realLc.Observe(frame, clones, aliveParty, calibration.Ready,
            reliable && Services.Party.Length == 8 && RaidOutputPolicy.HasPracticeServerParty(Services.Party.PartyId),
            config.RealLimitCutEcho && !config.DisabledPhases.Contains("umad/p3"));
        if (!config.RealLimitCutPartyChat)
        {
            lcPartyOutbox.Clear();
            foreach (var call in calls) Echo(call.MacroText, frame.TimeSeconds);
            if (calls.Length > 0 && config.SeparateCallouts) Echo(EchoCalloutFormatter.Separator, frame.TimeSeconds);
            return;
        }
        var partyAllowed = config.UmadPartyChat && config.NativeCommands && realLc.CanDeliver;
        if (!partyAllowed) { lcPartyOutbox.Clear(); return; }
        lcPartyOutbox.Enqueue(calls.Select(call => new RaidCallout("lc:" + call.Number,
            call.MacroText, frame.TimeSeconds, PresetOutput.Party)), config.SeparateCallouts);
        if (GameCommandBridge.CanSendParty && lcPartyOutbox.Take(frame.TimeSeconds) is { } message)
        {
            // Fixed destination: LC never enters preset routing, Yell/Shout or Echo fallback.
            if (TryShared(message.Text, PresetOutput.Party)) Record(message.Text, message.ObservedAtSeconds, "Party");
            else lcPartyOutbox.Clear();
        }
    }

    private bool TryShared(string text, PresetOutput route = PresetOutput.Party)
    {
        try
        {
            if (GameCommandBridge.Send(PresetOutputPolicy.ChatCommand(route, text))) { OutputIssue = null; return true; }
            OutputIssue = "Shared-chat request was not dispatched; check /xllog.";
            Services.Log.Warning("UMAD shared-chat request was not dispatched.");
        }
        catch (InvalidOperationException ex)
        {
            config.NativeCommands = false;
            OutputIssue = "Native party output failed and was disabled; see /xllog.";
            Services.PluginInterface.SavePluginConfig(config);
            Services.Log.Error(ex, "UMAD native output disabled after dispatch failed.");
            Services.Chat.PrintError("Shared-chat dispatch failed; native output disabled. See /xllog.");
        }
        return false;
    }

    private void Echo(string text, double observed)
    {
        Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = new SeStringBuilder().AddText(text).Build() });
        Record(text, observed, "Echo");
    }

    private void Record(string text, double observed, string channel)
    {
        if (requests.Count < 4096) requests.Add(new(observed, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - origin, text, channel));
        History.Add(channel + ": " + text); if (History.Count > 40) History.RemoveAt(0);
    }

    private void Save()
    {
        if (frames.Count == 0) return;
        CompleteSave();
        if (saving.Count >= 2)
        {
            OutputIssue = "Recording backlog full; latest capture could not be saved";
            Services.Log.Error("UMAD recording backlog full; a bounded capture was dropped.");
            frames.Clear(); requests.Clear(); return;
        }
        var capture = new CombatRecording
        {
            CaptureMode = "UMAD",
            StartedUtc = started,
            Frames = frames.ToArray(),
            Callouts = requests.ToArray(),
            HeadmarkerOffset = calibration.Offset,
            Truncated = truncated,
            IsSupport = config.IsSupport,
            PresetId = presets.ActiveForTerritory(1363)?.Id ?? "",
            PresetSnapshotJson = presets.ActiveForTerritory(1363) is { } profile ? PresetCodec.Export(profile) : ""
        };
        var directory = Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "Recordings");
        saving.Add(Task.Run(() =>
        {
            capture.Validate(); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"UMAD-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(stream, capture); return path;
        }));
        frames.Clear(); requests.Clear();
    }

    private void CompleteSave()
    {
        foreach (var task in saving.Where(t => t.IsCompleted).ToArray())
        {
            try { LastRecording = task.GetAwaiter().GetResult(); }
            catch (Exception ex) { Services.Log.Error(ex, "UMAD recording save failed."); }
            saving.Remove(task);
        }
    }

    /// <summary>Releases native observation and saves any captured P4 data without sending chat.</summary>
    public void Dispose() { Save(); markers?.Dispose(); markers = null; }
}
