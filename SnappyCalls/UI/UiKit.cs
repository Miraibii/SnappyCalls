using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using SnappyCalls.UI.Atelier;
using SnappyCalls.UI.Atelier.Components;

namespace SnappyCalls.UI;

internal static class UiKit
{
    internal static void Hint(string text)
    {
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    internal static bool Button(string label) => PillButton.Draw("##button-" + label, label.Split("##", 2)[0], Styling.AccentGlow, height: 30);

    internal static bool Radio(string label, bool selected) => PillButton.Draw("##radio-" + label, label,
        Styling.AccentGlow, selected ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost, height: 30);

    internal static bool Toggle(string label, ref bool value)
    {
        ImGui.PushID(label);
        var changed = ToggleSwitch.Draw("##toggle", ref value);
        ImGui.SameLine(0, 10 * ImGuiHelpers.GlobalScale);
        ImGui.TextWrapped(label.Split("##", 2)[0]);
        ImGui.PopID();
        return changed;
    }

    internal static bool InputText(string label, ref string value, int maximum)
    {
        FieldLabel(label);
        ImGui.SetNextItemWidth(-1);
        return ImGui.InputText("##field-" + label, ref value, maximum);
    }

    internal static bool InputFloat(string label, ref float value, float step, float fastStep, string format)
    {
        FieldLabel(label);
        ImGui.SetNextItemWidth(-1);
        return ImGui.InputFloat("##field-" + label, ref value, step, fastStep, format);
    }

    internal static bool BeginCombo(string label, string preview)
    {
        FieldLabel(label);
        ImGui.SetNextItemWidth(-1);
        return ImGui.BeginCombo("##field-" + label, preview);
    }

    private static void FieldLabel(string label)
    {
        ImGui.Spacing();
        ImGui.TextColored(Styling.TextSecondary, label.Split("##", 2)[0]);
    }

    internal static void Segments(string id, IReadOnlyList<string> labels, ref int selected)
    {
        ImGui.PushID(id);
        var s = ImGuiHelpers.GlobalScale;
        var left = ImGui.GetCursorPosX();
        var available = ImGui.GetContentRegionAvail().X;
        var used = 0f;
        for (var i = 0; i < labels.Count; i++)
        {
            var width = ImGui.CalcTextSize(labels[i]).X + 32 * s;
            if (i > 0 && used + width + 10 * s <= available) { ImGui.SameLine(); used += 10 * s; }
            else if (i > 0) { ImGui.SetCursorPosX(left); used = 0; }
            used += width;
            if (PillButton.Draw("##segment-" + i, labels[i], Styling.AccentGlow,
                    i == selected ? PillButton.Emphasis.Filled : PillButton.Emphasis.Ghost, height: 32)) selected = i;
        }
        ImGui.PopID();
        ImGui.Dummy(new Vector2(1, 12 * s));
    }

    internal static void Note(string text, bool warning = false)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, warning ? Styling.AccentRose : Styling.TextSecondary);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
        ImGui.Spacing();
    }

    internal static void Card(string id, string title, Action content)
    {
        var s = ImGuiHelpers.GlobalScale;
        var start = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var draw = ImGui.GetWindowDrawList();
        // Split draw channels so the measured card backdrop stays behind its contents.
        draw.ChannelsSplit(2);
        draw.ChannelsSetCurrent(1);
        ImGui.PushID(id);
        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(1, 12 * s));
        ImGui.Indent(16 * s);
        ImGui.PushItemWidth(MathF.Max(120 * s, width - 32 * s));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width - 32 * s);
        try
        {
            ImGui.TextColored(Styling.AccentGlow, title);
            ImGui.Spacing();
            content();
        }
        finally
        {
            ImGui.PopTextWrapPos(); ImGui.PopItemWidth();
            ImGui.Unindent(16 * s);
            ImGui.Dummy(new Vector2(width, 12 * s));
            ImGui.EndGroup(); ImGui.PopID();
            var end = new Vector2(start.X + width, ImGui.GetItemRectMax().Y);
            draw.ChannelsSetCurrent(0);
            Paint.Surface(draw, start, end, Styling.CardRounding * s, Styling.Surface1, Styling.WithAlpha(Styling.BorderDim, .42f));
            draw.ChannelsMerge();
        }
        ImGui.Dummy(new Vector2(1, 10 * s));
    }

    internal static void Subheading(string label)
    {
        ImGui.Spacing();
        ImGui.TextColored(Styling.AccentGlow, label);
        ImGui.Separator();
        ImGui.Spacing();
    }
}
