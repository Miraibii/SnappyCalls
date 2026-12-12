using System.Diagnostics;
using System.Text.Json;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text;
using SnappyCalls.Core;

namespace SnappyCalls.Live;

// Explicit one-exercise Echo test. No native command bridge or Party destination is exposed.
internal sealed class LimitCutTestSession(Configuration config) : IDisposable
{
    private readonly List<LimitCutFrame> frames = [];
    private readonly List<RecordedCallout> requests = [];
    private HeadmarkerObserver? markers;
    private LimitCutObserver observer = new();
    private Task<string>? saving;
    private Task<string[]>? replay;
    private double origin;
    private double nextRead;
    private long estimatedBytes;
    private bool truncated;
    private DateTimeOffset started;
    internal bool Active { get; private set; }
    internal bool PendingStart { get; private set; }
    internal bool IsReplay => ReplayView || replay != null;
    internal bool ReplayView { get; private set; }
    internal bool Busy => saving != null || replay != null;
    internal string Status { get; private set; } = "Start capture BEFORE AnoMech > Dancing Mad > P3 > Limit Cut. One exercise per capture.";
    internal string FileStatus { get; private set; } = "No LC capture saved in this session";
    internal string? LastFile { get; private set; }
    internal List<string> History { get; } = [];
    internal LimitCutAssignment[] Assignments { get; private set; } = [];
    internal int? LocalNumber => observer.LocalNumber;
    internal int FrameCount => frames.Count;
    internal string? HookIssue => markers?.Error;
    internal string ObservationSummary { get; private set; } = "Waiting for observations";

    internal void Start()
    {
        if (Active || Busy || Services.Condition[ConditionFlag.InCombat]) return;
        PendingStart = true; ReplayView = false;
    }

    private void BeginCapture()
    {
        PendingStart = false;
        if (Services.Condition[ConditionFlag.InCombat]) { Status = "Arm capture outside combat before starting the exercise"; return; }
        frames.Clear(); requests.Clear(); History.Clear(); Assignments = []; ReplayView = false;
        observer = new(); estimatedBytes = 0; truncated = false;
        markers?.Dispose(); markers = new(); markers.Enable();
        origin = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; nextRead = origin;
        started = DateTimeOffset.UtcNow; Active = true;
        Status = "LC Echo capture armed. Now start AnoMech P3 Limit Cut with eight simulated players.";
        FileStatus = "Recording LC positions and markers in memory";
    }

    internal void Tick()
    {
        CompleteWork();
        if (PendingStart) BeginCapture();
        if (!Active) return;
        if (!Services.ClientState.IsLoggedIn) { StopAndSave(); return; }
        var clock = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (clock < nextRead) return;
        nextRead = clock + .05;
        var clones = new List<LimitCutClone>();
        var contexts = 0;
        foreach (var actor in Services.Objects)
        {
            if (actor is not IBattleChara battle) continue;
            if (actor.BaseId == UmadLimitCutIds.Boss && battle.StatusList.Any(s => s.StatusId == UmadLimitCutIds.ContextStatus && s.Param == UmadLimitCutIds.ContextParam)) contexts++;
            if (actor.BaseId != UmadLimitCutIds.Clone) continue;
            var position = actor.Position;
            clones.Add(new(actor.EntityId, actor.BaseId, position.X, position.Z));
        }
        var events = markers!.Drain().Select(m => m with { TimeSeconds = m.TimeSeconds - origin }).ToArray();
        var frame = new LimitCutFrame(clock - origin, contexts == 1, Services.Objects.LocalPlayer?.EntityId ?? 0, clones.Take(16).ToArray(), events, markers.Error == null && markers.Dropped == 0 && clones.Count <= 16 && contexts <= 1);
        ObservationSummary = $"P3 LC context matches: {contexts}; clone actors: {clones.Count}; retained marker count: {events.Length}";
        var estimate = 128L + frame.Clones.Length * 96L + frame.Markers.Length * 64L;
        if (frames.Count >= 2400 || estimatedBytes + estimate > 16 * 1024 * 1024)
        { truncated = true; Status = "LC capture limit reached; start a new capture"; StopAndSave(); return; }
        frames.Add(frame); estimatedBytes += estimate;
        if (markers.Error != null || markers.Dropped > 0)
        { Status = "LC marker observer unavailable or lost events. No LC calls; inspect /xllog and restart capture."; return; }
        var calls = observer.Observe(frame);
        Status = observer.Fault != null ? observer.Status : contexts > 1 ? "Several P3 boss contexts found; LC output suppressed" : contexts == 0 && !observer.Issued ? "Waiting for P3 Limit Cut boss aura; check the selected AnoMech scenario" : observer.Status;
        if (calls.Length == 0) return;
        Assignments = calls;
        foreach (var call in calls) Echo($"{call.Number} -> {call.WaymarkPair}", frame.TimeSeconds);
        if (config.SeparateCallouts) Echo(EchoCalloutFormatter.Separator, frame.TimeSeconds);
    }

    private void Echo(string text, double observed)
    {
        Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = text });
        requests.Add(new(observed, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency - origin, text));
        History.Add($"{observed:F3}s Echo: {text}");
    }

    internal void StopAndSave()
    {
        PendingStart = false;
        if (!Active) return;
        Active = false; markers?.Dispose(); markers = null;
        if (frames.Count == 0) { FileStatus = "No LC frames captured"; return; }
        var snapshot = new LimitCutRecording { StartedUtc = started, Frames = frames.ToArray(), EchoRequests = requests.ToArray(), Truncated = truncated };
        var directory = Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "Recordings");
        saving = Task.Run(() =>
        {
            snapshot.Validate(); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"LC-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(stream, snapshot); return path;
        });
        FileStatus = "Saving bounded LC capture...";
    }

    internal void ReplayLast()
    {
        if (Active || Busy || LastFile == null) return;
        var path = LastFile;
        replay = Task.Run(() =>
        {
            if (new FileInfo(path).Length > 32 * 1024 * 1024) throw new InvalidDataException("LC recording exceeds 32 MiB.");
            using var stream = File.OpenRead(path);
            var data = JsonSerializer.Deserialize<LimitCutRecording>(stream) ?? throw new InvalidDataException("Empty LC recording");
            data.Validate(); var solver = new LimitCutObserver(); var lines = new List<string>();
            foreach (var frame in data.Frames)
                foreach (var call in solver.Observe(frame)) lines.Add($"[REPLAY] {frame.TimeSeconds:F3}s {call.Number} -> {call.WaymarkPair}");
            lines.Add(solver.Status);
            return lines.ToArray();
        });
    }

    internal void HideReplay() => ReplayView = false;

    internal void CompleteWork()
    {
        if (saving is { IsCompleted: true })
        {
            try { LastFile = saving.GetAwaiter().GetResult(); FileStatus = "Saved: " + LastFile; }
            catch (Exception ex) { FileStatus = "LC save failed: " + ex.Message; Services.Log.Error(ex, "LC capture save failed"); }
            saving = null;
        }
        if (replay is { IsCompleted: true })
        {
            try { History.Clear(); History.AddRange(replay.GetAwaiter().GetResult()); ReplayView = true; Status = "LC replay complete. No chat was sent."; }
            catch (Exception ex) { FileStatus = "LC replay failed: " + ex.Message; Services.Log.Error(ex, "LC replay failed"); }
            replay = null;
        }
    }

    /// <summary>Stops explicit local-only capture and disposes its marker observer.</summary>
    public void Dispose() { StopAndSave(); markers?.Dispose(); markers = null; }
}
