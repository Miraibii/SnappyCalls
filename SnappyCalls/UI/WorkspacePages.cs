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
            if (UiKit.Toggle("Enabled", ref master))
            { config.LiveEnabled = master; live.OutputOptionsChanged(); save(); }
            var sameRoute = config.UmadPartyChat == config.UltimatePartyChat && config.AnoMechPartyChat == config.UmadPartyChat;
            if (PillButton.Draw("##echo-route", "Echo", Styling.AccentGlow,
                sameRoute && !config.UmadPartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(false);
            UiKit.Hint("Only you can see these messages.");
            ImGui.SameLine();
            if (PillButton.Draw("##party-route", "Party", Styling.AccentGlow,
                sameRoute && config.UmadPartyChat ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost)) SetLiveRoute(true);
            UiKit.Hint("Uses your character's chat. Preset Yell/Shout rules also need permission under Options.");
            if (!sameRoute) ImGui.TextDisabled("Mixed routes");
        });
        UiKit.Card("home-context", "Current session", () =>
        {
            var territory = live.AnoMech.EncounterTerritory ?? Services.ClientState.TerritoryType;
            var preset = live.Presets.ActiveForTerritory(territory);
            var fight = UltimateCatalog.ForTerritory(territory);
            ImGui.TextColored(Styling.AccentGlow, !config.LiveEnabled ? "Paused" : live.TestMode ? "Manual session" : live.AnoMech.Active || live.AnoMech.UnsupportedScenario ? "AnoMech" : "Live");
            var inFight = live.AnoMech.Active || InCombat || Services.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.BoundByDuty];
            ImGui.TextUnformatted(live.AnoMech.UnsupportedScenario ? "Exercise not supported" : inFight ? fight?.Name ?? preset?.FightName ?? live.Timeline.TerritoryName : "Waiting for a fight");
            if (preset != null) ImGui.TextUnformatted("Preset: " + preset.Name);
            else if (inFight) ImGui.TextDisabled("No preset for this fight");
            var fightEnabled = fight?.Id == "umad" ? config.EnableRealUmad
                : fight != null ? config.EnabledUltimatePacks.Contains(fight.Id) : config.EnabledCustomFights.Contains(territory);
            if (inFight && preset != null && !fightEnabled && !(live.AnoMech.Active && fight?.Id == "umad"))
                UiKit.Note("Fight disabled · enable it in Presets", true);
            if (inFight && preset?.Rules.Any(r => r.Trigger != PresetTriggerKind.ResolvedCall) == true && !config.TimelineEnabled)
                UiKit.Note("Custom rules paused · enable observations in Activity", true);
            var automatic = config.AutoAnoMech;
            if (UiKit.Toggle("Automatic AnoMech", ref automatic))
            { config.AutoAnoMech = automatic; live.OutputOptionsChanged(); save(); }
            var practiceStatus = !automatic ? "Off" : !live.AnoMech.IsAvailable ? "Not loaded"
                : live.AnoMech.UnsupportedScenario ? "No callouts for this exercise"
                : live.AnoMech.Active ? "Exercise detected" : "Waiting for an exercise";
            ImGui.TextDisabled(practiceStatus);
            UiKit.Hint("Start the exercise in AnoMech. Recording is not required. Built-in exercise recognition has limited coverage.");
            if (live.AnoMech.Active) ImGui.TextWrapped(live.AnoMech.OutputStatus);
            if (live.TestMode)
            {
                ImGui.BeginDisabled(live.Diagnostics.Busy || live.LimitCut.Busy);
                if (UiKit.Button("End manual session"))
                {
                    if (live.Diagnostics.Active || live.Diagnostics.PendingStart) live.StopAnoTest();
                    else if (live.LimitCut.Active || live.LimitCut.PendingStart) live.StopLimitCutTest();
                    else live.LeaveReplay();
                }
                ImGui.EndDisabled();
            }
            if (live.AnoMech.HookIssue != null) { UiKit.Note("Marker observer unavailable", true); UiKit.Hint(live.AnoMech.HookIssue); }
            if (!live.TestMode && !live.AnoMech.Active && live.Real.OwnsDuty && live.Real.OutputIssue != null)
            { UiKit.Note("Chat output blocked", true); UiKit.Hint(live.Real.OutputIssue); }
            if (UiKit.Button(preset == null ? "Browse presets" : "Open preset"))
            {
                if (preset != null) presetEditor.OpenFight(preset.EncounterId);
                Navigate(WorkspacePage.Presets);
            }
        });
        UiKit.Subheading("Recent callouts");
        var history = (live.LimitCut.Active || live.LimitCut.IsReplay ? live.LimitCut.History
            : live.TestMode ? live.Diagnostics.History : live.AnoMech.Active ? live.AnoMech.History
            : live.Ultimates.OwnsDuty ? live.Ultimates.History : live.Real.OwnsDuty ? live.Real.History : live.Timeline.OutputHistory).TakeLast(6).ToArray();
        if (history.Length == 0) ImGui.TextDisabled("No callouts yet");
        foreach (var line in history) ImGui.TextWrapped(line);
        if (ImGui.CollapsingHeader("Options"))
        {
            var publicChannels = config.AllowPublicPresetChannels;
            if (UiKit.Toggle("Allow preset Yell / Shout", ref publicChannels))
            { config.AllowPublicPresetChannels = publicChannels; live.OutputOptionsChanged(); save(); }
            var separator = config.SeparateCallouts;
            if (UiKit.Toggle("Section separators", ref separator))
            { config.SeparateCallouts = separator; live.OutputOptionsChanged(); save(); }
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
        DrawPresets();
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
                    if (UiKit.Toggle((fight.Id == "umad" ? "Enable UMAD" : "Enable this encounter") + "##" + fight.Id, ref enabled))
                    {
                        if (fight.Id == "umad") config.EnableRealUmad = enabled;
                        else if (enabled) config.EnabledUltimatePacks.Add(fight.Id);
                        else config.EnabledUltimatePacks.Remove(fight.Id);
                        live.OutputOptionsChanged(); reset(); save();
                    }
                    ImGui.EndDisabled();
                    UiKit.Hint(fight.CoverageDescription);
                    if (fight.Id == "umad")
                    {
                        UiKit.Hint("Real duty switch. AnoMech follows its own automatic recognition setting.");
                        var realLc = config.RealLimitCutEcho;
                        if (UiKit.Toggle("Real UMAD P3 Limit Cut", ref realLc))
                        { config.RealLimitCutEcho = realLc; live.OutputOptionsChanged(); save(); }
                        var lcParty = config.RealLimitCutPartyChat;
                        if (UiKit.Toggle("LC output: Party only", ref lcParty))
                        { config.RealLimitCutPartyChat = lcParty; live.OutputOptionsChanged(); save(); }
                        UiKit.Hint(lcParty ? "Requires Party on Start. Eight paced assignments, /p only. Enable before a fresh pull from P1." : "Private Echo. Enable before a fresh pull from P1.");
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
        if (live.TestMode) UiKit.Note("Manual session · automatic practice paused", true);
        ImGui.TextUnformatted(live.Status);
        ImGui.TextUnformatted("AnoMech: " + live.AnoMech.Status);
        if (ImGui.CollapsingHeader("Status details")) DrawAdvancedTools();
        if (ImGui.CollapsingHeader("Encounter modules")) DrawEncounterLibrary();
        if (ImGui.CollapsingHeader("Appearance")) DrawAppearance();
        if (ImGui.CollapsingHeader("Personal panels · UMAD")) DrawPersonalSettings();
        if (ImGui.CollapsingHeader("Recordings and replay"))
        {
            UiKit.Note("Manual diagnostics · pauses automatic practice", true);
            if (ImGui.CollapsingHeader("UMAD P4 recording")) DrawPractice();
            if (ImGui.CollapsingHeader("UMAD P3 LC recording")) DrawLimitCutTest();
        }
        if (ImGui.CollapsingHeader("Manual mechanic test · UMAD")) DrawSimulator();
        if (showHelp || ImGui.CollapsingHeader("Help"))
        {
            DrawHelp();
            if (showHelp && UiKit.Button("Close help")) showHelp = false;
        }
    }

    private void DrawAdvancedTools()
    {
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
        var reduced = config.ReduceUiMotion;
        if (UiKit.Toggle("Reduce UI motion", ref reduced)) { config.ReduceUiMotion = reduced; save(); }
        var compact = config.CompactNavigation;
        if (UiKit.Toggle("Compact icon navigation", ref compact)) { config.CompactNavigation = compact; save(); }
        UiKit.Hint("Drag the header to move; drag an edge to resize. Double-click the header to minimize.");
        if (UiKit.Button("Center window"))
        {
            var view = ImGui.GetMainViewport();
            nextPosition = view.WorkPos + Vector2.Max(Vector2.Zero, (view.WorkSize - ImGui.GetWindowSize()) / 2);
        }
    }

    private void DrawHelp()
    {
        if (ImGui.CollapsingHeader("How do I start?"))
            ImGui.TextWrapped("Enable callouts on Start and choose Echo or Party. Select a preset and enable its fight. Supported AnoMech exercises are recognized automatically.");
        if (ImGui.CollapsingHeader("How do I create callouts?"))
            ImGui.TextWrapped("In Activity, select an observed mechanic and Create callout. Edit the message and channel in Presets, then Save. Arena targets belong to the preset.");
        if (ImGui.CollapsingHeader("Why are there no callouts?"))
            ImGui.TextWrapped("Check the active preset, fight switch and chat destination. Exercises without matching rules produce no calls. Manual recordings and replay pause automatic practice. More details are under Status details.");
    }
}
