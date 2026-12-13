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
        UiKit.Card("home-controls", "Callouts", () =>
        {
            var master = config.LiveEnabled;
            if (UiKit.Toggle("Enable callouts", ref master))
            { config.LiveEnabled = master; live.OutputOptionsChanged(); save(); }
            ImGui.Spacing();
            var sameRoute = config.UmadPartyChat == config.UltimatePartyChat && config.AnoMechPartyChat == config.UmadPartyChat;
            if (PillButton.Draw("##echo-route", "Only me · Echo", Styling.AccentGlow,
                sameRoute && !config.UmadPartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(false);
            ImGui.SameLine();
            if (PillButton.Draw("##party-route", "My party · /p", Styling.AccentGlow,
                sameRoute && config.UmadPartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(true);
            UiKit.Note("Applies to real fights and automatic AnoMech practice. Party requires an actual party.");
            if (!sameRoute) UiKit.Note("Your saved output routes differ. Choose a button above to use one route everywhere.");
        });
        UiKit.Card("home-status", "Now", () =>
        {
            ImGui.TextWrapped(live.Status);
            if (live.AnoMech.Active) ImGui.TextWrapped(live.AnoMech.OutputStatus);
            else if (live.TestMode) ImGui.TextWrapped(live.Diagnostics.OutputStatus);
            else if (live.Real.OutputIssue != null) UiKit.Note(live.Real.OutputIssue, true);
            if (UiKit.Button("Choose fight / edit callouts")) { fightSection = 0; Navigate(WorkspacePage.Encounters); }
        });
        UiKit.Card("home-practice", "AnoMech · automatic", () =>
        {
            var automatic = config.AutoAnoMech;
            if (UiKit.Toggle("Recognize AnoMech exercises automatically", ref automatic))
            { config.AutoAnoMech = automatic; live.OutputOptionsChanged(); save(); }
            UiKit.Note("Start your exercise in AnoMech. No Start Test or recording is needed. Each new run resets recognition.");
            ImGui.TextWrapped(live.AnoMech.Status);
            if (live.AnoMech.HookIssue != null) UiKit.Note("Visual marker observer unavailable. Final answers may be missing; see Tools > Diagnostics and /xllog.", true);
            UiKit.Note("UMAD P4 uses the six group calls. Other fights use their enabled rules. P3 Limit Cut stays Echo-only.");
        });
        UiKit.Card("home-history", "Recent callouts", () =>
        {
            var history = (live.TestMode ? live.Diagnostics.History : live.AnoMech.Active ? live.AnoMech.History
                : live.Ultimates.OwnsDuty ? live.Ultimates.History : live.Real.History).TakeLast(6).ToArray();
            if (history.Length == 0) ImGui.TextDisabled("Waiting for the first supported mechanic.");
            foreach (var line in history) ImGui.TextWrapped(line);
        });
        if (ImGui.CollapsingHeader("More options"))
        {
            var publicChannels = config.AllowPublicPresetChannels;
            if (UiKit.Toggle("Allow preset Yell / Shout", ref publicChannels))
            { config.AllowPublicPresetChannels = publicChannels; live.OutputOptionsChanged(); save(); }
            var separator = config.SeparateCallouts;
            if (UiKit.Toggle("Separate mechanic sections with --------------", ref separator))
            { config.SeparateCallouts = separator; live.OutputOptionsChanged(); save(); }
            if (ImGui.CollapsingHeader("Appearance and personal panels")) { DrawAppearance(); DrawPersonalSettings(); }
        }
    }

    private void SetLiveRoute(bool party)
    {
        config.UltimatePartyChat = config.UmadPartyChat = config.AnoMechPartyChat = party;
        if (party) config.NativeCommands = true;
        live.OutputOptionsChanged(); save();
    }

    private void DrawFightsPage()
    {
        UiKit.Segments("FightWorkspace", ["Choose fight", "Edit callouts"], ref fightSection);
        if (fightSection == 0) DrawEncounterLibrary(); else DrawPresets();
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

    private string selectedEncounter = "umad";

    private void DrawCategory(FightCategory category)
    {
        ImGui.Spacing();
        var count = 0;
        var matches = UltimateCatalog.Encounters.Where(f => f.Name.Contains(encounterSearch, StringComparison.OrdinalIgnoreCase)
            || f.Id.Contains(encounterSearch, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (category == FightCategory.Ultimate && matches.Length > 0)
        {
            if (!matches.Any(f => f.Id == selectedEncounter)) selectedEncounter = matches[0].Id;
            if (UiKit.BeginCombo("Fight", matches.First(f => f.Id == selectedEncounter).Name))
            {
                foreach (var entry in matches)
                {
                    var active = entry.Id == "umad" ? config.EnableRealUmad : config.EnabledUltimatePacks.Contains(entry.Id);
                    if (ImGui.Selectable(entry.Name + (active ? " · enabled" : "") + "##choose-" + entry.Id, entry.Id == selectedEncounter))
                        selectedEncounter = entry.Id;
                }
                ImGui.EndCombo();
            }
        }
        if (category == FightCategory.Ultimate)
            foreach (var fight in matches.Where(f => f.Id == selectedEncounter))
            {
                count++;
                UiKit.Card("fight-" + fight.Id, fight.Name, () =>
                {
                    var enabled = fight.Id == "umad" ? config.EnableRealUmad : config.EnabledUltimatePacks.Contains(fight.Id);
                    ImGui.BeginDisabled(InCombat || live.PracticeActive);
                    if (UiKit.Toggle((fight.Id == "umad" ? "Enable real UMAD P4" : "Enable this encounter") + "##" + fight.Id, ref enabled))
                    {
                        if (fight.Id == "umad") config.EnableRealUmad = enabled;
                        else if (enabled) config.EnabledUltimatePacks.Add(fight.Id);
                        else config.EnabledUltimatePacks.Remove(fight.Id);
                        live.OutputOptionsChanged(); reset(); save();
                    }
                    ImGui.EndDisabled();
                    UiKit.Note(fight.CoverageDescription);
                    if (fight.Id == "umad")
                    {
                        UiKit.Note("Automatic AnoMech P4 uses the phase/call switches below independently of the real-duty switch.");
                        var limitCut = !config.DisabledPhases.Contains("umad/p3");
                        if (UiKit.Toggle("AnoMech P3 Limit Cut · Echo only", ref limitCut))
                        {
                            if (limitCut) config.DisabledPhases.Remove("umad/p3"); else config.DisabledPhases.Add("umad/p3");
                            live.OutputOptionsChanged(); save();
                        }
                    }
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
                ImGui.BeginDisabled(InCombat || live.PracticeActive);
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
        if (InCombat || live.PracticeActive) UiKit.Note("Encounter activation is locked during combat or practice. Phase and individual callout switches remain available.");
    }

    private void DrawTimelinePage()
    {
        DrawTimeline();
    }

    private void DrawPracticePage()
    {
        UiKit.Note("AnoMech runs automatically from Home. These tools are optional; recordings and replay pause automatic detection.");
        UiKit.Segments("PracticeSections", ["Record P4", "Record LC", "Simulator", "Diagnostics", "Help"], ref practiceSection);
        switch (practiceSection)
        {
            case 0: DrawPractice(); break;
            case 1: DrawLimitCutTest(); break;
            case 2: DrawSimulator(); break;
            case 3: DrawAdvancedTools(); break;
            case 4: DrawHelp(); break;
        }
    }

    private void DrawAdvancedTools()
    {
        UiKit.Note("Diagnostic tools. Live output is configured on Home.");
        if (ImGui.CollapsingHeader("UMAD observer status"))
        {
            ImGui.TextWrapped(live.Real.Status);
            if (live.Real.CalibrationIssue != null) UiKit.Note(live.Real.CalibrationIssue, true);
            if (live.Real.OutputIssue != null) UiKit.Note(live.Real.OutputIssue, true);
            if (live.Real.LastRecording != null) ImGui.TextWrapped("Last recording: " + live.Real.LastRecording);
            ImGui.BeginDisabled(InCombat || live.PracticeActive);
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
            ImGui.TextWrapped("1. Home: enable live callouts and select Private Echo.");
            ImGui.TextWrapped("2. Fights & callouts → Ultimate: enable real UMAD for server fights. AnoMech P4 is recognized automatically.");
            ImGui.TextWrapped("3. Home: leave automatic AnoMech enabled, then start the exercise in AnoMech.");
            ImGui.TextWrapped("4. Watch Recent callouts or Timeline. Optional captures and silent replay are under Tools.");
            ImGui.TextWrapped("5. Real UMAD: enable before a fresh pull from P1. A new pull resets encounter state automatically.");
        });
        UiKit.Card("help-presets", "Make your own callouts", () =>
        {
            ImGui.TextWrapped("Fights & callouts → Edit callouts: choose a fight, clone a built-in preset, then select a callout on the left. Edit its text on the right, Save, and activate it for the fight.");
            ImGui.TextWrapped("Resolved answers rename existing solver calls. Cast, status and time rules add extra instructions. A phase needs a matching start cast to establish its clock.");
            ImGui.TextWrapped("Timeline: select an observed event to inspect its IDs or open a draft rule. Silent replay never sends chat. Expected entries come from presets; they do not predict random mechanics.");
        });
        UiKit.Card("help-limits", "Coverage and chat", () =>
        {
            ImGui.TextWrapped("UMAD covers P4. Other built-in Ultimate packs cover their listed basic casts. Extreme Trial and Savage are lists for your own created or imported presets.");
            ImGui.TextWrapped("Choose Echo or Party on Home for both real fights and automatic AnoMech. Party needs an actual party. A send request is not a server delivery acknowledgement. Echo remains private even when an imported rule asks for Party.");
            ImGui.TextWrapped("Polling can miss hidden or instantaneous events. Real-duty behavior and UI layout require in-game checks; automated replays cannot guarantee every live call.");
        });
    }
}
