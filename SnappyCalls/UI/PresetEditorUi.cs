using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using SnappyCalls.Core.Presets;
using SnappyCalls.Core.Timeline;
using SnappyCalls.Live;
using Dalamud.Interface.Utility;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI;

// Drafts are detached from the active preset. This editor never dispatches output.
internal sealed class PresetEditorUi(PresetWorkspace workspace, Action onChanged, Configuration config, Action saveConfiguration)
{
    private EncounterPreset? draft;
    private string? sourcePresetId;
    private IReadOnlyList<TimelineEvent> observations = [];
    private uint observedTerritory;
    private readonly ArenaEditorUi arenaEditor = new();
    private FightCategory category;
    private string? ruleId;
    private string? phaseId;
    private string search = "";
    private string importPath = "";
    private string newFightName = "";
    private string newTerritory = "";
    private string? error;
    private string? notice;
    private bool dirty;
    private bool initialized;
    private int editorSection;
    private readonly Dictionary<string, string> numberInputs = [];
    private readonly HashSet<string> invalidNumbers = [];

    internal void Draw(bool locked, uint territory, string territoryName, IReadOnlyList<TimelineEvent> history)
    {
        observations = history;
        observedTerritory = territory;
        if (!initialized)
        {
            initialized = true;
            var initial = workspace.ActiveForTerritory(territory) ?? workspace.All.FirstOrDefault();
            if (initial != null) SetDraft(initial);
        }
        if (locked) UiKit.Note("Draft only · save after combat or practice", true);
        DrawSelectors(territory, locked);
        if (error != null) UiKit.Note(error, true);
        if (workspace.LastError != null) UiKit.Note(workspace.LastError, true);
        if (notice != null) UiKit.Note(notice);
        if (draft == null)
        {
            UiKit.Note("No presets yet");
            DrawNewFight(locked, territory, territoryName);
            DrawImport(locked);
            return;
        }
        const bool readOnly = false;
        var errors = PresetValidator.Validate(draft);
        ImGui.Spacing();
        DrawPresetActions(locked, readOnly, errors);
        if (draft == null) return;
        ImGui.TextColored(dirty ? Styling.AccentGlow : Styling.TextSecondary,
            dirty ? "Unsaved" : sourcePresetId != draft.Id ? "Template" : "Saved");
        UiKit.Hint("Editing a template saves a personal copy. Changes apply only after Save.");
        if (errors.Count > 0 || invalidNumbers.Count > 0)
        {
            if (ImGui.CollapsingHeader("Validation issues (" + (errors.Count + invalidNumbers.Count) + ")"))
            {
                foreach (var item in errors) UiKit.Note(item, true);
                if (invalidNumbers.Count > 0) UiKit.Note("A numeric ID is invalid. Use decimal or a 0x-prefixed hex ID.", true);
            }
        }
        UiKit.Segments("PresetWorkspaceSections", ["Mechanics", "Details", "Share", "Arena"], ref editorSection);
        if (editorSection == 3 && arenaEditor.Draw(draft)) dirty = true;
        if (editorSection == 0)
        {
            ImGui.Spacing();
            var s = ImGuiHelpers.GlobalScale;
            var height = MathF.Max(280 * s, ImGui.GetContentRegionAvail().Y - 5 * s);
            var width = Math.Clamp(ImGui.GetContentRegionAvail().X * .32f, 230 * s, 320 * s);
            ImGui.PushStyleColor(ImGuiCol.ChildBg, Styling.Surface1);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 12) * s);
            if (ImGui.BeginChild("PresetRuleList", new Vector2(width, height), true, ImGuiWindowFlags.AlwaysUseWindowPadding)) DrawRuleList(readOnly);
            ImGui.EndChild();
            ImGui.SameLine();
            if (ImGui.BeginChild("PresetRuleDetails", new Vector2(0, height), true, ImGuiWindowFlags.AlwaysUseWindowPadding))
            {
                ImGui.BeginDisabled(readOnly);
                if (ruleId == null) DrawPhaseEditor(); else DrawRuleEditor();
                ImGui.EndDisabled();
            }
            ImGui.EndChild();
            ImGui.PopStyleVar(); ImGui.PopStyleColor();
        }
        if (editorSection == 1)
        {
            ImGui.BeginDisabled(readOnly);
            var name = draft.Name;
            if (UiKit.InputText("Preset name", ref name, 96)) { draft.Name = name; dirty = true; }
            var fightName = draft.FightName;
            if (UiKit.InputText("Fight name", ref fightName, 128)) { draft.FightName = fightName; dirty = true; }
            ImGui.BeginDisabled(SnappyCalls.Core.UltimateCatalog.ForTerritory(draft.TerritoryId) != null);
            var categoryLabel = draft.Category == FightCategory.ExtremeTrial ? "Extreme Trial" : draft.Category.ToString();
            if (UiKit.BeginCombo("Fight category", categoryLabel))
            {
                foreach (var value in Enum.GetValues<FightCategory>())
                    if (ImGui.Selectable(value == FightCategory.ExtremeTrial ? "Extreme Trial" : value.ToString(), draft.Category == value))
                    { draft.Category = value; category = value; dirty = true; }
                ImGui.EndCombo();
            }
            ImGui.EndDisabled();
            ImGui.EndDisabled();
            if (ImGui.CollapsingHeader("Advanced##preset")) ImGui.TextDisabled($"Territory {draft.TerritoryId} · {draft.EncounterId}");
            DrawNewFight(locked, territory, territoryName);
        }
        if (editorSection == 2)
        {
            DrawImport(locked, expanded: true);
        }
    }

    internal void OpenFight(string encounterId)
    {
        if (!CanSwitchDraft()) return;
        var first = workspace.All.FirstOrDefault(p => p.EncounterId == encounterId);
        if (first != null) SetDraft(workspace.ActiveForTerritory(first.TerritoryId) ?? first);
    }

    internal void OpenCategory(FightCategory value)
    {
        if (!CanSwitchDraft()) return;
        initialized = true;
        category = value;
        var first = workspace.All.FirstOrDefault(p => p.Category == value);
        if (first != null) SetDraft(first); else ClearDraft();
    }

    private void DrawSelectors(uint territory, bool locked)
    {
        var selectedCategory = (int)category;
        UiKit.Segments("PresetCategories", ["Ultimate", "Extreme Trial", "Savage"], ref selectedCategory);
        if (selectedCategory != (int)category && CanSwitchDraft())
        {
            category = (FightCategory)selectedCategory;
            var first = workspace.All.FirstOrDefault(p => p.Category == category);
            if (first != null) SetDraft(first); else ClearDraft();
        }
        var wide = ImGui.GetContentRegionAvail().X >= 620 * ImGuiHelpers.GlobalScale;
        if (ImGui.BeginTable("PresetSelectors", wide ? 2 : 1, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableNextColumn();
            if (UiKit.BeginCombo("Fight", draft?.FightName ?? "Choose fight"))
            {
                foreach (var fight in workspace.All.Where(p => p.Category == category).GroupBy(p => p.EncounterId))
                {
                    var first = fight.First();
                    if (ImGui.Selectable(first.FightName + "##" + first.EncounterId, draft?.EncounterId == first.EncounterId) && CanSwitchDraft())
                        SetDraft(fight.FirstOrDefault(p => workspace.ActiveForTerritory(p.TerritoryId)?.Id == p.Id) ?? first);
                }
                ImGui.EndCombo();
            }
            ImGui.TableNextColumn();
            var source = workspace.All.FirstOrDefault(p => p.Id == sourcePresetId);
            if (UiKit.BeginCombo("Preset", dirty ? draft?.Name ?? "New preset" : source?.Name ?? draft?.Name ?? "Choose preset"))
            {
                foreach (var preset in workspace.All.Where(p => p.Category == category && p.EncounterId == draft?.EncounterId))
                    if (ImGui.Selectable(preset.Name + "##" + preset.Id, sourcePresetId == preset.Id) && CanSwitchDraft()) SetDraft(preset);
                ImGui.EndCombo();
            }
            ImGui.EndTable();
        }
        if (UiKit.Button("Current fight"))
        {
            if (!CanSwitchDraft()) return;
            var current = workspace.ActiveForTerritory(territory);
            if (current != null) SetDraft(current);
            else { editorSection = 1; notice = "Create a preset for this fight below."; }
        }
        if (draft != null)
        {
            var savedId = workspace.All.Any(p => p.Id == draft.Id) ? draft.Id : sourcePresetId;
            ImGui.SameLine();
            ImGui.BeginDisabled(locked || dirty || savedId == null || !workspace.All.Any(p => p.Id == savedId));
            if (UiKit.Button("Use preset") && savedId != null)
                if (workspace.Select(savedId)) { notice = "Preset selected"; onChanged(); }
            ImGui.EndDisabled();
            if (savedId != null && workspace.ActiveForTerritory(draft.TerritoryId)?.Id == savedId)
            { ImGui.SameLine(); ImGui.TextDisabled("Active"); }
            var known = SnappyCalls.Core.UltimateCatalog.ForTerritory(draft.TerritoryId);
            var enabled = known?.Id == "umad" ? config.EnableRealUmad
                : known != null ? config.EnabledUltimatePacks.Contains(known.Id) : config.EnabledCustomFights.Contains(draft.TerritoryId);
            ImGui.BeginDisabled(locked);
            if (UiKit.Toggle("Fight enabled", ref enabled))
            {
                if (known?.Id == "umad") config.EnableRealUmad = enabled;
                else if (known != null)
                { if (enabled) config.EnabledUltimatePacks.Add(known.Id); else config.EnabledUltimatePacks.Remove(known.Id); }
                else
                { if (enabled) config.EnabledCustomFights.Add(draft.TerritoryId); else config.EnabledCustomFights.Remove(draft.TerritoryId); }
                onChanged(); saveConfiguration();
            }
            ImGui.EndDisabled();
            UiKit.Hint("Enables this fight's existing recognition and preset rules. It does not add unsupported mechanics.");
        }
    }

    private void DrawNewFight(bool locked, uint territory, string territoryName)
    {
        if (!ImGui.CollapsingHeader("New fight / preset")) return;
        ImGui.BeginDisabled(locked || dirty);
        if (UiKit.Button("Use current fight"))
        { newTerritory = territory.ToString(CultureInfo.InvariantCulture); newFightName = territoryName; }
        UiKit.InputText("Fight name", ref newFightName, 128);
        if (newTerritory.Length == 0) ImGui.TextDisabled("Choose current fight or set a territory under Advanced");
        if (ImGui.CollapsingHeader("Advanced##new-fight"))
            UiKit.InputText("Territory ID", ref newTerritory, 24);
        if (UiKit.Button("Create preset"))
        {
            if (!TryId(newTerritory, out var id) || id == 0) error = "Choose current fight or enter a territory ID under Advanced.";
            else if (string.IsNullOrWhiteSpace(newFightName)) error = "Enter a fight name.";
            else Run(() =>
            {
                var created = workspace.AddFight(category, newFightName.Trim(), id);
                if (created != null) { SetDraft(created); onChanged(); notice = "Created · add your mechanics"; }
            });
        }
        ImGui.EndDisabled();
    }

    private void DrawImport(bool locked, bool expanded = false)
    {
        if (!expanded && !ImGui.CollapsingHeader("Import / Export")) return;
        
        ImGui.BeginDisabled(locked || dirty);
        if (UiKit.Button("Paste preset")) Run(() => StageImport(ImGui.GetClipboardText()));
        UiKit.InputText("Import file path", ref importPath, 1024);
        if (UiKit.Button("Import file")) Run(() =>
        {
            var info = new FileInfo(importPath.Trim());
            if (!info.Exists || info.Length > 1024 * 1024) throw new InvalidDataException("Choose an existing JSON file of at most 1 MiB.");
            using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > 1024 * 1024) throw new InvalidDataException("Preset file exceeds 1 MiB.");
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Preset file changed while being read.");
            StageImport(new System.Text.UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'));
        });
        ImGui.EndDisabled();
        ImGui.BeginDisabled(draft == null);
        if (UiKit.Button("Copy preset")) Run(() => { ImGui.SetClipboardText(workspace.Export(draft!)); notice = "Validated preset JSON copied."; });
        ImGui.SameLine();
        if (UiKit.Button("Export file")) Run(() =>
        {
            var path = workspace.ExportFile(draft!);
            if (path != null) { notice = "Exported: " + path; ImGui.SetClipboardText(path); }
        });
        ImGui.EndDisabled();
    }

    private void DrawPresetActions(bool locked, bool readOnly, List<string> errors)
    {
        ImGui.BeginDisabled(locked || !dirty || errors.Count > 0 || invalidNumbers.Count > 0);
        if (UiKit.Button("Save")) Run(() =>
        {
            if (workspace.Save(draft!))
            { sourcePresetId = draft!.Id; dirty = false; error = null; notice = "Saved and selected"; onChanged(); }
        });
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(!dirty);
        if (UiKit.Button("Discard"))
        {
            var original = workspace.All.FirstOrDefault(p => p.Id == sourcePresetId);
            if (original != null) SetDraft(original); else ClearDraft();
        }
        ImGui.EndDisabled();
        if (ImGui.CollapsingHeader("More actions"))
        {
            ImGui.BeginDisabled(locked || dirty);
            if (UiKit.Button("Duplicate")) Run(() =>
            {
                SetDraft(PresetFactory.Clone(draft!)); dirty = true;
            });
            if (draft?.EncounterId == "umad" && UiKit.Button("Puddles / Lines / Cones template"))
            { SetDraft(PresetFactory.MixedChannelUmad()); dirty = true; notice = "Template ready · Save to keep"; }
            ImGui.EndDisabled();
        }
    }

    private void DrawRuleList(bool readOnly)
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##RuleSearch", "Find mechanic", ref search, 100);
        ImGui.BeginDisabled(readOnly);
        if (UiKit.Button("Add phase"))
        {
            var phase = new PresetPhase { Id = "phase-" + Guid.NewGuid().ToString("N"), Name = "New phase" };
            draft!.Phases.Add(phase); phaseId = phase.Id; ruleId = null; dirty = true;
        }
        ImGui.SameLine();
        if (UiKit.Button("Add callout"))
        {
            var phase = draft!.Phases.FirstOrDefault(p => p.Id == phaseId) ?? draft.Phases.FirstOrDefault();
            if (phase != null)
            {
                var rule = new PresetRule { PhaseId = phase.Id, Text = "New callout" };
                draft.Rules.Add(rule); ruleId = rule.Id; phaseId = phase.Id; dirty = true;
            }
        }
        ImGui.EndDisabled();
        foreach (var phase in draft!.Phases)
        {
            if (ImGui.Selectable(phase.Name + (phase.Enabled ? "" : " [muted]") + "##phase-" + phase.Id, phaseId == phase.Id && ruleId == null))
            { phaseId = phase.Id; ruleId = null; }
            ImGui.Indent(12);
            foreach (var rule in draft.Rules.Where(r => r.PhaseId == phase.Id))
            {
                var text = rule.Label + " " + rule.ActionId + " " + rule.StatusId + " " + rule.MarkerId + " " + phase.Name;
                if (search.Length > 0 && !text.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
                var label = (rule.Trigger == PresetTriggerKind.Timeline ? $"{rule.AtSeconds + rule.OffsetSeconds:F1}s · " : "") + rule.Label + (rule.Enabled ? "" : " [off]");
                if (ImGui.Selectable(label + "##rule-" + rule.Id, ruleId == rule.Id)) { ruleId = rule.Id; phaseId = phase.Id; }
            }
            ImGui.Unindent(12);
        }
    }

    private void DrawPhaseEditor()
    {
        var phase = draft!.Phases.FirstOrDefault(p => p.Id == phaseId);
        if (phase == null) return;
        ImGui.TextUnformatted("Phase: " + phase.Name);
        var enabled = phase.Enabled;
        if (UiKit.Toggle("Active##phase", ref enabled)) { phase.Enabled = enabled; dirty = true; }
        var name = phase.Name;
        if (UiKit.InputText("Name##phase", ref name, 96)) { phase.Name = name; dirty = true; }
        if (UiKit.BeginCombo("Phase starts with", phase.StartActionId == 0 ? "Pull start / not set" : "Selected cast"))
        {
            if (ImGui.Selectable("Pull start / not set", phase.StartActionId == 0))
            { phase.StartActionId = phase.SourceBaseId = 0; ClearNumericInputs(phase.Id); dirty = true; }
            if (draft.TerritoryId == observedTerritory)
                foreach (var observed in observations.Where(e => e.Kind == TimelineEventKind.CastStart && PresetEventBinding.CanBind(e))
                    .Reverse().DistinctBy(e => (e.Id, e.SourceBaseId)).Take(100))
                    if (ImGui.Selectable(observed.Name + "##anchor-" + observed.Sequence))
                    { phase.StartActionId = observed.Id; phase.SourceBaseId = observed.SourceBaseId; ClearNumericInputs(phase.Id); dirty = true; }
            ImGui.EndCombo();
        }
        UiKit.Hint("Choose an observed cast to recognize this phase. Later phases need a start cast.");
        if (ImGui.CollapsingHeader("Advanced##phase"))
        {
            IdInput("Start cast ID", phase.Id + "/anchor", phase.StartActionId, n => phase.StartActionId = n);
            IdInput("Boss ID", phase.Id + "/source", phase.SourceBaseId, n => phase.SourceBaseId = n);
        }
        ImGui.BeginDisabled(draft.Phases.Count <= 1);
        if (UiKit.Button("Delete phase and callouts"))
        {
            var removed = draft.Rules.Where(r => r.PhaseId == phase.Id).Select(r => r.Id + "/").Append(phase.Id + "/").ToArray();
            draft.Rules.RemoveAll(r => r.PhaseId == phase.Id); draft.Phases.Remove(phase);
            foreach (var key in numberInputs.Keys.Where(k => removed.Any(prefix => k.StartsWith(prefix, StringComparison.Ordinal))).ToArray()) numberInputs.Remove(key);
            invalidNumbers.RemoveWhere(k => removed.Any(prefix => k.StartsWith(prefix, StringComparison.Ordinal)));
            phaseId = draft.Phases.First().Id; ruleId = null; dirty = true;
        }
        ImGui.EndDisabled();
        ImGui.Separator();
    }

    private static string OutputLabel(PresetOutput output) => output switch
    {
        PresetOutput.Inherit => "Default",
        PresetOutput.Echo => "Echo (only you)",
        PresetOutput.Party => "Party /p",
        PresetOutput.Yell => "Yell /yell",
        PresetOutput.Shout => "Shout /shout",
        _ => "Unknown",
    };

    private void DrawRuleEditor()
    {
        var rule = draft!.Rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) { ImGui.TextDisabled("Select a callout on the left to edit its condition and text."); return; }
        var enabled = rule.Enabled;
        if (UiKit.Toggle("Active##callout", ref enabled)) { rule.Enabled = enabled; dirty = true; }
        var label = rule.Label;
        if (UiKit.InputText("Mechanic", ref label, 128)) { rule.Label = label; dirty = true; }
        if (UiKit.BeginCombo("Phase", draft.Phases.FirstOrDefault(p => p.Id == rule.PhaseId)?.Name ?? rule.PhaseId))
        {
            foreach (var phase in draft.Phases)
                if (ImGui.Selectable(phase.Name + "##to-" + phase.Id, rule.PhaseId == phase.Id)) { rule.PhaseId = phase.Id; phaseId = phase.Id; dirty = true; }
            ImGui.EndCombo();
        }
        DrawEventPicker(rule);
        if (draft.Arena?.Areas.Count > 0)
        {
            var area = draft.Arena.Areas.FirstOrDefault(a => a.Id == rule.TargetAreaId);
            if (UiKit.BeginCombo("Arena target", area?.Name ?? "None"))
            {
                if (ImGui.Selectable("None", rule.TargetAreaId == null))
                {
                    if (area != null) rule.Text = rule.Text.Replace("{area}", area.Name, StringComparison.Ordinal);
                    rule.TargetAreaId = null; dirty = true;
                }
                foreach (var target in draft.Arena.Areas)
                    if (ImGui.Selectable(target.Name + "##target-" + target.Id, rule.TargetAreaId == target.Id))
                    { rule.TargetAreaId = target.Id; dirty = true; }
                ImGui.EndCombo();
            }
            if (rule.TargetAreaId != null && UiKit.Button("Use target in message")) { rule.Text = "Go to {area}"; dirty = true; }
            UiKit.Hint("{area} inserts your target's name. It does not detect whether that area is safe.");
        }
        var text = rule.Text;
        if (UiKit.InputText("Message", ref text, 400)) { rule.Text = text; dirty = true; }
        UiKit.Hint("{default}: detected answer. {set}: observed UMAD set.");
        if (UiKit.BeginCombo("Channel", OutputLabel(rule.Output)))
        {
            foreach (var output in Enum.GetValues<PresetOutput>())
                if (ImGui.Selectable(OutputLabel(output), rule.Output == output)) { rule.Output = output; dirty = true; }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Inherit follows live/practice output. Echo stays private. Yell/Shout require the public-channel option and shared output. Chat colors can be customized in FFXIV.");
        ImGui.Separator();
        ImGui.TextUnformatted("Preview");
        ImGui.TextWrapped(PresetResolver.RenderRule(draft, rule, rule.ExpectedResult ?? rule.Label, 1) ?? "Invalid message template");
        UiKit.Hint("Preview only. No chat is sent.");
        if (ImGui.CollapsingHeader("Advanced##trigger"))
        {
            if (UiKit.BeginCombo("Trigger", TriggerLabel(rule.Trigger)))
            {
                foreach (var trigger in Enum.GetValues<PresetTriggerKind>())
                    if (ImGui.Selectable(TriggerLabel(trigger), rule.Trigger == trigger))
                    {
                        rule.Trigger = trigger; rule.ResolvedCallId = ""; rule.ExpectedResult = null;
                        rule.ActionId = rule.StatusId = rule.MarkerId = 0; rule.StatusParam = null;
                        rule.AtSeconds = rule.OffsetSeconds = 0;
                        invalidNumbers.RemoveWhere(k => k.StartsWith(rule.Id + "/", StringComparison.Ordinal));
                        foreach (var key in numberInputs.Keys.Where(k => k.StartsWith(rule.Id + "/", StringComparison.Ordinal)).ToArray()) numberInputs.Remove(key);
                        dirty = true;
                    }
                ImGui.EndCombo();
            }
            switch (rule.Trigger)
            {
                case PresetTriggerKind.ResolvedCall:
                    var key = rule.ResolvedCallId;
                    if (UiKit.InputText("Solver call key", ref key, 100)) { rule.ResolvedCallId = key; dirty = true; }
                    var result = rule.ExpectedResult ?? "";
                    if (UiKit.InputText("Exact original answer (optional)", ref result, 240)) { rule.ExpectedResult = result.Length == 0 ? null : result; dirty = true; }
                    UiKit.Hint("Overrides the selected answer; Real/Fake detection stays with the mechanic engine.");
                    break;
                case PresetTriggerKind.CastStart:
                    IdInput("Cast action ID", rule.Id + "/action", rule.ActionId, n => rule.ActionId = n);
                    IdInput("NPC actor BaseId", rule.Id + "/actor", rule.SourceBaseId, n => rule.SourceBaseId = n);
                    break;
                case PresetTriggerKind.StatusGain:
                    IdInput("Status ID", rule.Id + "/status", rule.StatusId, n => rule.StatusId = n);
                    IdInput("Actor BaseId (0 = any observed holder)", rule.Id + "/actor", rule.SourceBaseId, n => rule.SourceBaseId = n);
                    var requireParam = rule.StatusParam.HasValue;
                    if (UiKit.Toggle("Require status parameter", ref requireParam)) { rule.StatusParam = requireParam ? (ushort)0 : null; dirty = true; }
                    if (rule.StatusParam.HasValue) IdInput("Status parameter", rule.Id + "/param", rule.StatusParam.Value, n => rule.StatusParam = (ushort)n, ushort.MaxValue);
                    break;
                case PresetTriggerKind.Marker:
                    IdInput("Marker ID", rule.Id + "/marker", rule.MarkerId, n => rule.MarkerId = n);
                    IdInput("Actor BaseId (0 = any observed target)", rule.Id + "/actor", rule.SourceBaseId, n => rule.SourceBaseId = n);
                    break;
                case PresetTriggerKind.Timeline:
                    SecondsInput("Expected phase time (seconds)", rule.AtSeconds, n => rule.AtSeconds = n);
                    UiKit.Hint("Expected timing requires a reliable phase start; random mechanics cannot be predicted.");
                    break;
            }
            if (rule.Trigger != PresetTriggerKind.ResolvedCall)
                SecondsInput(rule.Trigger == PresetTriggerKind.Timeline ? "Time offset (negative = advance warning)" : "Delay after observation (seconds)", rule.OffsetSeconds, n => rule.OffsetSeconds = n);
        }
        if (UiKit.Button("Delete callout"))
        { draft.Rules.Remove(rule); invalidNumbers.RemoveWhere(k => k.StartsWith(rule.Id + "/", StringComparison.Ordinal)); ruleId = null; dirty = true; }
    }

    internal void OpenEvent(TimelineEvent observed, uint territory, string territoryName)
    {
        if (!PresetEventBinding.CanBind(observed)) { notice = "Event needs verified IDs before use."; return; }
        if (dirty && draft?.TerritoryId != territory) { notice = "Save or discard the current draft before creating a rule for another fight."; return; }
        var selected = workspace.ActiveForTerritory(territory);
        var restoreId = dirty && draft != null ? sourcePresetId : selected?.Id;
        var target = dirty && draft != null ? workspace.DraftCopy(draft) : selected == null ? new EncounterPreset { Name = territoryName + " custom", FightName = territoryName, Category = category, TerritoryId = territory, EncounterId = "territory-" + territory }
            : selected.IsBuiltIn ? PresetFactory.Clone(selected) : workspace.DraftCopy(selected);
        if (observed.Kind == TimelineEventKind.ResolvedCall)
        {
            var existing = target.Rules.FirstOrDefault(r => r.Trigger == PresetTriggerKind.ResolvedCall && r.ResolvedCallId == observed.CallId && r.ExpectedResult == observed.Name)
                ?? target.Rules.FirstOrDefault(r => r.Trigger == PresetTriggerKind.ResolvedCall && r.ResolvedCallId == observed.CallId && r.ExpectedResult == null);
            if (existing != null)
            {
                SetDraft(target); sourcePresetId = restoreId; ruleId = existing.Id; phaseId = existing.PhaseId; dirty = true;
                notice = "Mechanic selected · edit and Save";
                return;
            }
        }
        var phase = target.Phases.FirstOrDefault(p => p.Id == observed.PhaseId) ?? target.Phases.First();
        var rule = new PresetRule { PhaseId = phase.Id, Text = observed.Name };
        PresetEventBinding.TryApply(rule, observed);
        target.Rules.Add(rule); SetDraft(target); sourcePresetId = restoreId; ruleId = rule.Id; phaseId = phase.Id; dirty = true;
        notice = "Mechanic added · edit and Save";
    }

    private void DrawEventPicker(PresetRule rule)
    {
        var summary = rule.Trigger switch
        {
            PresetTriggerKind.ResolvedCall => "Detected answer",
            PresetTriggerKind.CastStart => rule.ActionId == 0 ? "Choose mechanic" : "Cast starts",
            PresetTriggerKind.StatusGain => "Debuff / status appears",
            PresetTriggerKind.Marker => "Marker appears",
            _ => $"Phase time: {rule.AtSeconds + rule.OffsetSeconds:0.##}s",
        };
        if (UiKit.BeginCombo("When", summary))
        {
            var available = draft!.TerritoryId == observedTerritory
                ? observations.Where(PresetEventBinding.CanBind).Reverse()
                    .DistinctBy(e => (e.Kind, e.Id, e.SourceBaseId, e.Param, e.CallId, e.Kind == TimelineEventKind.ResolvedCall ? e.Name : ""))
                    .Take(150).ToArray() : [];
            if (available.Length == 0) ImGui.TextDisabled("No observations · use Activity or Advanced");
            foreach (var observed in available)
                if (ImGui.Selectable(observed.Name + " · " + EventLabel(observed.Kind) + "##bind-" + observed.Sequence))
                {
                    PresetEventBinding.TryApply(rule, observed);
                    ClearNumericInputs(rule.Id); dirty = true;
                }
            ImGui.EndCombo();
        }
        UiKit.Hint("Choose a mechanic observed in this fight. Its IDs are copied automatically; your message and phase are kept.");
    }

    private static string TriggerLabel(PresetTriggerKind kind) => kind switch
    {
        PresetTriggerKind.CastStart => "Cast starts", PresetTriggerKind.StatusGain => "Status appears",
        PresetTriggerKind.Marker => "Marker appears", PresetTriggerKind.Timeline => "Phase time",
        _ => "Detected answer",
    };

    private static string EventLabel(TimelineEventKind kind) => kind switch
    {
        TimelineEventKind.CastStart => "Cast", TimelineEventKind.StatusGain => "Status",
        TimelineEventKind.Marker => "Marker", _ => "Answer",
    };

    private void ClearNumericInputs(string owner)
    {
        invalidNumbers.RemoveWhere(k => k.StartsWith(owner + "/", StringComparison.Ordinal));
        foreach (var key in numberInputs.Keys.Where(k => k.StartsWith(owner + "/", StringComparison.Ordinal)).ToArray()) numberInputs.Remove(key);
    }

    private void StageImport(string json)
    {
        var imported = PresetCodec.Import(json);
        SetDraft(imported); dirty = true; notice = "Imported · Save to keep";
    }

    private void SetDraft(EncounterPreset preset)
    {
        initialized = true;
        sourcePresetId = preset.Id;
        draft = preset.IsBuiltIn ? PresetFactory.Clone(preset) : workspace.DraftCopy(preset);
        category = draft.Category;
        phaseId = draft.Phases.FirstOrDefault()?.Id; ruleId = draft.Rules.FirstOrDefault()?.Id;
        if (ruleId != null) phaseId = draft.Rules[0].PhaseId;
        dirty = false; error = null; notice = null; numberInputs.Clear(); invalidNumbers.Clear();
    }

    private void ClearDraft() { draft = null; sourcePresetId = null; phaseId = ruleId = null; dirty = false; numberInputs.Clear(); invalidNumbers.Clear(); }

    private bool CanSwitchDraft()
    {
        if (!dirty) return true;
        notice = "Save or discard your changes first.";
        return false;
    }

    private void IdInput(string label, string key, uint value, Action<uint> set, uint max = uint.MaxValue)
    {
        if (!numberInputs.TryGetValue(key, out var text)) text = value.ToString(CultureInfo.InvariantCulture);
        if (UiKit.InputText(label + "##" + key, ref text, 24))
        {
            numberInputs[key] = text;
            if (TryId(text, out var parsed) && parsed <= max) { invalidNumbers.Remove(key); set(parsed); dirty = true; }
            else invalidNumbers.Add(key);
        }
        if (invalidNumbers.Contains(key)) ImGui.TextColored(Styling.AccentRose, "Invalid ID");
        else ImGui.TextDisabled($"{value} / 0x{value:X}");
    }

    private void SecondsInput(string label, double value, Action<double> set)
    {
        var seconds = (float)value;
        if (UiKit.InputFloat(label, ref seconds, .1f, 1, "%.2f")) { set(seconds); dirty = true; }
    }

    private void Run(Action operation)
    {
        try { error = null; operation(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or InvalidOperationException)
        { error = ex.Message; }
    }

    private static bool TryId(string text, out uint value)
    {
        var input = text.Trim();
        return input.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? uint.TryParse(input.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
            : uint.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static string CategoryName(FightCategory value) => value == FightCategory.ExtremeTrial ? "Extreme Trial" : value.ToString();
}
