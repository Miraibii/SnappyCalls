using System.Diagnostics;
using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

namespace SnappyCalls.Live;

// Framework-thread owner for source-reviewed basic cast packs. Does not solve assignments.
internal sealed class UltimateSession(Configuration config, PresetWorkspace presets, TimelineSession timeline) : IDisposable
{
    private UltimateEncounterDefinition? encounter;
    private UltimateCastObserver? observer;
    private HashSet<uint> actions = [];
    private readonly RaidChatOutbox outbox = new();
    private readonly List<CombatSnapshot> frames = [];
    private readonly List<RecordedCallout> requests = [];
    private readonly List<Task<string>> saving = [];
    private bool previousCombat;
    private bool armed;
    private bool previousParty;
    private double origin;
    private double nextRead;
    private long estimatedBytes;
    private bool truncated;
    private DateTimeOffset started;
    internal string Status { get; private set; } = "Basic cast packs inactive";
    internal string? CurrentPhase => observer?.CurrentPhaseId;
    internal string? LastRecording { get; private set; }
    internal List<string> History { get; } = [];
    internal bool OwnsDuty => encounter != null;

    internal void ClearPendingOutput() => outbox.Clear();
    internal bool HasPendingOutput => outbox.Count > 0;
    internal void PollPendingWork() => CompleteSave();

    internal void Reset()
    {
        Save(); outbox.Clear(); observer?.Reset();
        armed = false; previousCombat = Services.Condition[ConditionFlag.InCombat];
    }

    internal void Suspend()
    {
        Save(); outbox.Clear(); encounter = null; observer = null; actions.Clear(); armed = false;
    }

    internal void Tick()
    {
        CompleteSave();
        var duty = Services.ClientState.IsLoggedIn ? UltimateCatalog.ForTerritory(Services.ClientState.TerritoryType) : null;
        if (duty?.Id == "umad") duty = null;
        if (duty == null || !config.LiveEnabled || !config.EnabledUltimatePacks.Contains(duty.Id))
        {
            if (encounter != null) Suspend();
            Status = duty == null ? "No basic cast pack in this territory" : duty.Name + ": disabled";
            return;
        }
        var combat = Services.Condition[ConditionFlag.InCombat];
        if (encounter?.Id != duty.Id)
        {
            Suspend(); encounter = duty; observer = new(duty);
            actions = duty.Calls.SelectMany(c => c.ActionIds).ToHashSet();
            previousCombat = combat; armed = !combat;
        }
        if (!combat)
        {
            if (previousCombat) { Save(); observer!.Reset(); outbox.Clear(); }
            previousCombat = false; armed = true;
            Status = duty.Name + ": ready for a fresh pull (basic casts only)";
            return;
        }
        if (!previousCombat)
        {
            observer!.Reset(); outbox.Clear(); frames.Clear(); requests.Clear(); History.Clear();
            origin = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            started = DateTimeOffset.UtcNow; nextRead = origin; estimatedBytes = 0; truncated = false;
        }
        previousCombat = true;
        if (!armed) { Status = duty.Name + ": enabled during combat; waiting for a fresh pull"; return; }
        if (previousParty != config.UltimatePartyChat) { outbox.Clear(); previousParty = config.UltimatePartyChat; }
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (now < nextRead) return;
        nextRead = now + .05;
        var frame = SnapshotReader.Read(now - origin, [], actions);
        var calls = observer!.Observe(frame).Where(c => config.Allows(c.EncounterId, c.PhaseId, c.CallId)).ToArray();
        foreach (var call in calls) timeline.RecordResolved(duty.Id, new(call.CallId, call.Text, call.ObservedAtSeconds), call.PhaseId);
        var resolved = presets.Apply(duty.Territory, calls.Select(c => new RaidCallout(c.CallId, c.Text, c.ObservedAtSeconds)));
        var estimate = 256L + frame.Actors.Length * 160L + (frame.Actors.Sum(a => a.Statuses.Length) + frame.LocalStatuses.Length) * 128L;
        if (!truncated && frames.Count < 12000 && estimatedBytes + estimate <= 32 * 1024 * 1024)
        { frames.Add(frame); estimatedBytes += estimate; }
        else truncated = true;
        var party = config.UltimatePartyChat && config.NativeCommands && Services.Party.Length > 1 && RaidOutputPolicy.HasPracticeServerParty(Services.Party.PartyId);
        foreach (var call in resolved.Where(c => !PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels))) Echo(call.Text, call.ObservedAtSeconds, frame.TimeSeconds);
        if (party) outbox.Enqueue(resolved.Where(c => PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels)), config.SeparateCallouts);
        else
        {
            outbox.Clear();
            if (config.SeparateCallouts && resolved.Count > 0) Echo(EchoCalloutFormatter.Separator, frame.TimeSeconds, frame.TimeSeconds);
        }
        if (party && GameCommandBridge.CanSendParty && outbox.Take(frame.TimeSeconds) is { } message)
        {
            var definition = duty.Calls.FirstOrDefault(c => c.Id == message.Key);
            if (!presets.StillEnabled(duty.Territory, message)) return;
            if (message.Key.Length != 0 && (definition == null || !config.Allows(duty.Id, definition.PhaseId, definition.Id))) return;
            try
            {
                if (PresetOutputPolicy.UseParty(message.Output, true, config.AllowPublicPresetChannels) && GameCommandBridge.Send(PresetOutputPolicy.ChatCommand(message.Output, message.Text))) Record(message.Text, message.ObservedAtSeconds, frame.TimeSeconds, PresetOutputPolicy.ChannelLabel(message.Output));
                else Fallback(message, frame.TimeSeconds, duty);
            }
            catch (InvalidOperationException ex)
            {
                config.NativeCommands = false; Services.PluginInterface.SavePluginConfig(config);
                Services.Log.Error(ex, "Basic cast pack native output failed; using Echo.");
                Fallback(message, frame.TimeSeconds, duty);
            }
        }
        Status = $"{duty.Name}: last recognized group {observer.CurrentPhaseId ?? "none"}; {(party ? config.AllowPublicPresetChannels ? "Shared requests (per-rule channels)" : "Party requests" : "Echo")}; source-reviewed basic casts, live validation pending";
        if (truncated) Status += "; recording limit reached (callouts continue)";
        if (observer.Issue != null) Status += "; " + observer.Issue;
    }

    private void Fallback(QueuedRaidMessage current, double now, UltimateEncounterDefinition duty)
    {
        foreach (var message in new[] { current }.Concat(outbox.DrainValid(now)))
        {
            var definition = duty.Calls.FirstOrDefault(c => c.Id == message.Key);
            if (message.Key.Length == 0 || definition != null && config.Allows(duty.Id, definition.PhaseId, definition.Id)) Echo(message.Text, message.ObservedAtSeconds, now);
        }
    }

    private void Echo(string text, double observed, double now)
    {
        Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text });
        Record(text, observed, now, "Echo");
    }

    private void Record(string text, double observed, double now, string destination)
    {
        var requestedAt = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - origin;
        if (requests.Count < 4096) requests.Add(new(observed, requestedAt, text, destination));
        History.Add(destination + ": " + text); if (History.Count > 40) History.RemoveAt(0);
    }

    private void Save()
    {
        CompleteSave();
        if (frames.Count == 0) return;
        if (saving.Count >= 2)
        {
            Services.Log.Error("Recording backlog full; a bounded basic-cast capture was dropped.");
            Status = "Recording backlog full; latest capture could not be saved";
            frames.Clear(); requests.Clear(); return;
        }
        var capture = new CombatRecording
        {
            CaptureMode = encounter?.Id ?? "Ultimate",
            StartedUtc = started,
            Frames = frames.ToArray(),
            Callouts = requests.ToArray(),
            Truncated = truncated,
            PresetId = encounter == null ? "" : presets.ActiveForTerritory(encounter.Territory)?.Id ?? "",
            PresetSnapshotJson = encounter != null && presets.ActiveForTerritory(encounter.Territory) is { } profile ? PresetCodec.Export(profile) : ""
        };
        var directory = Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "Recordings");
        saving.Add(Task.Run(() =>
        {
            capture.Validate(); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{capture.CaptureMode}-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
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
            catch (Exception ex) { Services.Log.Error(ex, "Basic cast pack recording failed."); }
            saving.Remove(task);
        }
    }

    /// <summary>Saves value snapshots and clears queued output without sending commands.</summary>
    public void Dispose() => Suspend();
}
