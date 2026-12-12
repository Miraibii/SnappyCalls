using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;
using SnappyCalls.UI.Atelier;
using SnappyCalls.UI.Atelier.Components;

namespace SnappyCalls.UI;

internal sealed partial class PluginUi
{
    private void DrawOverview()
    {
        var s = ImGuiHelpers.GlobalScale;
        var gap = 12 * s;
        var width = (ImGui.GetContentRegionAvail().X - gap * 2) / 3;
        StatTile.Draw("LIVE CALLOUTS", config.LiveEnabled ? "Enabled" : "Paused", null, Styling.AccentMint, width);
        ImGui.SameLine(0, gap);
        StatTile.Draw("LIVE OUTPUT", config.UmadPartyChat == config.UltimatePartyChat ? config.UmadPartyChat ? "Party /p" : "Private Echo" : "Mixed routes", null, Styling.AccentGlow, width);
        ImGui.SameLine(0, gap);
        var enabled = (config.EnableRealUmad ? 1 : 0) + config.EnabledUltimatePacks.Count + config.EnabledCustomFights.Count;
        StatTile.Draw("ENCOUNTERS", enabled + " enabled", null, Styling.AccentBlue, width);
        ImGui.Dummy(new Vector2(1, 16 * s));
        UiKit.Card("quick-controls", "Callout controls", () =>
        {
            var master = config.LiveEnabled;
            if (UiKit.Toggle("Enable live callouts", ref master))
            { config.LiveEnabled = master; live.OutputOptionsChanged(); save(); }
            ImGui.Spacing();
            ImGui.BeginDisabled(live.TestMode);
            if (PillButton.Draw("##echo-route", "Private Echo", Styling.AccentGlow,
                    !config.UmadPartyChat && !config.UltimatePartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(false);
            ImGui.SameLine();
            if (PillButton.Draw("##party-route", "Party chat /p", Styling.AccentGlow,
                    config.UmadPartyChat && config.UltimatePartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(true);
            ImGui.EndDisabled();
            UiKit.Note(live.TestMode ? "Practice uses the separate output choice under Practice & Replay." : "Party messages are sent from your character. Echo is visible only to you.");
            var publicChannels = config.AllowPublicPresetChannels;
            if (UiKit.Toggle("Allow preset Yell / Shout channels", ref publicChannels))
            { config.AllowPublicPresetChannels = publicChannels; live.OutputOptionsChanged(); save(); }
            if (publicChannels) UiKit.Note("Explicit Yell/Shout rules use public chat when shared output is selected. Private Echo overrides all channels.");
            var separator = config.SeparateCallouts;
            if (UiKit.Toggle("Separate mechanic sections with --------------", ref separator))
            { config.SeparateCallouts = separator; live.OutputOptionsChanged(); save(); }
        });
        UiKit.Card("current-state", "Current encounter", () =>
        {
            ImGui.TextWrapped(live.Status);
            if (live.TestMode) ImGui.TextWrapped(live.Diagnostics.OutputStatus);
            else if (live.Real.OutputIssue != null) UiKit.Note(live.Real.OutputIssue, true);
            if (enabled == 0) UiKit.Note("No encounters enabled. Open Encounters and select a fight.", true);
            if (UiKit.Button("Choose encounters")) Navigate(WorkspacePage.Encounters);
            ImGui.SameLine();
            if (UiKit.Button("Edit callouts")) Navigate(WorkspacePage.Presets);
            ImGui.SameLine();
            if (UiKit.Button("Test in AnoMech")) Navigate(WorkspacePage.Practice);
        });
        UiKit.Card("recent-output", "Recent callouts", () =>
        {
            var history = (live.TestMode ? live.Diagnostics.History : live.Ultimates.OwnsDuty ? live.Ultimates.History : live.Real.History).TakeLast(6).ToArray();
            if (history.Length == 0) ImGui.TextDisabled("No callouts in this session yet.");
            foreach (var line in history) ImGui.TextWrapped(line);
        });
        if (ImGui.CollapsingHeader("Display and optional panels"))
        {
            DrawAppearance(); DrawPersonalSettings();
        }
        if (config.ImportedLegacyConfiguration) UiKit.Note("Settings were imported from SnazzyReworked. Keep the old plugin disabled.");
    }

    private void SetLiveRoute(bool party)
    {
        config.UltimatePartyChat = config.UmadPartyChat = party;
        if (party) config.NativeCommands = true;
        live.OutputOptionsChanged(); save();
    }

    private void DrawEncounterLibrary()
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##encounter-search", "Find a fight…", ref encounterSearch, 100);
        ImGui.Spacing();
        var labels = new[] { "Ultimate", "Extreme Trial", "Savage" };
        UiKit.Segments("EncounterCategories", labels, ref encounterCategory);
        DrawCategory((FightCategory)encounterCategory);
    }

    private void DrawCategory(FightCategory category)
    {
        ImGui.Spacing();
        var count = 0;
        if (category == FightCategory.Ultimate)
            foreach (var fight in UltimateCatalog.Encounters)
            {
                if (!fight.Name.Contains(encounterSearch, StringComparison.OrdinalIgnoreCase) && !fight.Id.Contains(encounterSearch, StringComparison.OrdinalIgnoreCase)) continue;
                count++;
                UiKit.Card("fight-" + fight.Id, fight.Name, () =>
                {
                    var enabled = fight.Id == "umad" ? config.EnableRealUmad : config.EnabledUltimatePacks.Contains(fight.Id);
                    ImGui.BeginDisabled(InCombat || live.TestMode);
                    if (UiKit.Toggle("Enable this encounter##" + fight.Id, ref enabled))
                    {
                        if (fight.Id == "umad") config.EnableRealUmad = enabled;
                        else if (enabled) config.EnabledUltimatePacks.Add(fight.Id);
                        else config.EnabledUltimatePacks.Remove(fight.Id);
                        live.OutputOptionsChanged(); reset(); save();
                    }
                    ImGui.EndDisabled();
                    UiKit.Note(fight.CoverageDescription);
                    if (ImGui.CollapsingHeader("Phases and callouts##" + fight.Id))
                    {
                        foreach (var phase in fight.Phases)
                        {
                            var key = fight.Id + "/" + phase.Id;
                            var phaseEnabled = !config.DisabledPhases.Contains(key);
                            if (UiKit.Toggle(phase.Name + "##" + key, ref phaseEnabled))
                            { if (phaseEnabled) config.DisabledPhases.Remove(key); else config.DisabledPhases.Add(key); live.OutputOptionsChanged(); save(); }
                            ImGui.Indent();
                            foreach (var call in fight.Calls.Where(c => c.PhaseId == phase.Id))
                            {
                                var callKey = fight.Id + "/" + call.Id;
                                var callEnabled = !config.DisabledCallouts.Contains(callKey);
                                if (UiKit.Toggle(call.Text + "##" + callKey, ref callEnabled))
                                { if (callEnabled) config.DisabledCallouts.Remove(callKey); else config.DisabledCallouts.Add(callKey); live.OutputOptionsChanged(); save(); }
                                if (ImGui.IsItemHovered()) ImGui.SetTooltip("Source-reviewed rule; in-game validation pending.\n" + call.SourceUrl);
                            }
                            ImGui.Unindent();
                        }
                    }
                    if (UiKit.Button("Open presets##" + fight.Id))
                    { presetEditor.OpenFight(fight.Id); Navigate(WorkspacePage.Presets); }
                    if (fight.Id == "uwu" && ImGui.CollapsingHeader("Coverage note##uwu"))
                        ImGui.TextWrapped("Titan gaol assignments are not included. This pack contains basic cast calls only.");
                });
            }
        var custom = live.Presets.All.Where(p => p.Category == category && UltimateCatalog.ForTerritory(p.TerritoryId) == null)
            .GroupBy(p => p.TerritoryId);
        foreach (var group in custom)
        {
            var preset = live.Presets.ActiveForTerritory(group.Key) ?? group.First();
            if (!preset.FightName.Contains(encounterSearch, StringComparison.OrdinalIgnoreCase)) continue;
            count++;
            UiKit.Card("custom-fight-" + group.Key, preset.FightName, () =>
            {
                var enabled = config.EnabledCustomFights.Contains(group.Key);
                ImGui.BeginDisabled(InCombat || live.TestMode);
                if (UiKit.Toggle("Enable this encounter##" + group.Key, ref enabled))
                { if (enabled) config.EnabledCustomFights.Add(group.Key); else config.EnabledCustomFights.Remove(group.Key); live.OutputOptionsChanged(); save(); }
                ImGui.EndDisabled();
                ImGui.TextWrapped("Active preset: " + preset.Name);
                ImGui.TextDisabled($"Territory {group.Key} · {group.Count()} preset(s) · custom rules");
                if (UiKit.Button("Open presets##custom-" + group.Key)) { presetEditor.OpenFight(preset.EncounterId); Navigate(WorkspacePage.Presets); }
            });
        }
        if (count == 0) UiKit.Note(encounterSearch.Length > 0 ? "No fights match your search." : "No fights here yet. Create a fight or import a preset in Presets.");
        if (category != FightCategory.Ultimate && UiKit.Button("Create or import a fight"))
        { presetEditor.OpenCategory(category); Navigate(WorkspacePage.Presets); }
        if (InCombat || live.TestMode) UiKit.Note("Encounter activation is locked during combat or practice. Phase and individual callout switches remain available.");
    }

    private void DrawTimelinePage()
    {
        DrawTimeline();
    }

    private void DrawPracticePage()
    {
        UiKit.Segments("PracticeSections", ["P4 AnoMech", "P3 Limit Cut", "Simulator", "Diagnostics"], ref practiceSection);
        switch (practiceSection)
        {
            case 0: DrawPractice(); break;
            case 1: DrawLimitCutTest(); break;
            case 2: DrawSimulator(); break;
            case 3: DrawAdvancedTools(); break;
        }
    }

    private void DrawAdvancedTools()
    {
        UiKit.Note("Diagnostic tools. Live output is configured on Overview.");
        if (ImGui.CollapsingHeader("UMAD observer status"))
        {
            ImGui.TextWrapped(live.Real.Status);
            if (live.Real.CalibrationIssue != null) UiKit.Note(live.Real.CalibrationIssue, true);
            if (live.Real.OutputIssue != null) UiKit.Note(live.Real.OutputIssue, true);
            if (live.Real.LastRecording != null) ImGui.TextWrapped("Last recording: " + live.Real.LastRecording);
            ImGui.BeginDisabled(InCombat || live.TestMode);
            if (UiKit.Button("Send Party test message")) { config.NativeCommands = true; save(); live.Real.RequestPartyTest(); }
            ImGui.EndDisabled();
        }
        if (ImGui.CollapsingHeader("Legacy output and self-marking")) DrawOutputSettings();
        if (ImGui.CollapsingHeader("Legacy encounter ID profile")) DrawEncounterIds();
    }

    private void DrawAppearance()
    {
        UiKit.Card("midnight-appearance", "Midnight", () =>
        {
            UiKit.Note("Deep blue-violet surfaces with lavender accents and a soft purple shimmer.");
        });
        var reduced = config.ReduceUiMotion;
        if (UiKit.Toggle("Reduce UI motion", ref reduced)) { config.ReduceUiMotion = reduced; save(); }
        var compact = config.CompactNavigation;
        if (UiKit.Toggle("Compact icon navigation", ref compact)) { config.CompactNavigation = compact; save(); }
        UiKit.Note("Drag the header to move the window. Resize with an edge or the bottom-right corner. Double-click the header to minimize.");
        if (UiKit.Button("Center window"))
        {
            var view = ImGui.GetMainViewport();
            nextPosition = view.WorkPos + Vector2.Max(Vector2.Zero, (view.WorkSize - ImGui.GetWindowSize()) / 2);
        }
    }

    private void DrawHelp()
    {
        UiKit.Card("help-start", "Start with the six UMAD P4 calls", () =>
        {
            ImGui.TextWrapped("1. Overview: enable live callouts and select Private Echo.");
            ImGui.TextWrapped("2. Encounters → Ultimate: enable UMAD. The built-in preset keeps the six original calls.");
            ImGui.TextWrapped("3. Practice & Replay → P4 AnoMech: choose Echo, Start, then start AnoMech's Kefka Says exercise.");
            ImGui.TextWrapped("4. Stop + Save after the exercise. Review the recording and timeline before choosing Party output.");
            ImGui.TextWrapped("5. Real UMAD: enable before a fresh pull from P1. A new pull resets encounter state automatically.");
        });
        UiKit.Card("help-presets", "Make your own callouts", () =>
        {
            ImGui.TextWrapped("Presets: choose a fight, clone a built-in preset, then select a callout on the left. Edit its text on the right, Save, and activate it for the fight.");
            ImGui.TextWrapped("Resolved answers rename existing solver calls. Cast, status and time rules add extra instructions. A phase needs a matching start cast to establish its clock.");
            ImGui.TextWrapped("Live Timeline: select an observed event to inspect its IDs or open a draft rule. Silent replay never sends chat. Expected entries come from presets; they do not predict random mechanics.");
        });
        UiKit.Card("help-limits", "Coverage and chat", () =>
        {
            ImGui.TextWrapped("UMAD covers P4. Other built-in Ultimate packs cover their listed basic casts. Extreme Trial and Savage are lists for your own created or imported presets.");
            ImGui.TextWrapped("Live Party and AnoMech Party have separate choices. Both need an actual party. A send request is not a server delivery acknowledgement. Echo remains private even when an imported rule asks for Party.");
            ImGui.TextWrapped("Polling can miss hidden or instantaneous events. Real-duty behavior and UI layout require in-game checks; automated replays cannot guarantee every live call.");
        });
    }
}
