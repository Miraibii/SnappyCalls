using System.Globalization;
using System.Text;

namespace SnappyCalls.Core.Presets;

/// <summary>Validates data-only profiles before they may enter saved or live configuration.</summary>
public static class PresetValidator
{
    /// <summary>Returns all validation errors. Validation never changes its input.</summary>
    /// <param name="preset">Profile to validate.</param>
    /// <param name="allowBuiltIn">True only for trusted application-generated profiles or copies.</param>
    /// <returns>Empty when the profile is valid.</returns>
    public static List<string> Validate(EncounterPreset? preset, bool allowBuiltIn = false)
    {
        var errors = new List<string>();
        if (preset == null) { errors.Add("Preset must be an object."); return errors; }
        if (preset.Version != 1) errors.Add("Unsupported preset schema; expected Version 1.");
        var areaIds = new HashSet<string>();
        if (preset.Arena != null)
        {
            if (preset.Arena.Areas == null || preset.Arena.Areas.Count > 64) errors.Add("Arena requires at most 64 areas.");
            else foreach (var area in preset.Arena.Areas)
            {
                if (area == null) { errors.Add("Arena areas cannot be null."); continue; }
                Identifier(area.Id, "Area.Id"); Label(area.Name, "Area.Name", 80);
                if (!areaIds.Add(area.Id)) errors.Add("Duplicate area Id: " + area.Id);
                if (!IsSafeMessage(area.Name, false)) errors.Add("Area names must be plain callout text.");
                if (!float.IsFinite(area.X) || !float.IsFinite(area.Y) || Math.Abs(area.X) > 1 || Math.Abs(area.Y) > 1 ||
                    !float.IsFinite(area.RadiusX) || !float.IsFinite(area.RadiusY) || area.RadiusX is < .02f or > 1 || area.RadiusY is < .02f or > 1)
                    errors.Add("Area position must be within -1..1 and size within .02..1.");
            }
        }
        Identifier(preset.Id, "Id"); Identifier(preset.EncounterId, "EncounterId");
        if (!allowBuiltIn && preset.IsBuiltIn) errors.Add("The builtin identity namespace cannot be saved as a user preset.");
        Label(preset.Name, "Name", 100); Label(preset.FightName, "FightName", 160);
        if (!Enum.IsDefined(preset.Category)) errors.Add("Category is unknown.");
        if (preset.TerritoryId is 0 or > ushort.MaxValue) errors.Add("TerritoryId must be in 1..65535.");
        if (preset.Phases == null || preset.Phases.Count is 0 or > 32) errors.Add("Phases must contain 1..32 entries.");
        if (preset.Rules == null || preset.Rules.Count > 512) errors.Add("Rules must contain at most 512 entries.");
        if (preset.Phases == null || preset.Rules == null || preset.Phases.Count is 0 or > 32 || preset.Rules.Count > 512) return errors;
        var phases = new Dictionary<string, (PresetPhase Phase, int Index)>();
        var anchors = new HashSet<(uint Action, uint Source)>();
        for (int i = 0; i < preset.Phases.Count; i++)
        {
            var phase = preset.Phases[i];
            if (phase == null) { errors.Add("Phase entries cannot be null."); continue; }
            Identifier(phase.Id, "Phase.Id"); Label(phase.Name, "Phase.Name", 100);
            if (!string.IsNullOrEmpty(phase.Id) && !phases.TryAdd(phase.Id, (phase, i))) errors.Add("Duplicate phase Id: " + phase.Id);
            if (phase.StartActionId != 0 && !anchors.Add((phase.StartActionId, phase.SourceBaseId)))
                errors.Add("Two phases cannot use the same cast/source anchor; the transition would be ambiguous.");
            if (phase.StartActionId != 0 && phase.SourceBaseId == 0) errors.Add("A phase cast anchor requires SourceBaseId.");
            if (phase.StartActionId == 0 && phase.SourceBaseId != 0) errors.Add("A phase SourceBaseId requires StartActionId.");
        }
        var ids = new HashSet<string>();
        var resolved = new HashSet<(string Key, string? Answer)>();
        foreach (var rule in preset.Rules)
        {
            if (rule == null) { errors.Add("Rule entries cannot be null."); continue; }
            if (rule.TargetAreaId != null && !areaIds.Contains(rule.TargetAreaId)) errors.Add("Callout references an unknown arena area.");
            if (rule.Text?.Contains("{area}", StringComparison.Ordinal) == true && rule.TargetAreaId == null)
                errors.Add("Choose an arena target for {area}.");
            Identifier(rule.Id, "Rule.Id"); Identifier(rule.PhaseId, "Rule.PhaseId"); Label(rule.Label, "Rule.Label", 160);
            if (!string.IsNullOrEmpty(rule.Id) && !ids.Add(rule.Id)) errors.Add("Duplicate rule Id: " + rule.Id);
            if (!phases.TryGetValue(rule.PhaseId ?? "", out var phase)) errors.Add("Rule references an unknown phase: " + rule.PhaseId);
            if (!Enum.IsDefined(rule.Trigger)) errors.Add("Rule trigger is unknown.");
            if (!Enum.IsDefined(rule.Output)) errors.Add("Rule output is unknown.");
            if (!IsSafeMessage(rule.Text, allowDefaultToken: true)) errors.Add("Rule text must be a plain single-line message of at most 350 UTF-8 bytes; use {default}, {area}, or scoped UMAD {set}.");
            if (rule.Text?.Contains("{set}", StringComparison.Ordinal) == true &&
                (preset.EncounterId != "umad" || rule.Trigger != PresetTriggerKind.ResolvedCall || rule.ResolvedCallId is not ("gaze:0" or "gaze:1" or "inferno" or "tsunami")))
                errors.Add("The {set} token requires a resolved UMAD Gaze/Inferno/Tsunami call with an observed set number.");
            if (rule.ExpectedResult != null && !IsSafeMessage(rule.ExpectedResult, false)) errors.Add("ExpectedResult must be a plain single-line original answer.");
            if (!double.IsFinite(rule.AtSeconds) || rule.AtSeconds < 0 || rule.AtSeconds > 7200) errors.Add("AtSeconds must be finite and in 0..7200.");
            if (!double.IsFinite(rule.OffsetSeconds) || rule.OffsetSeconds < -300 || rule.OffsetSeconds > 300) errors.Add("OffsetSeconds must be finite and in -300..300.");
            if (rule.Trigger != PresetTriggerKind.Timeline && rule.OffsetSeconds < 0) errors.Add("An observed event cannot trigger before it is known; negative offsets are timeline-only.");
            if (rule.Trigger == PresetTriggerKind.Timeline && (rule.AtSeconds + rule.OffsetSeconds < 0 || rule.AtSeconds + rule.OffsetSeconds > 7200))
                errors.Add("Timeline effective time must be in 0..7200 seconds from phase zero.");
            if (rule.Trigger != PresetTriggerKind.Timeline && rule.AtSeconds != 0) errors.Add("AtSeconds is only used by Timeline rules.");
            if (rule.Trigger != PresetTriggerKind.ResolvedCall && (!string.IsNullOrEmpty(rule.ResolvedCallId) || rule.ExpectedResult != null))
                errors.Add("ResolvedCallId and ExpectedResult are only used by ResolvedCall rules.");
            switch (rule.Trigger)
            {
                case PresetTriggerKind.ResolvedCall:
                    Identifier(rule.ResolvedCallId, "Rule.ResolvedCallId");
                    if (rule.OffsetSeconds != 0) errors.Add("Existing solver answers must be overridden immediately, without a delayed reminder.");
                    if (!resolved.Add((rule.ResolvedCallId, rule.ExpectedResult))) errors.Add("Duplicate resolved-call selector: " + rule.ResolvedCallId);
                    break;
                case PresetTriggerKind.CastStart:
                    if (rule.ActionId == 0 || rule.SourceBaseId == 0) errors.Add("CastStart requires a nonzero ActionId and NPC SourceBaseId.");
                    break;
                case PresetTriggerKind.StatusGain:
                    if (rule.StatusId == 0) errors.Add("StatusGain requires StatusId.");
                    break;
                case PresetTriggerKind.Marker:
                    if (rule.MarkerId == 0) errors.Add("Marker requires MarkerId.");
                    break;
            }
            if (rule.Trigger != PresetTriggerKind.ResolvedCall && phase.Phase != null && phase.Index > 0 && phase.Phase.StartActionId == 0)
                errors.Add("Custom rules in later phases require an observed phase cast anchor.");
        }
        return errors;

        void Identifier(string? value, string name)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 100 || value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not '.' and not ':'))
                errors.Add(name + " must be 1..100 ASCII letters, digits, dash, underscore, dot or colon.");
        }
        void Label(string? value, string name, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value.Any(ForbiddenCharacter)) errors.Add(name + " must be a nonempty bounded single-line label.");
        }
    }

    /// <summary>Throws before invalid data can enter runtime or persistence.</summary>
    /// <param name="preset">Profile to validate.</param>
    /// <param name="allowBuiltIn">Whether trusted built-in identity is permitted.</param>
    /// <exception cref="InvalidDataException">The profile violates the schema or data limits.</exception>
    public static void ValidateOrThrow(EncounterPreset? preset, bool allowBuiltIn = false)
    {
        var errors = Validate(preset, allowBuiltIn);
        if (errors.Count != 0) throw new InvalidDataException(string.Join("\n", errors));
    }

    /// <summary>Checks an output string without executing or interpreting it as code.</summary>
    /// <param name="text">Plain message or template.</param>
    /// <param name="allowDefaultToken">Allows {default} and {set} template tokens; Validate additionally checks their rule scope.</param>
    /// <returns>True when the message is safe for the bounded single-line output bridge.</returns>
    public static bool IsSafeMessage(string? text, bool allowDefaultToken)
    {
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith('/') || text.Any(ForbiddenCharacter) || Encoding.UTF8.GetByteCount(text) > 350) return false;
        var remainder = allowDefaultToken ? text.Replace("{default}", "", StringComparison.Ordinal).Replace("{set}", "", StringComparison.Ordinal).Replace("{area}", "", StringComparison.Ordinal) : text;
        return remainder.IndexOfAny(['{', '}']) < 0;
    }

    private static bool ForbiddenCharacter(char value) => char.IsControl(value) || char.GetUnicodeCategory(value) is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
