using System.Diagnostics;
using System.Text.Json;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;

namespace SnappyCalls.Live;

internal sealed class DiagnosticSession(Configuration config, PresetWorkspace presets, TimelineSession timeline) : IDisposable
{
    private readonly string directory = System.IO.Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "Recordings");
    private readonly List<CombatSnapshot> frames = [];
    private HeadmarkerObserver? markers;
    private double nextRead;
    private double origin;
    private DateTimeOffset started;
    private bool startRequested;
    private PlayerRole role;
    private RaidCalloutSolver groupSolver = new();
    private bool separators = true;
    private readonly List<RecordedCallout> callouts = [];
    private Task<string>? saving;
    private Task<(AnoMechObserver Observer, string[] Lines, string[] Raw)>? replay;
    private string? lastFile;
    private long estimatedBytes;
    private bool truncated;
    private bool partyRequested;
    private readonly RaidChatOutbox outbox = new();
    internal string OutputStatus { get; private set; } = "Practice: Echo";

    internal bool Active { get; private set; }
    internal bool PendingStart => startRequested;
    internal bool ShowReplay { get; private set; }
    internal bool IsReplay => ShowReplay || replay != null;
    internal bool Busy => saving != null || replay != null;
    internal AnoMechObserver Observer { get; private set; } = new(PlayerRole.Dps);
    internal List<string> History { get; } = [];
    internal List<string> RawHistory { get; } = [];
    internal CombatSnapshot? Latest { get; private set; }
    internal int FrameCount => frames.Count;
    internal string FileStatus { get; private set; } = "No recording saved yet";
    internal string DirectoryPath => directory;
    internal string? HookError => markers?.Error;
    internal void ClearPendingOutput() => outbox.Clear();
    internal bool HasPendingOutput => outbox.Count > 0;
    internal void PollPendingWork() => CompleteWork();

    internal void Start(PlayerRole selectedRole, bool separateSections = true)
    {
        if (Busy) return;
        role = selectedRole;
        separators = separateSections;
        partyRequested = config.AnoMechPartyChat;
        startRequested = true;
        ShowReplay = false;
    }

    internal void Tick()
    {
        CompleteWork();
        if (startRequested)
        {
            startRequested = false;
            markers?.Dispose();
            markers = new(); markers.Enable();
            frames.Clear(); History.Clear(); RawHistory.Clear(); callouts.Clear(); Latest = null; outbox.Clear();
            estimatedBytes = 0; truncated = false;
            Observer = new(role);
            groupSolver = new();
            origin = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            nextRead = origin;
            started = DateTimeOffset.UtcNow;
            Active = true;
            FileStatus = "Recording in memory; use Stop + Save after the exercise";
            OutputStatus = partyRequested ? "Practice: Party selected; actual party membership is required" : "Practice: Echo";
            if (markers.Error != null) Observer.ReportMissingHeadmarkers();
        }
        if (!Active) return;
        if (!Services.ClientState.IsLoggedIn) { StopAndSave(); return; }
        var now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (now < nextRead) return;
        nextRead = now + 0.05;
        var events = markers!.Drain().Select(m => m with { TimeSeconds = m.TimeSeconds - origin }).ToArray();
        Latest = SnapshotReader.Read(now - origin, events);
        timeline.ObserveSnapshot(markers.Dropped > 0 ? Latest with { Lockons = [], RawLockons = Latest.Lockons } : Latest, true);
        var estimate = 256L + Latest.Actors.Length * 160L +
            (Latest.Actors.Sum(a => a.Statuses.Length) + Latest.LocalStatuses.Length) * 128L + Latest.Lockons.Length * 96L;
        if (!truncated && frames.Count < 12000 && estimatedBytes + estimate <= 32 * 1024 * 1024)
        { frames.Add(Latest); estimatedBytes += estimate; }
        else { truncated = true; FileStatus = "Recording size/frame limit reached; echo continues, recording is truncated"; }
        if (markers.Dropped > 0) Observer.State.Fail("Headmarker event queue overflow; final resolutions paused.");
        var rawLines = Observer.Observe(Latest);
        foreach (var raw in rawLines)
        {
            RawHistory.Add($"{Latest.TimeSeconds:F3}s {raw}");
            if (RawHistory.Count > 150) RawHistory.RemoveAt(0);
        }
        var wasSynchronized = groupSolver.Synchronized;
        var groupCalls = groupSolver.Observe(Latest);
        foreach (var call in groupCalls) timeline.RecordResolved("umad", call, "p4");
        groupCalls.RemoveAll(c => !config.AllowsUmadCall(c.Key, practice: true));
        groupCalls = presets.Apply(1363, groupCalls);
        if (wasSynchronized && Latest.Actors.Any(a => a.BaseId == AnoMechP4Ids.Kefka && a.ActionId == AnoMechP4Ids.Opener)) outbox.Clear();
        if (markers.Dropped > 0) { groupSolver.Invalidate("Headmarker stream lost events; group calls suppressed."); groupCalls.Clear(); }
        var partySize = RaidOutputPolicy.HasPracticeServerParty(Services.Party.PartyId) ? Services.Party.Length : 0;
        var party = RaidOutputPolicy.CanSendPracticeParty(partyRequested, config.NativeCommands, partySize, Active, IsReplay);
        if (groupSolver.Fault == null)
            foreach (var call in groupCalls.Where(c => !PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels))) Echo(call.Text, call.ObservedAtSeconds);
        var partyCalls = groupCalls.Where(c => PresetOutputPolicy.UseParty(c.Output, party, config.AllowPublicPresetChannels)).ToArray();
        OutputStatus = party ? config.AllowPublicPresetChannels ? "Practice: shared chat (per-rule channels)" : "Practice: Party (native /p requests)" : partyRequested ? "Practice: Echo fallback (party or native output unavailable)" : "Practice: Echo";
        if (groupSolver.Fault != null) outbox.Clear();
        else if (party) outbox.Enqueue(partyCalls, separators);
        else
        {
            outbox.Clear();
            if (separators && groupCalls.Count > 0) Echo(EchoCalloutFormatter.Separator, Latest.TimeSeconds);
        }
        if (party && groupSolver.Fault == null && GameCommandBridge.CanSendParty && outbox.Take(Latest.TimeSeconds) is { } message)
        {
            try
            {
                if (!config.AllowsUmadCall(message.Key.Length == 0 ? "separator" : message.Key, practice: true) || !presets.StillEnabled(1363, message)) { outbox.Clear(); return; }
                if (PresetOutputPolicy.UseParty(message.Output, true, config.AllowPublicPresetChannels) && GameCommandBridge.Send(PresetOutputPolicy.ChatCommand(message.Output, message.Text))) Record(message.Text, message.ObservedAtSeconds, PresetOutputPolicy.ChannelLabel(message.Output));
                else { Fallback(message, Latest.TimeSeconds); OutputStatus = "Practice: shared chat not dispatched; local Echo used"; }
            }
            catch (InvalidOperationException ex)
            {
                config.NativeCommands = false; Services.PluginInterface.SavePluginConfig(config);
                Services.Log.Error(ex, "Practice party output disabled after native dispatch failed.");
                Fallback(message, Latest.TimeSeconds);
                OutputStatus = "Practice: native shared chat failed; Echo used; see /xllog";
            }
        }
    }

    private void Fallback(QueuedRaidMessage current, double now)
    {
        foreach (var message in new[] { current }.Concat(outbox.DrainValid(now)))
            if (config.AllowsUmadCall(message.Key.Length == 0 ? "separator" : message.Key, practice: true)) Echo(message.Text, message.ObservedAtSeconds);
    }

    private void Echo(string text, double observed)
    {
        Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = new SeStringBuilder().AddText(text).Build() });
        Record(text, observed, "Echo");
    }

    private void Record(string text, double observed, string destination)
    {
        var requestedAt = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - origin;
        if (callouts.Count < 4096) callouts.Add(new(observed, requestedAt, text, destination));
        History.Add(text);
        if (History.Count > 150) History.RemoveAt(0);
    }

    internal void StopAndSave()
    {
        if (Busy) return;
        Active = false; startRequested = false;
        outbox.Clear();
        markers?.Dispose(); markers = null;
        if (frames.Count == 0) { FileStatus = "No frames to save"; return; }
        var recording = new CombatRecording
        {
            StartedUtc = started,
            Frames = frames.ToArray(),
            Truncated = truncated,
            IsSupport = role == PlayerRole.Support,
            Callouts = callouts.ToArray(),
            PresetId = presets.ActiveForTerritory(1363)?.Id ?? "",
            PresetSnapshotJson = presets.ActiveForTerritory(1363) is { } profile ? PresetCodec.Export(profile) : ""
        };
        saving = Task.Run(() =>
        {
            recording.Validate();
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory, $"AnoMech-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(stream, recording);
            return path;
        });
        FileStatus = "Saving recording...";
    }

    internal void ReplayLast()
    {
        if (Active || Busy || lastFile == null) return;
        var path = lastFile;
        var selected = presets.ActiveForTerritory(1363);
        var profile = selected == null ? null : presets.DraftCopy(selected);
        var separate = config.SeparateCallouts;
        replay = Task.Run(() =>
        {
            if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new InvalidDataException("Recording exceeds the 64 MiB replay limit.");
            using var stream = File.OpenRead(path);
            var recording = JsonSerializer.Deserialize<CombatRecording>(stream) ?? throw new InvalidDataException("Empty recording.");
            recording.Validate();
            var observer = new AnoMechObserver(recording.IsSupport ? PlayerRole.Support : PlayerRole.Dps);
            var replaySolver = new RaidCalloutSolver();
            var inspector = new TimelineCollector();
            var custom = new CustomTimelineEngine();
            var lines = new List<string>(); var raw = new List<string>();
            foreach (var frame in recording.Frames)
            {
                var observations = observer.Observe(frame);
                raw.AddRange(observations.Select(s => $"{frame.TimeSeconds:F3}s {s}"));
                var batch = PresetCalloutProjection.Apply(profile, replaySolver.Observe(frame));
                var events = inspector.Observe(frame with { InCombat = true });
                var now = frame.TimeSeconds - inspector.OriginSeconds;
                if (CustomTimelineLifecycle.NeedsPracticeRestart(true, custom.PhaseAnchored, events)) custom.Reset();
                var extra = profile == null ? [] : custom.Evaluate(profile, events, now, inspector.PullClockKnown);
                if (recording.DetailedEcho) lines.AddRange(observations);
                else if (batch.Count > 0)
                {
                    lines.AddRange(batch.Select(c => $"{now:F3}s {c.Text}"));
                    if (separate) lines.Add(EchoCalloutFormatter.Separator);
                }
                lines.AddRange(extra.Select(c => $"{now:F3}s {(c.Expected ? "[expected] " : "")}{c.Text}"));
            }
            return (observer, lines.ToArray(), raw.ToArray());
        });
        FileStatus = "Replaying stored client observations...";
    }

    private void CompleteWork()
    {
        if (saving is { IsCompleted: true })
        {
            try { lastFile = saving.GetAwaiter().GetResult(); FileStatus = "Saved: " + lastFile; }
            catch (Exception ex) { FileStatus = "Save failed: " + ex.Message; Services.Log.Error(ex, "Recording save failed."); }
            saving = null;
        }
        if (replay is { IsCompleted: true })
        {
            try
            {
                var result = replay.GetAwaiter().GetResult();
                Observer = result.Observer; ShowReplay = true;
                History.Clear(); History.AddRange(result.Lines.TakeLast(150).Select(s => "[REPLAY] " + s));
                RawHistory.Clear(); RawHistory.AddRange(result.Raw.TakeLast(150));
                FileStatus = $"Replay complete: {result.Lines.Length} transcript entries using the selected preset. Replay never sends chat or marks.";
            }
            catch (Exception ex) { FileStatus = "Replay failed: " + ex.Message; Services.Log.Error(ex, "Recording replay failed."); }
            replay = null;
        }
    }

    internal void HideReplay() => ShowReplay = false;

    /// <summary>Stops capture and disposes the read-only native hook. In-flight file saves own immutable snapshots.</summary>
    public void Dispose()
    {
        if (Active) StopAndSave();
        Active = false; startRequested = false; outbox.Clear();
        markers?.Dispose(); markers = null;
    }
}
