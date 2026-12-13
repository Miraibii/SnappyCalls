namespace SnappyCalls.Core.Presets;

/// <summary>Builds detached read-only-origin presets from the reviewed encounter catalog.</summary>
public static class PresetFactory
{
    /// <summary>Returns newly allocated built-in profiles. Editing one cannot mutate the catalog or another call.</summary>
    /// <returns>Seven built-in profiles containing existing solver-key overrides only.</returns>
    public static IReadOnlyList<EncounterPreset> BuiltIns()
    {
        var result = new List<EncounterPreset>();
        foreach (var encounter in UltimateCatalog.Encounters)
        {
            var preset = new EncounterPreset
            {
                Id = "builtin-" + encounter.Id,
                Name = "Default - " + encounter.Name,
                EncounterId = encounter.Id,
                FightName = encounter.Name,
                TerritoryId = encounter.Territory,
                Category = FightCategory.Ultimate,
                Phases = encounter.Phases.Select(p => new PresetPhase { Id = p.Id, Name = p.Name }).ToList(),
                Rules = [],
            };
            if (encounter.Id == "umad")
            {
                preset.Phases[0].StartActionId = AnoMechP4Ids.Opener;
                preset.Phases[0].SourceBaseId = AnoMechP4Ids.Kefka;
                var forms = new (string Key, string[] Answers)[]
                {
                    ("gaze:0", ["[1st] Gaze - Look", "[1st] Gaze - Look Away"]),
                    ("gaze:1", ["[2nd] Gaze - Look", "[2nd] Gaze - Look Away"]),
                    ("inferno", ["Inferno - AOE (MOVE)", "Inferno - Donut (STAY)"]),
                    ("tsunami", ["Tsunami - Donut (STAY)", "Tsunami - AOE (MOVE)"]),
                    ("thunder", ["Thunder - REAL", "Thunder - FAKE"]),
                    ("ice", ["Ice - REAL", "Ice - FAKE"]),
                };
                foreach (var (key, answers) in forms)
                    for (int i = 0; i < answers.Length; i++)
                        preset.Rules.Add(new PresetRule
                        {
                            Id = key.Replace(':', '-') + "-" + i,
                            PhaseId = "p4",
                            Label = answers[i],
                            Trigger = PresetTriggerKind.ResolvedCall,
                            ResolvedCallId = key,
                            ExpectedResult = answers[i],
                            Text = "{default}",
                        });
            }
            else
            {
                foreach (var call in encounter.Calls)
                    preset.Rules.Add(new PresetRule
                    {
                        Id = call.Id,
                        PhaseId = call.PhaseId,
                        Label = call.Text,
                        Trigger = PresetTriggerKind.ResolvedCall,
                        ResolvedCallId = call.Id,
                        Text = "{default}"
                    });
            }
            ApplyUmadChannelLayout(preset);
            PresetValidator.ValidateOrThrow(preset, true);
            result.Add(preset);
        }
        return result.AsReadOnly();
    }

    /// <summary>Creates a detached UMAD variant: Tsunami in Party, Inferno in Shout, Gaze and elements in Yell.</summary>
    /// <returns>A detached user preset. Runtime Echo and public-channel permission still take precedence.</returns>
    public static EncounterPreset MixedChannelUmad()
    {
        var result = Clone(BuiltIns().Single(p => p.EncounterId == "umad"), "UMAD - Tsunami Party, Inferno Shout, Rest Yell");
        foreach (var rule in result.Rules)
        {
            var answer = rule.ExpectedResult ?? "";
            if (rule.ResolvedCallId is "inferno" or "tsunami")
            {
                var name = rule.ResolvedCallId == "inferno" ? "Inferno" : "Tsunami";
                rule.Text = name + " is " + (answer.Contains("AOE", StringComparison.Ordinal) ? "PUDDLE OUT" : "DONUT IN") + " {set}";
                rule.Output = rule.ResolvedCallId == "tsunami" ? PresetOutput.Party : PresetOutput.Shout;
            }
            else if (rule.ResolvedCallId is "thunder" or "ice")
            {
                rule.Text = (answer.EndsWith("REAL", StringComparison.Ordinal) ? "REAL " : "FAKE ") +
                    (rule.ResolvedCallId == "thunder" ? "Lightning (Lines)" : "Ice (Cones)");
                rule.Output = PresetOutput.Yell;
            }
            else if (rule.ResolvedCallId is "gaze:0" or "gaze:1")
                rule.Output = PresetOutput.Yell;
        }
        PresetValidator.ValidateOrThrow(result);
        return result;
    }

    /// <summary>Changes only the six UMAD resolved-call destinations; custom triggers, text and mute flags are preserved.</summary>
    /// <param name="preset">A detached UMAD document to update. Other fights are left unchanged.</param>
    /// <returns>True when at least one route changed.</returns>
    public static bool ApplyUmadChannelLayout(EncounterPreset preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        if (preset.EncounterId != "umad" || preset.TerritoryId != 1363) return false;
        var changed = false;
        foreach (var rule in preset.Rules.Where(r => r.Trigger == PresetTriggerKind.ResolvedCall))
        {
            PresetOutput? route = rule.ResolvedCallId switch
            {
                "tsunami" => PresetOutput.Party,
                "inferno" => PresetOutput.Shout,
                "gaze:0" or "gaze:1" or "thunder" or "ice" => PresetOutput.Yell,
                _ => null,
            };
            if (route.HasValue && rule.Output != route.Value) { rule.Output = route.Value; changed = true; }
        }
        return changed;
    }

    /// <summary>Deep-copies a profile for staging without changing its identity.</summary>
    /// <param name="preset">Validated source profile.</param>
    /// <returns>A detached profile with the original identity.</returns>
    public static EncounterPreset Copy(EncounterPreset preset) => PresetCodec.Deserialize(PresetCodec.Export(preset), true);

    /// <summary>Creates a detached editable user copy and gives it a new identity.</summary>
    /// <param name="preset">Validated source profile.</param>
    /// <param name="name">Optional new profile display name.</param>
    /// <returns>A new user profile; it does not change or save the source.</returns>
    public static EncounterPreset Clone(EncounterPreset preset, string? name = null)
    {
        var result = Copy(preset);
        result.Id = NewUserId();
        result.Name = name ?? (preset.Name.Length <= 93 ? preset.Name + " (copy)" : preset.Name[..93] + " (copy)");
        PresetValidator.ValidateOrThrow(result);
        return result;
    }

    internal static string NewUserId() => "user-" + Guid.NewGuid().ToString("N");
}
