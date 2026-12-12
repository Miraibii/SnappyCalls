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
internal sealed class PresetEditorUi(PresetWorkspace workspace, Action onChanged)
{
    private EncounterPreset? draft;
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

    internal void Draw(bool locked, uint territory, string territoryName)
    {
        if (!initialized)
        {
            initialized = true;
            var initial = workspace.ActiveForTerritory(territory) ?? workspace.All.FirstOrDefault();
            if (initial != null) SetDraft(initial);
        }
        if (locked) UiKit.Note("Live editing is locked. You can inspect and edit a draft; save it after combat or practice.", true);
        DrawSelectors(territory, locked);
        if (error != null) UiKit.Note(error, true);
        if (workspace.LastError != null) UiKit.Note(workspace.LastError, true);
        if (notice != null) UiKit.Note(notice);
        if (draft == null)
        {
            UiKit.Note("No preset in this category yet. Create a fight or import a JSON preset below.");
            DrawNewFight(locked, territory, territoryName);
            DrawImport(locked);
            return;
        }
        var readOnly = workspace.IsBuiltIn(draft.Id) || draft.IsBuiltIn;
        var errors = PresetValidator.Validate(draft, allowBuiltIn: readOnly);
        ImGui.Spacing();
        DrawPresetActions(locked, readOnly, errors);
        if (readOnly) UiKit.Note("Built-in template · Clone preset to edit its callouts.");
        else ImGui.TextColored(dirty ? Styling.AccentGlow : Styling.TextSecondary, dirty ? "Unsaved draft" : "Saved user preset");
        if (errors.Count > 0 || invalidNumbers.Count > 0)
        {
            if (ImGui.CollapsingHeader("Validation issues (" + (errors.Count + invalidNumbers.Count) + ")"))
            {
                foreach (var item in errors) UiKit.Note(item, true);
                if (invalidNumbers.Count > 0) UiKit.Note("A numeric ID is invalid. Use decimal or a 0x-prefixed hex ID.", true);
            }
        }
        UiKit.Segments("PresetWorkspaceSections", ["Callouts", "Fight & preset", "Import / Export"], ref editorSection);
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
            UiKit.Note("Names organize your presets. A phase start cast controls when its timeline begins.");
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
            ImGui.TextDisabled($"Territory {draft.TerritoryId} · {draft.EncounterId}");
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
        var wide = ImGui.GetContentRegionAvail().X >= 740 * ImGuiHelpers.GlobalScale;
        if (ImGui.BeginTable("PresetSelectors", wide ? 3 : 1, ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableNextColumn();
            if (UiKit.BeginCombo("Category", CategoryName(category)))
            {
                foreach (var value in Enum.GetValues<FightCategory>())
                    if (ImGui.Selectable(CategoryName(value), category == value))
                    {
                        if (!CanSwitchDraft()) continue;
                        category = value;
                        var first = workspace.All.FirstOrDefault(p => p.Category == category);
                        if (first != null) SetDraft(first); else ClearDraft();
                    }
                ImGui.EndCombo();
            }

            ImGui.TableNextColumn();
            var fights = workspace.All.Where(p => p.Category == category).GroupBy(p => p.EncounterId).ToArray();
            if (UiKit.BeginCombo("Fight", draft?.FightName ?? "Choose fight"))
            {
                foreach (var fight in fights)
                {
                    var first = fight.First();
                    if (ImGui.Selectable(first.FightName + "##" + first.EncounterId, draft?.EncounterId == first.EncounterId) && CanSwitchDraft())
                        SetDraft(fight.FirstOrDefault(p => workspace.ActiveForTerritory(p.TerritoryId)?.Id == p.Id) ?? first);
                }
                ImGui.EndCombo();
            }

            ImGui.TableNextColumn();
            if (UiKit.BeginCombo("Preset", draft?.Name ?? "Choose preset"))
            {
                foreach (var preset in workspace.All.Where(p => p.Category == category && p.EncounterId == draft?.EncounterId))
                    if (ImGui.Selectable(preset.Name + (preset.IsBuiltIn ? " [built-in]" : "") + "##" + preset.Id, draft?.Id == preset.Id) && CanSwitchDraft()) SetDraft(preset);
                ImGui.EndCombo();
            }
            ImGui.EndTable();
        }
        if (UiKit.Button("Current fight"))
        {
            if (!CanSwitchDraft()) return;
            var current = workspace.ActiveForTerritory(territory);
            if (current != null) SetDraft(current);
            else notice = "No preset for the current territory. Use Create fight below.";
        }
        if (draft != null)
        {
            ImGui.BeginDisabled(locked || dirty || !workspace.All.Any(p => p.Id == draft.Id));
            if (UiKit.Button("Activate preset"))
            {
                if (workspace.Select(draft.Id)) { notice = "Preset selected. Enable the fight under Encounters for live use."; onChanged(); }
            }
            ImGui.EndDisabled();
            if (workspace.ActiveForTerritory(draft.TerritoryId)?.Id == draft.Id) { ImGui.SameLine(); ImGui.TextDisabled("Active preset"); }
        }
    }

    private void DrawNewFight(bool locked, uint territory, string territoryName)
    {
        if (!ImGui.CollapsingHeader("Create fight in " + CategoryName(category))) return;
        ImGui.BeginDisabled(locked || dirty);
        if (UiKit.Button("Use current territory"))
        { newTerritory = territory.ToString(CultureInfo.InvariantCulture); newFightName = territoryName; }
        UiKit.InputText("New fight name", ref newFightName, 128);
        UiKit.InputText("Territory ID (decimal or 0x hex)", ref newTerritory, 24);
        if (UiKit.Button("Create fight and preset"))
        {
            if (!TryId(newTerritory, out var id) || id == 0) error = "Enter a nonzero territory ID.";
            else if (string.IsNullOrWhiteSpace(newFightName)) error = "Enter a fight name.";
            else Run(() =>
            {
                var created = workspace.AddFight(category, newFightName.Trim(), id);
                if (created != null) { SetDraft(created); onChanged(); notice = "Fight created. Add phase anchors and callout rules; live output stays governed by the master and fight switches."; }
            });
        }
        ImGui.EndDisabled();
    }

    private void DrawImport(bool locked, bool expanded = false)
    {
        if (!expanded && !ImGui.CollapsingHeader("Import / Export JSON")) return;
        ImGui.TextWrapped("Import validates a detached draft with a new identity. Review it, then Save. Only data is imported; no commands or scripts are executed.");
        ImGui.BeginDisabled(locked || dirty);
        if (UiKit.Button("Stage JSON from clipboard")) Run(() => StageImport(ImGui.GetClipboardText()));
        UiKit.InputText("Import file path", ref importPath, 1024);
        if (UiKit.Button("Read file into draft")) Run(() =>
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
        if (UiKit.Button("Copy draft JSON")) Run(() => { ImGui.SetClipboardText(workspace.Export(draft!)); notice = "Validated preset JSON copied."; });
        ImGui.SameLine();
        if (UiKit.Button("Export draft to new file")) Run(() =>
        {
            var path = workspace.ExportFile(draft!);
            if (path != null) { notice = "Exported: " + path; ImGui.SetClipboardText(path); }
        });
        ImGui.EndDisabled();
    }

    private void DrawPresetActions(bool locked, bool readOnly, List<string> errors)
    {
        if (draft?.EncounterId == "umad")
        {
            ImGui.BeginDisabled(locked || dirty);
            if (UiKit.Button("Create Puddles / Lines / Cones preset"))
            {
                SetDraft(PresetFactory.MixedChannelUmad()); dirty = true;
                notice = "New draft: Inferno/Tsunami use Shout, Lightning/Ice use Yell. Review and Save. Enable shared output and preset Yell/Shout permission on Overview for public output.";
            }
            ImGui.EndDisabled();
        }
        ImGui.BeginDisabled(locked);
        if (UiKit.Button("Clone preset")) Run(() =>
        {
            var clone = workspace.Clone(draft!);
            if (clone != null) { SetDraft(clone); onChanged(); }
        });
        ImGui.SameLine();
        ImGui.BeginDisabled(readOnly || !dirty || errors.Count > 0 || invalidNumbers.Count > 0);
        if (UiKit.Button("Save draft")) Run(() =>
        {
            if (workspace.Save(draft!)) { dirty = false; error = null; notice = "Preset saved. Preview changes before Party use."; onChanged(); }
        });
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (UiKit.Button("Discard draft changes"))
        {
            var original = workspace.All.FirstOrDefault(p => p.Id == draft!.Id);
            if (original != null) SetDraft(original); else ClearDraft();
        }
    }

    private void DrawRuleList(bool readOnly)
    {
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##RuleSearch", "Search phase, rule or ID", ref search, 100);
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
        if (UiKit.Toggle("Enable phase output", ref enabled)) { phase.Enabled = enabled; dirty = true; }
        var name = phase.Name;
        if (UiKit.InputText("Phase name", ref name, 96)) { phase.Name = name; dirty = true; }
        IdInput("Phase start cast ID", phase.Id + "/anchor", phase.StartActionId, n => phase.StartActionId = n);
        IdInput("Anchor actor BaseId", phase.Id + "/source", phase.SourceBaseId, n => phase.SourceBaseId = n);
        ImGui.TextWrapped("An observed matching cast sets phase time zero. Labels alone do not detect a phase. The first unanchored phase begins at pull start.");
        ImGui.BeginDisabled(draft.Phases.Count <= 1);
        if (UiKit.Button("Remove phase and its callouts from draft"))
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
        PresetOutput.Inherit => "Inherit live/practice output",
        PresetOutput.Echo => "Echo (only you)",
        PresetOutput.Party => "Party /p",
        PresetOutput.Yell => "Yell /yell (default yellow)",
        PresetOutput.Shout => "Shout /shout (default orange)",
        _ => "Unknown",
    };

    private void DrawRuleEditor()
    {
        var rule = draft!.Rules.FirstOrDefault(r => r.Id == ruleId);
        if (rule == null) { ImGui.TextDisabled("Select a callout on the left to edit its condition and text."); return; }
        var enabled = rule.Enabled;
        if (UiKit.Toggle("Enable callout", ref enabled)) { rule.Enabled = enabled; dirty = true; }
        var label = rule.Label;
        if (UiKit.InputText("Mechanic label", ref label, 128)) { rule.Label = label; dirty = true; }
        if (UiKit.BeginCombo("Phase", draft.Phases.FirstOrDefault(p => p.Id == rule.PhaseId)?.Name ?? rule.PhaseId))
        {
            foreach (var phase in draft.Phases)
                if (ImGui.Selectable(phase.Name + "##to-" + phase.Id, rule.PhaseId == phase.Id)) { rule.PhaseId = phase.Id; phaseId = phase.Id; dirty = true; }
            ImGui.EndCombo();
        }
        var text = rule.Text;
        if (UiKit.InputText("Callout text", ref text, 400)) { rule.Text = text; dirty = true; }
        UiKit.Note("{default} keeps the answer. UMAD set calls also support {set} for the observed 1st/2nd set.");
        if (UiKit.BeginCombo("Destination", OutputLabel(rule.Output)))
        {
            foreach (var output in Enum.GetValues<PresetOutput>())
                if (ImGui.Selectable(OutputLabel(output), rule.Output == output)) { rule.Output = output; dirty = true; }
            ImGui.EndCombo();
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Inherit follows live/practice output. Echo stays private. Yell/Shout require the public-channel option and shared output. Chat colors can be customized in FFXIV.");
        ImGui.Separator();
        ImGui.TextUnformatted("Text preview (never sent)");
        ImGui.TextWrapped(PresetResolver.Render(rule.Text, rule.ExpectedResult ?? rule.Label, 1) ?? "Invalid message template");
        if (rule.Text.Contains("{set}", StringComparison.Ordinal)) ImGui.TextDisabled("Preview shows set 1. Live output uses the observed set.");
        if (ImGui.CollapsingHeader("Trigger conditions and timing"))
        {
            if (UiKit.BeginCombo("Trigger", rule.Trigger.ToString()))
            {
                foreach (var trigger in Enum.GetValues<PresetTriggerKind>())
                    if (ImGui.Selectable(trigger.ToString(), rule.Trigger == trigger))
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
                    ImGui.TextWrapped("Changes an existing computed answer. It does not replace the UMAD Real/Fake solver. Keep separate original-answer conditions for REAL and FAKE.");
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
                    ImGui.TextWrapped("Scheduled entries are expected, not observed. They need a reliable pull/phase anchor and cannot predict an unknown random mechanic.");
                    break;
            }
            if (rule.Trigger != PresetTriggerKind.ResolvedCall)
                SecondsInput(rule.Trigger == PresetTriggerKind.Timeline ? "Time offset (negative = advance warning)" : "Delay after observation (seconds)", rule.OffsetSeconds, n => rule.OffsetSeconds = n);
        }
        if (UiKit.Button("Remove this callout from draft"))
        { draft.Rules.Remove(rule); invalidNumbers.RemoveWhere(k => k.StartsWith(rule.Id + "/", StringComparison.Ordinal)); ruleId = null; dirty = true; }
    }

    internal void OpenEvent(TimelineEvent observed, uint territory, string territoryName)
    {
        if (observed.RawOnly) { notice = "Raw / unresolved marker IDs cannot be used as normalized rule triggers."; return; }
        if (dirty && draft?.TerritoryId != territory) { notice = "Save or discard the current draft before creating a rule for another fight."; return; }
        var selected = workspace.ActiveForTerritory(territory);
        var target = dirty && draft != null ? workspace.DraftCopy(draft) : selected == null ? new EncounterPreset { Name = territoryName + " custom", FightName = territoryName, Category = category, TerritoryId = territory, EncounterId = "territory-" + territory }
            : selected.IsBuiltIn ? PresetFactory.Clone(selected) : workspace.DraftCopy(selected);
        if (observed.Kind == TimelineEventKind.ResolvedCall)
        {
            var existing = target.Rules.FirstOrDefault(r => r.Trigger == PresetTriggerKind.ResolvedCall && r.ResolvedCallId == observed.CallId && r.ExpectedResult == observed.Name)
                ?? target.Rules.FirstOrDefault(r => r.Trigger == PresetTriggerKind.ResolvedCall && r.ResolvedCallId == observed.CallId && r.ExpectedResult == null);
            if (existing != null)
            {
                SetDraft(target); ruleId = existing.Id; phaseId = existing.PhaseId; dirty = true;
                notice = "Existing computed-answer rule selected in a detached draft. Edit its text, then Save outside combat.";
                return;
            }
        }
        var phase = target.Phases.FirstOrDefault(p => p.Id == observed.PhaseId) ?? target.Phases.First();
        var rule = new PresetRule
        {
            PhaseId = phase.Id,
            Label = observed.Name,
            Text = observed.Name,
            Trigger = observed.Kind switch { TimelineEventKind.CastStart => PresetTriggerKind.CastStart, TimelineEventKind.StatusGain => PresetTriggerKind.StatusGain, TimelineEventKind.Marker => PresetTriggerKind.Marker, _ => PresetTriggerKind.ResolvedCall },
            SourceBaseId = observed.SourceBaseId,
            ActionId = observed.Kind == TimelineEventKind.CastStart ? observed.Id : 0,
            StatusId = observed.Kind == TimelineEventKind.StatusGain ? observed.Id : 0,
            StatusParam = observed.Kind == TimelineEventKind.StatusGain ? observed.Param : null,
            MarkerId = observed.Kind == TimelineEventKind.Marker ? observed.Id : 0,
            ResolvedCallId = observed.CallId,
            ExpectedResult = observed.Kind == TimelineEventKind.ResolvedCall ? observed.Name : null,
        };
        target.Rules.Add(rule); SetDraft(target); ruleId = rule.Id; phaseId = phase.Id; dirty = true;
        notice = "Observed event copied into a detached draft. Check phase, IDs and text, then Save outside combat.";
    }

    private void StageImport(string json)
    {
        var imported = PresetCodec.Import(json);
        SetDraft(imported); dirty = true; notice = "Validated import staged with a new identity. Review and Save to keep it.";
    }

    private void SetDraft(EncounterPreset preset)
    {
        initialized = true;
        draft = workspace.DraftCopy(preset); category = draft.Category;
        phaseId = draft.Phases.FirstOrDefault()?.Id; ruleId = draft.Rules.FirstOrDefault()?.Id;
        if (ruleId != null) phaseId = draft.Rules[0].PhaseId;
        dirty = false; error = null; notice = null; numberInputs.Clear(); invalidNumbers.Clear();
    }

    private void ClearDraft() { draft = null; phaseId = ruleId = null; dirty = false; numberInputs.Clear(); invalidNumbers.Clear(); }

    private bool CanSwitchDraft()
    {
        if (!dirty) return true;
        notice = "Unsaved draft kept. Save it or choose Discard draft changes before switching.";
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
