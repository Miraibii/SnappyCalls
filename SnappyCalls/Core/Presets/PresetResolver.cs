namespace SnappyCalls.Core.Presets;

/// <summary>Changes only the text, mute flag and requested route of an already resolved answer.</summary>
public static class PresetResolver
{
    /// <summary>Resolves an exact result override before a key-wide override. No matching rule preserves the original answer.</summary>
    /// <param name="preset">Validated active preset.</param>
    /// <param name="callId">Existing solver call key.</param>
    /// <param name="originalText">Existing solver answer; never replaced with guessed truth.</param>
    /// <param name="now">Current finite nonnegative pull time in seconds.</param>
    /// <param name="setNumber">Observed UMAD set 1 or 2; zero means unknown and cannot expand {set}.</param>
    /// <returns>Plain output selection; this method never sends chat.</returns>
    public static PresetResolution Resolve(EncounterPreset preset, string callId, string originalText, double now, int setNumber = 0)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (!double.IsFinite(now) || now < 0 || !PresetValidator.IsSafeMessage(originalText, false)) return new(false, "", PresetOutput.Inherit, "");
        var candidates = (preset.Rules ?? []).Where(r => r != null && r.Trigger == PresetTriggerKind.ResolvedCall && r.ResolvedCallId == callId).ToArray();
        var matched = candidates.FirstOrDefault(r => r.ExpectedResult != null && r.ExpectedResult == originalText)
            ?? candidates.FirstOrDefault(r => r.ExpectedResult == null);
        if (matched == null)
        {
            var catalogPhase = UltimateCatalog.Find(preset.EncounterId)?.Calls.FirstOrDefault(c => c.Id == callId)?.PhaseId;
            if (catalogPhase != null && (preset.Phases ?? []).Any(p => p.Id == catalogPhase && !p.Enabled))
                return new(false, "", PresetOutput.Inherit, "");
            // A muted known phase must also mute an unfamiliar answer variant for that same solver key.
            var anyPhaseEnabled = candidates.Length == 0 || candidates.Any(r => (preset.Phases ?? []).Any(p => p.Id == r.PhaseId && p.Enabled));
            return new(anyPhaseEnabled, originalText, PresetOutput.Inherit, "");
        }
        if (!matched.Enabled || !(preset.Phases ?? []).Any(p => p.Id == matched.PhaseId && p.Enabled))
            return new(false, "", matched.Output, matched.Id);
        var rendered = RenderRule(preset, matched, originalText, setNumber);
        return new(rendered != null, rendered ?? "", matched.Output, matched.Id);
    }

    /// <summary>Expands {default} and an explicitly observed {set}, then validates the final bounded message.</summary>
    /// <param name="template">Configured message template.</param>
    /// <param name="defaultText">Resolved mechanic answer or observed event label.</param>
    /// <param name="setNumber">Observed set number, or zero when unavailable.</param>
    /// <returns>Plain output text, or null if either input or the expanded result is invalid.</returns>
    public static string? Render(string template, string defaultText, int setNumber = 0, string? areaName = null)
    {
        if (!PresetValidator.IsSafeMessage(template, true) || !PresetValidator.IsSafeMessage(defaultText, false)) return null;
        var result = template.Replace("{default}", defaultText, StringComparison.Ordinal);
        if (setNumber is 1 or 2) result = result.Replace("{set}", setNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        if (areaName != null)
        {
            if (!PresetValidator.IsSafeMessage(areaName, false)) return null;
            result = result.Replace("{area}", areaName, StringComparison.Ordinal);
        }
        return PresetValidator.IsSafeMessage(result, false) ? result : null;
    }

    /// <summary>Expands one rule with its named diagram target; does not compute a safe zone.</summary>
    public static string? RenderRule(EncounterPreset preset, PresetRule rule, string defaultText, int setNumber = 0)
        => Render(rule.Text, defaultText, setNumber, preset.Arena?.Areas.FirstOrDefault(a => a.Id == rule.TargetAreaId)?.Name);
}
