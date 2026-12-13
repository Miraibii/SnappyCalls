using System.Text.Json;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

namespace SnappyCalls.Live;

// UI/framework gate owner. Store writes complete validated documents before publishing new runtime data.
internal sealed class PresetWorkspace
{
    private readonly Configuration config;
    private readonly Action saveConfiguration;
    private readonly PresetStore store;
    private readonly List<EncounterPreset> builtIns;
    private List<EncounterPreset> users = [];
    private bool loadFailed;
    internal IReadOnlyList<EncounterPreset> All => builtIns.Concat(users).ToArray();
    internal string? LastError { get; private set; }
    internal string Status { get; private set; } = "Built-in presets ready";
    internal long Revision { get; private set; }

    internal PresetWorkspace(Configuration config, Action saveConfiguration)
    {
        this.config = config; this.saveConfiguration = saveConfiguration;
        builtIns = PresetFactory.BuiltIns().ToList();
        store = new(Path.Combine(Services.PluginInterface.GetPluginConfigDirectory(), "Presets"));
        try
        {
            users = store.Load(); Status = $"{builtIns.Count} built-in / {users.Count} user presets";
            UpgradeSelectedUmadChannels();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        {
            loadFailed = true; LastError = "User presets were not loaded or overwritten: " + ex.Message;
            Services.Log.Error(ex, "Preset load failed; preserving existing file.");
        }
    }

    internal bool IsBuiltIn(string id) => builtIns.Any(p => p.Id == id);

    private void UpgradeSelectedUmadChannels()
    {
        if (config.UmadChannelLayoutVersion >= 1) return;
        var selected = ActiveForTerritory(1363);
        if (selected != null && !IsBuiltIn(selected.Id))
        {
            var replacement = DraftCopy(selected);
            if (PresetFactory.ApplyUmadChannelLayout(replacement))
            {
                var candidate = users.Select(p => p.Id == replacement.Id ? replacement : p).ToList();
                store.Save(candidate); users = candidate; Revision++;
            }
        }
        config.UmadChannelLayoutVersion = 1;
        saveConfiguration();
        Status = "UMAD routes updated: Tsunami Party; Inferno Shout; Gaze/Thunder/Ice Yell";
    }
    internal EncounterPreset? ActiveForTerritory(uint territory)
    {
        if (config.ActivePresets.TryGetValue(territory, out var id))
        {
            var selected = All.FirstOrDefault(p => p.Id == id && p.TerritoryId == territory);
            if (selected != null) return selected;
        }
        return builtIns.FirstOrDefault(p => p.TerritoryId == territory) ?? users.FirstOrDefault(p => p.TerritoryId == territory);
    }

    internal EncounterPreset DraftCopy(EncounterPreset preset) =>
        JsonSerializer.Deserialize<EncounterPreset>(JsonSerializer.Serialize(preset))!;

    internal bool Select(string id)
    {
        var preset = All.FirstOrDefault(p => p.Id == id);
        if (preset == null) { LastError = "Preset no longer exists."; return false; }
        config.ActivePresets[preset.TerritoryId] = preset.Id; saveConfiguration(); Revision++;
        LastError = null; Status = "Active: " + preset.Name; return true;
    }

    internal bool Save(EncounterPreset preset)
    {
        try
        {
            if (loadFailed) throw new InvalidDataException("Existing user presets could not be loaded. Preserve and repair the file before saving.");
            if (IsBuiltIn(preset.Id) || preset.IsBuiltIn) throw new InvalidDataException("Built-in presets are read-only; clone first.");
            _ = PresetCodec.Export(preset);
            var known = UltimateCatalog.ForTerritory(preset.TerritoryId);
            var knownIdentity = UltimateCatalog.Find(preset.EncounterId);
            if (knownIdentity != null && knownIdentity.Territory != preset.TerritoryId)
                throw new InvalidDataException("The selected built-in fight identity belongs to territory " + knownIdentity.Territory + ".");
            if (known != null && (preset.EncounterId != known.Id || preset.Category != FightCategory.Ultimate))
                throw new InvalidDataException("This territory belongs to " + known.Name + "; keep its fight identity and Ultimate category.");
            var replacement = DraftCopy(preset);
            var candidate = users.Where(p => p.Id != preset.Id).Append(replacement).ToList();
            store.Save(candidate); users = candidate;
            Select(replacement.Id); LastError = null; Status = "Saved: " + replacement.Name; return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        { LastError = ex.Message; return false; }
    }

    internal EncounterPreset? Clone(EncounterPreset preset)
    {
        var clone = PresetFactory.Clone(preset);
        return Save(clone) ? DraftCopy(clone) : null;
    }

    internal EncounterPreset? Import(string json)
    {
        try
        {
            var preset = PresetCodec.Import(json);
            return Save(preset) ? DraftCopy(preset) : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException)
        { LastError = ex.Message; return null; }
    }

    internal string Export(EncounterPreset preset) => PresetCodec.Export(preset);
    internal string? ExportFile(EncounterPreset preset)
    {
        try { var path = store.ExportFile(preset); Status = "Exported: " + path; LastError = null; return path; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
        { LastError = ex.Message; return null; }
    }

    internal EncounterPreset? AddFight(FightCategory category, string name, uint territory)
    {
        var known = UltimateCatalog.ForTerritory(territory);
        var preset = new EncounterPreset
        {
            EncounterId = known?.Id ?? "territory-" + territory,
            Category = known == null ? category : FightCategory.Ultimate,
            TerritoryId = territory,
            FightName = known?.Name ?? name,
            Name = name + " - custom",
        };
        return Save(preset) ? DraftCopy(preset) : null;
    }

    internal List<RaidCallout> Apply(uint territory, IEnumerable<RaidCallout> calls)
        => PresetCalloutProjection.Apply(ActiveForTerritory(territory), calls);

    internal bool StillEnabled(uint territory, QueuedRaidMessage message)
    {
        var preset = ActiveForTerritory(territory);
        return message.Key.Length == 0 || preset == null || PresetResolver.Resolve(preset, message.Key,
            message.OriginalText.Length == 0 ? message.Text : message.OriginalText, message.ObservedAtSeconds, message.SetNumber).Enabled;
    }
}
