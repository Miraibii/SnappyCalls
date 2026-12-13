using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using SnappyCalls.Core.Presets;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI;

// Detached strategy diagram only. No world coordinates, actor reads or chat dispatch.
internal sealed class ArenaEditorUi
{
    private string? ownerId;
    private string? selectedId;
    private string? draggedId;
    private Vector2 dragOffset;

    internal bool Draw(EncounterPreset preset)
    {
        if (ownerId != preset.Id) { ownerId = preset.Id; selectedId = draggedId = null; }
        if (preset.Arena == null)
        {
            if (!UiKit.Button("Create arena")) return false;
            preset.Arena = new();
            return true;
        }
        var arena = preset.Arena;
        var changed = false;
        var round = arena.Round;
        if (UiKit.Toggle("Round arena", ref round)) { arena.Round = round; changed = true; }
        ImGui.BeginDisabled(arena.Areas.Count >= 64);
        if (UiKit.Button("Add area"))
        {
            var area = new PresetArenaArea(); arena.Areas.Add(area); selectedId = area.Id; changed = true;
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if (UiKit.Button("Select area")) ImGui.OpenPopup("ArenaAreas");
        if (ImGui.BeginPopup("ArenaAreas"))
        {
            foreach (var area in arena.Areas)
                if (ImGui.Selectable(area.Name + "##" + area.Id, area.Id == selectedId)) selectedId = area.Id;
            ImGui.EndPopup();
        }
        var selected = arena.Areas.FirstOrDefault(a => a.Id == selectedId);
        ImGui.Spacing();
        var scale = ImGuiHelpers.GlobalScale;
        var size = MathF.Max(1, MathF.Min(340 * scale, ImGui.GetContentRegionAvail().X));
        var origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("ArenaCanvas", new Vector2(size));
        var clicked = ImGui.IsItemClicked();
        var active = ImGui.IsItemActive();
        UiKit.Hint("North is up. Click an area to select it; drag it to move. These are strategy targets, not automatically detected safe zones.");
        var center = origin + new Vector2(size / 2);
        var radius = size * .42f;
        if (clicked)
        {
            var point = (ImGui.GetIO().MousePos - center) / radius;
            var hit = arena.Areas.LastOrDefault(a => a.Round
                ? Vector2.Distance(point, new(a.X, a.Y)) <= a.RadiusX
                : Math.Abs(point.X - a.X) <= a.RadiusX && Math.Abs(point.Y - a.Y) <= a.RadiusY);
            if (hit != null) selectedId = hit.Id;
            draggedId = hit?.Id;
            dragOffset = hit == null ? Vector2.Zero : point - new Vector2(hit.X, hit.Y);
            selected = arena.Areas.FirstOrDefault(a => a.Id == selectedId);
        }
        if (!active) draggedId = null;
        var dragged = arena.Areas.FirstOrDefault(a => a.Id == draggedId);
        if (dragged != null && active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            var point = (ImGui.GetIO().MousePos - center) / radius - dragOffset;
            dragged.X = Math.Clamp(point.X, -1, 1); dragged.Y = Math.Clamp(point.Y, -1, 1); changed = true;
        }
        var draw = ImGui.GetWindowDrawList();
        var border = ImGui.GetColorU32(Styling.TextDim);
        var accent = ImGui.GetColorU32(Styling.AccentGlow);
        var fill = ImGui.GetColorU32(Styling.WithAlpha(Styling.AccentGlow, .15f));
        draw.PushClipRect(origin, origin + new Vector2(size), true);
        if (arena.Round) draw.AddCircle(center, radius, border, 64, 2 * scale);
        else draw.AddRect(center - new Vector2(radius), center + new Vector2(radius), border);
        draw.AddLine(center - new Vector2(radius, 0), center + new Vector2(radius, 0), border);
        draw.AddLine(center - new Vector2(0, radius), center + new Vector2(0, radius), border);
        draw.AddText(origin + new Vector2(size / 2 - 4 * scale, 0), accent, "N");
        foreach (var area in arena.Areas)
        {
            var position = center + new Vector2(area.X, area.Y) * radius;
            var color = area.Id == selectedId ? accent : border;
            if (area.Round)
            {
                draw.AddCircleFilled(position, area.RadiusX * radius, fill, 40);
                draw.AddCircle(position, area.RadiusX * radius, color, 40, 2 * scale);
            }
            else
            {
                var half = new Vector2(area.RadiusX, area.RadiusY) * radius;
                draw.AddRectFilled(position - half, position + half, fill);
                draw.AddRect(position - half, position + half, color);
            }
            draw.AddText(position - ImGui.CalcTextSize(area.Name) / 2, color, area.Name);
        }
        draw.PopClipRect();
        if (selected == null) return changed;
        var name = selected.Name;
        if (UiKit.InputText("Area name", ref name, 80)) { selected.Name = name; changed = true; }
        var circular = selected.Round;
        if (UiKit.Toggle("Circle", ref circular)) { selected.Round = circular; changed = true; }
        var width = selected.RadiusX;
        if (ImGui.SliderFloat("Size##area-width", ref width, .02f, 1, "%.2f")) { selected.RadiusX = width; changed = true; }
        if (!selected.Round)
        {
            var height = selected.RadiusY;
            if (ImGui.SliderFloat("Height##area-height", ref height, .02f, 1, "%.2f")) { selected.RadiusY = height; changed = true; }
        }
        if (UiKit.Button("Delete area"))
        {
            // Preserve a rule's visible message when its named target is deleted.
            foreach (var rule in preset.Rules.Where(r => r.TargetAreaId == selected.Id))
            { rule.Text = rule.Text.Replace("{area}", selected.Name, StringComparison.Ordinal); rule.TargetAreaId = null; }
            arena.Areas.Remove(selected); selectedId = null; changed = true;
        }
        return changed;
    }
}
