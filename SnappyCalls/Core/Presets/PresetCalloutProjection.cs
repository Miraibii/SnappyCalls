namespace SnappyCalls.Core.Presets;

/// <summary>Applies validated profile text/output choices after the original observer has resolved a mechanic.</summary>
internal static class PresetCalloutProjection
{
    internal static List<RaidCallout> Apply(EncounterPreset? preset, IEnumerable<RaidCallout> calls)
    {
        if (preset == null) return calls.ToList();
        var result = new List<RaidCallout>();
        foreach (var call in calls)
        {
            var original = call.OriginalText.Length == 0 ? call.Text : call.OriginalText;
            var selection = PresetResolver.Resolve(preset, call.Key, original, call.ObservedAtSeconds, call.SetNumber);
            if (selection.Enabled) result.Add(call with { Text = selection.Text, Output = selection.Output, OriginalText = original });
        }
        return result;
    }
}

/// <summary>Transport restrictions remain authoritative over a profile's preferred destination.</summary>
internal static class PresetOutputPolicy
{
    internal static bool UseParty(PresetOutput preference, bool livePartyPermission, bool allowPublicChannels = false)
        => Enum.IsDefined(preference) && preference != PresetOutput.Echo && livePartyPermission &&
            (preference is not (PresetOutput.Yell or PresetOutput.Shout) || allowPublicChannels);

    internal static string ChannelLabel(PresetOutput output) => output switch
    {
        PresetOutput.Yell => "Yell",
        PresetOutput.Shout => "Shout",
        PresetOutput.Echo => "Echo",
        _ => "Party",
    };

    internal static string ChatCommand(PresetOutput output, string text)
    {
        if (!Enum.IsDefined(output) || output == PresetOutput.Echo || !PresetValidator.IsSafeMessage(text, false))
            throw new InvalidOperationException("Invalid shared-chat message or channel.");
        var prefix = output switch { PresetOutput.Yell => "/yell ", PresetOutput.Shout => "/shout ", _ => "/p " };
        return prefix + text;
    }

    internal static bool CanFlushCustom(bool tickCompleted, bool knownSolverPending)
        => tickCompleted && !knownSolverPending;
}
