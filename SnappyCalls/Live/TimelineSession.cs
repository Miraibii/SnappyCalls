using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;

namespace SnappyCalls.Live;

// One bounded inspector and custom-rule transport. Existing solvers keep ownership of their resolved calls.
internal sealed class TimelineSession(Configuration config, PresetWorkspace presets) : IDisposable
{
    private readonly TimelineCollector collector = new();
    private readonly CustomTimelineEngine engine = new();
    private readonly RaidChatOutbox outbox = new();
    private readonly GameNames names = new();
    private HeadmarkerObserver? markers;
    private double nextRead;
    private double lastOrigin = double.NaN;
    private double lastNow;
    private long revision = -1;
    private bool practice;
    private bool outputAllowed;
    private bool lastRoute;
    private string? markerIssue;
    private uint currentTerritory;
    private Task<string[]>? preview;
    internal IReadOnlyList<TimelineEvent> History => collector.History;
    internal IReadOnlyList<ExpectedTimelineEntry> Upcoming => presets.ActiveForTerritory(currentTerritory) is { } p
        ? engine.Upcoming(p, lastNow) : [];
    internal string Status { get; private set; } = "Inspector waiting for combat";
    internal string? Issue => markers?.Error ?? markerIssue ?? collector.Issue ?? engine.Issue;
    internal List<string> OutputHistory { get; } = [];
    internal string[] PreviewLines { get; private set; } = [];
    internal string PreviewStatus { get; private set; } = "Silent preview does not send chat or model server latency.";
    internal string TerritoryName => names.Territory(Services.ClientState.TerritoryType);
    internal string ObservedTerritoryName => names.Territory(CurrentTerritory);
    internal uint CurrentTerritory => currentTerritory == 0 ? Services.ClientState.TerritoryType : currentTerritory;

    internal void OptionsChanged()
    {
        outbox.Clear();
        if (revision != presets.Revision) { engine.Reset(); revision = presets.Revision; }
    }

    internal void Reset(bool clearHistory = false)
    {
        outbox.Clear(); engine.Reset(); lastOrigin = double.NaN;
        if (clearHistory) collector.Reset();
    }

    internal void BeginTick(bool external, bool isPractice, bool mayOutput, bool replay, bool explicitLcTest = false)
    {
        if (preview is { IsCompleted: true })
        {
            try { PreviewLines = preview.GetAwaiter().GetResult(); PreviewStatus = "Silent replay complete; logic only, no Party requests or latency simulation."; }
            catch (Exception ex) { PreviewStatus = "Silent preview failed: " + ex.Message; Services.Log.Error(ex, "Preset preview failed."); }
            preview = null;
        }
        if (explicitLcTest)
        {
            outputAllowed = false; markers?.Dispose(); markers = null; Reset(true);
            Status = "Dedicated LC test active; global inspector and custom output paused"; return;
        }
        outputAllowed = mayOutput && !replay;
        if (practice != isPractice)
        {
            if (isPractice) Reset(true);
            else
            {
                collector.Observe(new(Now(), currentTerritory, false, 0, [], [], []));
                engine.Reset(); outbox.Clear();
            }
            practice = isPractice;
        }
        if (revision != presets.Revision) { engine.Reset(); outbox.Clear(); revision = presets.Revision; }
        if (!outputAllowed) outbox.Clear();
        if (!config.TimelineEnabled || replay || !Services.ClientState.IsLoggedIn)
        {
            markers?.Dispose(); markers = null; Reset(true);
            Status = replay ? "Replay: no inspector chat output" : "Inspector disabled / logged out"; return;
        }
        if (external)
        {
            markers?.Dispose(); markers = null;
            if (!isPractice && !Services.Condition[ConditionFlag.InCombat])
                ObserveSnapshot(ReadSnapshot(Now(), []), false);
            return;
        }
        markers ??= new(); markers.Enable();
        var now = Now();
        if (now < nextRead) return;
        nextRead = now + .05;
        var events = markers.Drain();
        if (!Services.Condition[ConditionFlag.InCombat]) { markers.ResetLossCounter(); markerIssue = null; }
        if (markers.Dropped > 0) markerIssue = "Marker events were lost; raw markers remain inspection-only.";
        ObserveSnapshot(ReadSnapshot(now, []) with { RawLockons = events }, false);
    }

    internal void PreviewSelected()
    {
        if (preview != null) return;
        var selected = presets.ActiveForTerritory(CurrentTerritory);
        if (selected == null) { PreviewStatus = "Select a preset for this observed fight first."; return; }
        var profile = presets.DraftCopy(selected);
        var history = collector.History.ToArray(); var reliable = collector.PullClockKnown;
        preview = Task.Run(() => SilentPresetReplay.Run(profile, history, reliable));
        PreviewStatus = "Replaying selected preset against observed history; no chat output...";
    }

    internal void ObserveSnapshot(CombatSnapshot supplied, bool isPractice, uint? practiceTerritory = null)
    {
        if (!config.TimelineEnabled) return;
        var now = Now();
        var delta = now - supplied.TimeSeconds;
        var frame = supplied with
        {
            TimeSeconds = now,
            Territory = isPractice ? practiceTerritory ?? UmadDutyIds.Territory : supplied.Territory,
            InCombat = isPractice || supplied.InCombat,
            Lockons = supplied.Lockons.Select(m => m with { TimeSeconds = m.TimeSeconds + delta }).ToArray(),
            RawLockons = supplied.RawLockons.Select(m => m with { TimeSeconds = m.TimeSeconds + delta }).ToArray(),
        };
        // Keep the last fight inspectable after leaving it; a new combat observation resets its scope.
        if (!frame.InCombat && collector.History.Count > 0 && frame.Territory != currentTerritory)
        { Status = "Last observed fight retained; waiting for a new pull"; return; }
        currentTerritory = frame.Territory;
        var fresh = collector.Observe(frame, names.Resolve);
        if (!collector.Active) { engine.Reset(); outbox.Clear(); Status = "Inspector ready; last pull history retained"; return; }
        lastNow = now - collector.OriginSeconds;
        if (lastOrigin != collector.OriginSeconds) { engine.Reset(); outbox.Clear(); lastOrigin = collector.OriginSeconds; }
        if (CustomTimelineLifecycle.NeedsPracticeRestart(isPractice, engine.PhaseAnchored, fresh))
        { engine.Reset(); outbox.Clear(); }
        var preset = presets.ActiveForTerritory(frame.Territory);
        if (preset != null)
        {
            var calls = engine.Evaluate(preset, fresh, lastNow, collector.PullClockKnown);
            if (engine.PhaseAnchored) collector.SetPhase(engine.CurrentPhaseId, engine.PhaseStartedAt);
            var selected = calls.Where(c => Allowed(preset, c.PhaseId, c.RuleId)).ToArray();
            var party = PartyAllowed(frame.Territory);
            if (lastRoute != party) { outbox.Clear(); lastRoute = party; }
            var queued = selected.Where(c => PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels))
                .Select(c => new RaidCallout(c.RuleId, c.Text, lastNow, c.Output)).ToArray();
            if (outputAllowed)
            {
                foreach (var call in selected.Where(c => !PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels))) Echo(call.Text);
                outbox.Enqueue(queued, false);
            }
        }
        Status = $"Observed timeline: {collector.History.Count}/1000 entries; " +
            (collector.PullClockKnown ? $"pull {lastNow:F1}s" : $"observation {lastNow:F1}s (pull start unknown)");
        if (outbox.ExpiredCount + outbox.OverflowCount > 0)
            Status += $"; custom Party requests expired {outbox.ExpiredCount}, overflow {outbox.OverflowCount} (session totals)";
    }

    // Called after existing solver queues: custom traffic must not take Thunder/Ice's next native slot.
    internal void FlushCustom()
    {
        if (!outputAllowed || !collector.Active || !config.TimelineEnabled || !PartyAllowed(currentTerritory) || !GameCommandBridge.CanSendParty) return;
        var preset = presets.ActiveForTerritory(currentTerritory);
        if (preset == null) return;
        if (outbox.Take(lastNow) is not { } message) return;
        var rule = preset.Rules.FirstOrDefault(r => r.Id == message.Key);
        if (rule == null || !Allowed(preset, rule.PhaseId, rule.Id)) return;
        try
        {
            if (PresetOutputPolicy.UseParty(message.Output, true, config.AllowPublicPresetChannels) && GameCommandBridge.Send(PresetOutputPolicy.ChatCommand(message.Output, message.Text))) AddHistory(PresetOutputPolicy.ChannelLabel(message.Output) + " request: " + message.Text);
            else Fallback(message, lastNow, preset);
        }
        catch (InvalidOperationException ex)
        {
            config.NativeCommands = false; Services.PluginInterface.SavePluginConfig(config);
            Services.Log.Error(ex, "Custom preset Party output failed; valid pending instructions kept local.");
            Fallback(message, lastNow, preset);
        }
    }

    internal void RecordResolved(string encounterId, RaidCallout call, string phase)
    {
        if (!collector.Active || !config.TimelineEnabled) return;
        var now = Math.Max(0, Now() - collector.OriginSeconds);
        collector.RecordResolved(call.Key, call.OriginalText.Length == 0 ? call.Text : call.OriginalText, now, phase, call.SetNumber);
    }

    private bool Allowed(EncounterPreset preset, string phase, string rule)
    {
        if (!outputAllowed || !config.LiveEnabled) return false;
        if (preset.TerritoryId == UmadDutyIds.Territory)
        {
            if (!practice && !config.EnableRealUmad || config.DisabledPhases.Contains("umad/" + phase)) return false;
        }
        else if (UltimateCatalog.ForTerritory(preset.TerritoryId) is { } known)
        {
            if (!config.EnabledUltimatePacks.Contains(known.Id) || config.DisabledPhases.Contains(known.Id + "/" + phase)) return false;
        }
        else if (!config.EnabledCustomFights.Contains(preset.TerritoryId)) return false;
        return preset.Phases.Any(p => p.Id == phase && p.Enabled) && preset.Rules.Any(r => r.Id == rule && r.Enabled);
    }

    private bool PartyAllowed(uint territory) => outputAllowed && config.NativeCommands && Services.Party.Length > 1 &&
        RaidOutputPolicy.HasPracticeServerParty(Services.Party.PartyId) &&
        (practice ? config.AnoMechPartyChat : territory == 1363 ? config.UmadPartyChat : config.UltimatePartyChat);

    private void Echo(string text)
    {
        Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text }); AddHistory("Echo: " + text);
    }

    private void Fallback(QueuedRaidMessage first, double now, EncounterPreset preset)
    {
        foreach (var message in new[] { first }.Concat(outbox.DrainValid(now)))
            if (preset.Rules.FirstOrDefault(r => r.Id == message.Key) is { } rule && Allowed(preset, rule.PhaseId, rule.Id)) Echo(message.Text);
    }

    private void AddHistory(string text) { OutputHistory.Add($"{lastNow:F2}s " + text); if (OutputHistory.Count > 40) OutputHistory.RemoveAt(0); }
    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private static CombatSnapshot ReadSnapshot(double now, LockonObservation[] markers)
    {
        var local = Services.Objects.LocalPlayer;
        if (!Services.Condition[ConditionFlag.InCombat])
            return new(now, Services.ClientState.TerritoryType, false, local?.EntityId ?? 0, [], [], markers);
        var actors = new List<ActorSnapshot>();
        foreach (var obj in Services.Objects)
        {
            if (obj is not IBattleChara battle || obj.ObjectKind != ObjectKind.BattleNpc && obj.EntityId != local?.EntityId) continue;
            if (actors.Count == 256) break;
            var statuses = battle.StatusList.Where(s => s.StatusId != 0).Take(60)
                .Select(s => new StatusObservation(s.StatusId, s.RemainingTime, s.SourceId, s.Param)).ToArray();
            actors.Add(new(obj.EntityId, obj.BaseId, battle.IsCasting ? battle.CastActionId : 0,
                battle.IsCasting ? battle.CurrentCastTime : 0, battle.IsCasting ? battle.TotalCastTime : 0, statuses));
        }
        var localStatuses = local?.StatusList.Where(s => s.StatusId != 0).Take(60)
            .Select(s => new StatusObservation(s.StatusId, s.RemainingTime, s.SourceId, s.Param)).ToArray() ?? [];
        return new(now, Services.ClientState.TerritoryType, Services.Condition[ConditionFlag.InCombat], local?.EntityId ?? 0,
            actors.ToArray(), localStatuses, markers);
    }

    /// <summary>Disposes the inspector-only marker hook and discards unsent custom instructions.</summary>
    public void Dispose() { markers?.Dispose(); markers = null; outbox.Clear(); }
}
