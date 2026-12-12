using System.Numerics;
using Dalamud.Bindings.ImGui;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI;

internal sealed partial class PluginUi
{
    private void DrawLimitCutTest()
    {
        var test = live.LimitCut;
        UiKit.Card("lc-instructions", "P3 Limit Cut · DN/Zenith · Echo test", () =>
        {
            UiKit.Note("1. Leave combat and stop any P4 capture. Enable the master switch on Overview.");
            UiKit.Note("2. Start LC capture below BEFORE starting AnoMech > Dancing Mad > P3 > Limit Cut. Keep all eight simulated players (Solo off), bot AI enabled, God mode on and Auto-restart off.");
            UiKit.Note("3. When the number markers appear, compare 1..8 -> targets with AnoMech. Stop + Save after one exercise. Start a new capture before another exercise.");
            ImGui.TextWrapped("A=N, B=E, C=S, D=W. Numbers 1=NW, 2=NE, 3=SE, 4=SW. C4 means between C and 4.");
            UiKit.Note("This explicit test reads clone placements and marker events. It sends Echo only, even when Overview or presets select public chat. It does not enable automatic real-fight LC callouts.");
        });
        if (!config.LiveEnabled) UiKit.Note("Enable live callouts on Overview to arm a test.", true);
        else if (InCombat) UiKit.Note("Start is locked during combat. Leave the current exercise or fight, then arm a fresh capture.");
        else if (live.Diagnostics.Active || live.Diagnostics.PendingStart) UiKit.Note("Stop the P4 capture before starting LC.");
        ImGui.BeginDisabled(InCombat || !config.LiveEnabled || test.Active || test.PendingStart || test.Busy || live.Diagnostics.Active || live.Diagnostics.PendingStart || live.Diagnostics.Busy);
        if (UiKit.Button("Start LC Echo capture")) { simulator = false; live.StartLimitCutTest(); }
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!test.Active && !test.PendingStart);
        if (UiKit.Button("Stop LC + Save")) live.StopLimitCutTest();
        ImGui.EndDisabled();
        ImGui.BeginDisabled(InCombat || test.Active || test.PendingStart || test.Busy || test.LastFile == null || live.Diagnostics.Active || live.Diagnostics.PendingStart || live.Diagnostics.Busy);
        if (UiKit.Button("Replay last LC capture (silent)")) live.ReplayLimitCut();
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!test.IsReplay || test.Busy);
        if (UiKit.Button("Leave LC replay")) live.LeaveReplay();
        ImGui.EndDisabled();
        ImGui.TextWrapped(test.Status);
        ImGui.TextWrapped(test.ObservationSummary);
        if (test.HookIssue != null) UiKit.Note(test.HookIssue, true);
        ImGui.TextWrapped(test.FileStatus);
        ImGui.TextDisabled($"LC frames: {test.FrameCount}/2400 · one exercise per capture");
        if (test.LastFile != null && UiKit.Button("Copy LC recording path")) ImGui.SetClipboardText(test.LastFile);
        UiKit.Card("lc-targets", "Observed targets", () =>
        {
            if (test.Assignments.Length == 0) ImGui.TextDisabled("Waiting for three consecutive clone placements and all eight number markers.");
            foreach (var target in test.Assignments)
            {
                ImGui.TextColored(test.LocalNumber == target.Number ? Styling.AccentGlow : Styling.TextStrong,
                    $"{target.Number} -> {target.WaymarkPair}" + (test.LocalNumber == target.Number ? "  (you)" : ""));
            }
        });
        if (ImGui.BeginChild("lc-history", new Vector2(0, 170)))
            foreach (var line in test.History) ImGui.TextWrapped(line);
        ImGui.EndChild();
    }
}
