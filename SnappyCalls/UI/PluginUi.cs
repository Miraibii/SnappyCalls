using System.Numerics;
using Dalamud.Bindings.ImGui;
using SnappyCalls.Core;
using SnappyCalls.Live;
using SnappyCalls.Core.Presets;
using Dalamud.Interface.Utility;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI;

internal sealed partial class PluginUi(Configuration config, LiveController live, Action save, Action reset)
{
    private readonly EncounterState simulation = new();
    private bool simulator;
    private bool showRawTrace;
    private readonly PresetEditorUi presetEditor = new(live.Presets, live.OutputOptionsChanged);
    private readonly TimelineUi timelineUi = new();
    internal bool Open = true;
    internal bool InCombat { get; set; }

    internal bool Simulate(Trigger trigger)
    {
        if (InCombat || !simulator) return false;
        return simulation.Apply(trigger);
    }

    internal void Draw()
    {
        if (InCombat || live.PracticeActive) simulator = false;
        if (!Open) wasOpen = false;
        if (Open)
        {
            DrawWorkspace();
        }
        if (!config.ShowPanels) return;
        var state = simulator ? simulation : live.DisplayState;
        DrawPanel("First Set", state.SetLines(0, config.Role), new(30, 240), simulator);
        DrawPanel("Second Set", state.SetLines(1, config.Role), new(350, 240), simulator);
        DrawPanel("Kefka", state.KefkaLines(), new(670, 240), simulator);
    }

    private void DrawPresets()
    {
        if (live.AnoMech.Active) UiKit.Note("Pause callouts on Home to save preset changes while an AnoMech scene stays open.");
        presetEditor.Draw(InCombat || live.PracticeActive, live.Timeline.CurrentTerritory, live.Timeline.ObservedTerritoryName);
    }

    private void DrawTimeline()
    {
        var inspector = config.TimelineEnabled;
        if (UiKit.Toggle("Enable live inspector and custom event/timeline rules", ref inspector))
        { config.TimelineEnabled = inspector; live.OutputOptionsChanged(); save(); }
        ImGui.TextWrapped(live.Timeline.Status);
        if (live.Timeline.Issue != null) ImGui.TextWrapped(live.Timeline.Issue);
        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Recording tools & silent preview"))
        {
            if (UiKit.Button("Copy observed events JSON"))
                ImGui.SetClipboardText(System.Text.Json.JsonSerializer.Serialize(new
                {
                    Version = 1,
                    Kind = "ObservedTimelineNotPreset",
                    Territory = live.Timeline.CurrentTerritory,
                    CustomOutputRequests = live.Timeline.OutputHistory.ToArray(),
                    Events = live.Timeline.History.Select(e => new { e.TimeSincePull, e.TimeSincePhase, e.PhaseId, Kind = e.Kind.ToString(), e.Id, HexId = $"0x{e.Id:X}", e.Name, e.SourceBaseId, e.SourceEntityId, e.Param, e.CastDuration, e.Occurrence, e.ObservedLate, e.RawOnly, e.CallId, e.SetNumber }),
                }));
            if (UiKit.Button("Replay active preset against observed history (silent)")) live.Timeline.PreviewSelected();
            ImGui.TextWrapped(live.Timeline.PreviewStatus);
            if (live.Timeline.PreviewLines.Length > 0 && ImGui.CollapsingHeader("Silent preset replay results"))
                foreach (var line in live.Timeline.PreviewLines.TakeLast(150)) ImGui.TextWrapped(line);
        }
        timelineUi.Draw(live.Timeline.History, live.Timeline.Upcoming, row =>
        {
            presetEditor.OpenEvent(row, live.Timeline.CurrentTerritory, live.Timeline.ObservedTerritoryName);
            Navigate(WorkspacePage.Presets);
        });
        if (ImGui.CollapsingHeader("Custom output request history"))
            foreach (var line in live.Timeline.OutputHistory.TakeLast(8)) ImGui.TextWrapped(line);
    }

    private void DrawPersonalSettings()
    {
        var support = config.IsSupport;
        ImGui.BeginDisabled(InCombat || live.PracticeActive);
        if (UiKit.Toggle("Support (A stack / D spread); otherwise DPS (C / B)", ref support))
        { config.IsSupport = support; simulation.Reset(); reset(); save(); }
        ImGui.EndDisabled();
        var panels = config.ShowPanels;
        if (UiKit.Toggle("Show movable panels", ref panels)) { config.ShowPanels = panels; save(); }
        ImGui.TextWrapped("Drag panel title bars to move them. Positions are saved by ImGui. Closing this window keeps the panels visible.");
        ImGui.BeginDisabled(InCombat || live.PracticeActive);
        if (UiKit.Button("Reset live state")) reset();
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (UiKit.Button("Bring panels on screen")) resetPositions = true;
    }

    private void DrawOutputSettings()
    {
        var chat = config.ChatEnabled;
        if (UiKit.Toggle("Enable callouts (local /echo by default)", ref chat)) { config.ChatEnabled = chat; save(); }
        var native = config.NativeCommands;
        if (UiKit.Toggle("Enable native game command bridge", ref native)) { config.NativeCommands = native; save(); }
        ImGui.TextWrapped("The public Dalamud API supports local chat printing. Real /p and /mk dispatch uses the ClientStructs shell bridge. Delivery must be tested in game.");
        ImGui.TextWrapped("Practice uses its own output selection and never marks players.");
        ImGui.BeginDisabled(!config.NativeCommands);
        var party = config.PartyChat;
        if (UiKit.Toggle("Send to /p instead of local echo", ref party)) { config.PartyChat = party; save(); }
        var mark = config.SelfMarking;
        if (UiKit.Toggle("Self marking on spread (/mk, local player only)", ref mark)) { config.SelfMarking = mark; save(); }
        ImGui.EndDisabled();
    }

    private void DrawEncounterIds()
    {
        ImGui.TextWrapped("Edit the decimal IDs in this JSON file, then reload outside combat:");
        ImGui.TextWrapped(live.Profiles.Path);
        if (UiKit.Button("Copy profile path")) ImGui.SetClipboardText(live.Profiles.Path);
        ImGui.BeginDisabled(InCombat);
        if (UiKit.Button("Reload and validate IDs")) live.Reload();
        ImGui.EndDisabled();
        ImGui.TextWrapped("Empty or ambiguous IDs block live detection. The last-cue IDs must distinguish the real/fake cue for each final Kefka mechanic; a generic repeated cast ID is insufficient.");
        foreach (var error in live.Profiles.Errors) ImGui.BulletText(error);
    }

    private void DrawPractice()
    {
        var diagnostics = live.Diagnostics;
        UiKit.Note("Optional P4 recording. Automatic callouts already work without recording. Start capture before the exercise, then Stop + Save.");
        if (ImGui.CollapsingHeader("Practice instructions and coverage"))
        {
            ImGui.TextWrapped("1. Update AnoMech to 0.5.3.0 or newer (profile source: 0.5.3.0). Go to an inn and open AnoMech.");
            ImGui.TextWrapped("2. Press Start below BEFORE starting Dancing Mad > P4 > Kefka Says. No EncounterIds.json setup is required for this test.");
            ImGui.TextWrapped("3. Qualifying hints produce early callouts through the selected route. These are stored answers for later mechanics, not instructions to move immediately. Press Stop + Save afterwards.");
            ImGui.TextWrapped("Normal chat sends only the six group instructions, using Ice for Blizzard. No delayed reminders, personal debuffs, charge or mystery callouts. Section separators are configured on Home.");
            ImGui.TextWrapped("Raw observations are available in the trace below and are not sent to chat.");
        }
        ImGui.BeginDisabled(diagnostics.Active || diagnostics.PendingStart || diagnostics.Busy || live.LimitCut.Active || live.LimitCut.PendingStart || live.LimitCut.Busy);
        if (UiKit.Radio("Practice Echo (only you)", !config.AnoMechPartyChat)) { config.AnoMechPartyChat = false; save(); }
        ImGui.SameLine();
        if (UiKit.Radio("Practice shared chat (Party default)", config.AnoMechPartyChat)) { config.AnoMechPartyChat = true; config.NativeCommands = true; save(); }
        ImGui.TextWrapped("Shared output uses Party by default; permitted preset Yell/Shout rules use their selected channels. Select this before Start; leave it off for local-only practice. Shared requests are spaced by at least 1.1 seconds.");
        if (UiKit.Button("Start P4 recording")) { simulator = false; live.StartAnoTest(); }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!diagnostics.Active || diagnostics.Busy);
        if (UiKit.Button("Stop + Save")) live.StopAnoTest();
        ImGui.EndDisabled();
        ImGui.BeginDisabled(InCombat || diagnostics.Active || diagnostics.Busy || live.LimitCut.Active || live.LimitCut.PendingStart || live.LimitCut.Busy);
        if (UiKit.Button("Replay last saved recording")) live.ReplayAnoTest();
        ImGui.SameLine();
        if (UiKit.Button("Leave replay view")) live.LeaveReplay();
        ImGui.EndDisabled();
        ImGui.TextWrapped($"Captured frames: {diagnostics.FrameCount} (maximum 12000)");
        ImGui.TextWrapped(diagnostics.FileStatus);
        ImGui.TextWrapped(diagnostics.OutputStatus);
        if (ImGui.CollapsingHeader("Legacy recordings location"))
            ImGui.TextWrapped(LegacyDataMigration.LegacyRecordingsDirectory(Services.PluginInterface.GetPluginConfigDirectory()));
        if (UiKit.Button("Copy recordings folder")) ImGui.SetClipboardText(diagnostics.DirectoryPath);
        if (diagnostics.HookError != null) ImGui.TextWrapped("Headmarker observer error: " + diagnostics.HookError);
        if (ImGui.CollapsingHeader("Latest raw snapshot") && diagnostics.Latest is { } frame)
        {
            ImGui.TextWrapped($"Client snapshot: territory {frame.Territory}; combat {frame.InCombat}; actors {frame.Actors.Length}; local statuses {frame.LocalStatuses.Length}");
            foreach (var actor in frame.Actors.Where(a => a.ActionId != 0).Take(6))
                ImGui.TextUnformatted($"BaseId {actor.BaseId}: cast {actor.ActionId}, {actor.ElapsedSeconds:F1}/{actor.TotalSeconds:F1}s");
            foreach (var status in frame.LocalStatuses.Where(s => AnoMechP4Ids.Debuff(s.StatusId).HasValue).Take(6))
                ImGui.TextUnformatted($"Status {status.StatusId}: {status.RemainingSeconds:F1}s, param {status.Param}");
        }
        ImGui.Separator();
        UiKit.Toggle("Show raw observation trace here", ref showRawTrace);
        if (ImGui.BeginChild("EchoHistory", new Vector2(0, 170)))
            foreach (var line in showRawTrace ? diagnostics.RawHistory : diagnostics.History) ImGui.TextWrapped(line);
        ImGui.EndChild();
    }

    private void DrawSimulator()
    {
        ImGui.BeginDisabled(InCombat || live.PracticeActive);
        if (UiKit.Toggle("Enable isolated simulator", ref simulator)) simulation.Reset();
        if (UiKit.Button("Reset simulator")) simulation.Reset();
        ImGui.TextWrapped("Manual triggers only work here, or via /snappycalls sim <trigger>, while the simulator is enabled outside combat.");
        ImGui.BeginDisabled(!simulator);
        foreach (var trigger in Enum.GetValues<Trigger>())
        {
            if (UiKit.Button(trigger.ToString())) Simulate(trigger);
            if ((int)trigger % 2 == 0) ImGui.SameLine();
        }
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.Separator();
        ImGui.TextUnformatted("Recent accepted live inputs:");
        foreach (var observation in live.Observations) ImGui.TextUnformatted(observation);
    }

    private bool resetPositions;
    private int panelsDrawn;

    private void DrawPanel(string name, List<Resolution> lines, Vector2 position, bool simulated)
    {
        Themes.Select(config.UiTheme);
        using var chrome = Styling.PushChrome(new Vector2(12, 10));
        using var body = Fonts.PushBody();
        ImGui.SetNextWindowPos(position, resetPositions ? ImGuiCond.Always : ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new Vector2(300, 180), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowBgAlpha(0.85f);
        if (ImGui.Begin($"{name}###SnappyCalls.{name}", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove))
        {
            var headerPos = ImGui.GetCursorScreenPos();
            var headerSize = new Vector2(ImGui.GetContentRegionAvail().X, 26 * ImGuiHelpers.GlobalScale);
            ImGui.InvisibleButton("##panel-drag", headerSize);
            TextDraw.At(name, headerPos + new Vector2(0, 3 * ImGuiHelpers.GlobalScale), Styling.AccentGlow);
            if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                ImGui.SetWindowPos(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta);
            if (simulated) ImGui.TextColored(Styling.AccentRose, "SIMULATOR");
            else ImGui.TextWrapped(live.Status);
            ImGui.Separator();
            if (lines.Count == 0) ImGui.TextDisabled("Waiting for mechanic data");
            foreach (var line in lines)
            {
                var color = line.Key == "fault" ? Styling.AccentRose
                    : line.Spread ? Styling.AccentGlow : Styling.TextStrong;
                ImGui.PushStyleColor(ImGuiCol.Text, color);
                ImGui.TextWrapped(line.Text);
                ImGui.PopStyleColor();
            }
        }
        ImGui.End();
        if (++panelsDrawn == 3) { panelsDrawn = 0; resetPositions = false; }
    }
}
