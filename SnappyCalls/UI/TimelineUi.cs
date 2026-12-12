using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using SnappyCalls.Core.Timeline;
using Dalamud.Interface.Utility;
using SnappyCalls.UI.Atelier;

namespace SnappyCalls.UI;

// Rendering only. Creating a rule opens a detached preset draft; this class cannot send chat.
internal sealed class TimelineUi
{
    private string search = "";
    private bool showCasts = true;
    private bool showStatuses = true;
    private bool showMarkers = true;
    private bool showResolved = true;
    private bool newestFirst = true;
    private TimelineEvent? selected;

    internal void Draw(IReadOnlyList<TimelineEvent> history, IReadOnlyList<ExpectedTimelineEntry> upcoming,
        Action<TimelineEvent> addToPreset)
    {
        if (selected != null && !history.Any(e => ReferenceEquals(e, selected))) selected = null;
        UiKit.Note("Observed mechanics from this session. Select a row to inspect it or create a callout rule.");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##SearchTimeline", "Name, ID, phase or actor", ref search, 100);
        if (ImGui.CollapsingHeader("Event filters and ordering"))
        {
            UiKit.Toggle("Casts", ref showCasts);
            UiKit.Toggle("Statuses", ref showStatuses);
            UiKit.Toggle("Markers", ref showMarkers);
            UiKit.Toggle("Computed answers", ref showResolved);
            UiKit.Toggle("Newest first", ref newestFirst);
        }
        ImGui.TextDisabled($"{history.Count} observed entries · bounded history · hidden or instant events may be absent");
        var filtered = history.Where(Visible);
        if (newestFirst) filtered = filtered.Reverse();
        if (ImGui.BeginTable("ObservedTimeline", 4,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable,
            new Vector2(0, Math.Max(190, Math.Min(330, ImGui.GetContentRegionAvail().Y * .48f)))))
        {
            var s = ImGuiHelpers.GlobalScale;
            ImGui.TableSetupColumn("Time", ImGuiTableColumnFlags.WidthFixed, 90 * s);
            ImGui.TableSetupColumn("Name / mechanic", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("ID / key", ImGuiTableColumnFlags.WidthFixed, 140 * s);
            ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthFixed, 110 * s);
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableHeadersRow();
            foreach (var entry in filtered)
            {
                ImGui.TableNextRow(); ImGui.TableSetColumnIndex(0);
                if (ImGui.Selectable(Time(entry.TimeSincePull) + "##event-" + entry.Sequence,
                    selected?.Sequence == entry.Sequence && selected.TimeSincePull == entry.TimeSincePull,
                    ImGuiSelectableFlags.SpanAllColumns)) selected = entry;
                ImGui.TableSetColumnIndex(1); ImGui.TextUnformatted(entry.Name + (entry.ObservedLate ? " [late]" : ""));
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(entry.Name);
                ImGui.TableSetColumnIndex(2); ImGui.TextUnformatted(IdLabel(entry));
                ImGui.TableSetColumnIndex(3); ImGui.TextUnformatted(entry.Kind.ToString());
            }
            ImGui.EndTable();
        }
        if (selected != null)
        {
            ImGui.Separator();
            ImGui.TextColored(Styling.AccentGlow, selected.Name);
            ImGui.TextWrapped($"Observed {selected.Kind} | pull {Time(selected.TimeSincePull)} | phase {selected.PhaseId} at {Time(selected.TimeSincePhase)} | occurrence {selected.Occurrence}");
            ImGui.TextWrapped($"ID {IdLabel(selected)} | source BaseId {selected.SourceBaseId} (0x{selected.SourceBaseId:X}) | actor entity 0x{selected.SourceEntityId:X}");
            if (selected.Param.HasValue) ImGui.TextUnformatted($"Status parameter: {selected.Param.Value} / 0x{selected.Param.Value:X}");
            if (selected.RawId.HasValue && selected.RawId != selected.Id) ImGui.TextUnformatted($"Original marker ID: {selected.RawId.Value} / 0x{selected.RawId.Value:X}");
            if (selected.CastDuration > 0) ImGui.TextUnformatted($"Cast duration: {selected.CastDuration:F2}s");
            if (selected.ObservedLate) ImGui.TextColored(Styling.AccentRose, "First observed after it had already started; early callout timing cannot be inferred from this row.");
            if (selected.RawOnly) ImGui.TextWrapped("Raw / unresolved marker: inspect its ID here; a verified normalization is required before it can trigger a preset rule.");
            ImGui.BeginDisabled(selected.RawOnly);
            if (UiKit.Button("Create preset rule from this event")) addToPreset(selected);
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (UiKit.Button("Copy event details"))
                ImGui.SetClipboardText($"{selected.Kind} {IdLabel(selected)} | {selected.Name} | pull={selected.TimeSincePull.ToString("F3", CultureInfo.InvariantCulture)}s | phase={selected.PhaseId} | BaseId={selected.SourceBaseId} | param={selected.Param?.ToString() ?? "none"}");
        }
        ImGui.Separator();
        ImGui.TextUnformatted("Expected timeline — selected preset");
        if (upcoming.Count == 0) ImGui.TextDisabled("No scheduled entries. Event-based callouts do not reveal future encounter mechanics.");
        foreach (var entry in upcoming.Take(24))
        {
            var label = entry.IsCurrentPhase ? $"Expected at pull {Time(entry.DueAtPullSeconds)}" : $"Expected in phase {entry.PhaseId} at {Time(entry.AtSeconds)} (waiting for phase anchor)";
            ImGui.TextColored(Styling.AccentGlow, label + " · " + entry.Label);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(entry.Text);
        }
    }

    private bool Visible(TimelineEvent entry)
    {
        if (entry.Kind == TimelineEventKind.CastStart && !showCasts || entry.Kind == TimelineEventKind.StatusGain && !showStatuses ||
            entry.Kind == TimelineEventKind.Marker && !showMarkers || entry.Kind == TimelineEventKind.ResolvedCall && !showResolved) return false;
        if (search.Length == 0) return true;
        return (entry.Name + " " + entry.Id + " " + $"0x{entry.Id:X}" + " " + entry.CallId + " " + entry.PhaseId + " " + entry.SourceBaseId)
            .Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private static string IdLabel(TimelineEvent entry) => entry.Kind == TimelineEventKind.ResolvedCall
        ? entry.CallId.Length > 0 ? entry.CallId : "computed"
        : $"0x{entry.Id:X} / {entry.Id}";

    private static string Time(double seconds) => !double.IsFinite(seconds) ? "—"
        : $"{(seconds < 0 ? "−" : "")}{Math.Floor(Math.Abs(seconds) / 60):00}:{Math.Abs(seconds) % 60:00.000}";
}
