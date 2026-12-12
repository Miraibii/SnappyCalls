using SnappyCalls.Core.Timeline;

namespace SnappyCalls.Live;

// Sheet access is kept on the framework/UI thread. Unknown IDs retain their typed numeric identity.
internal sealed class GameNames
{
    private readonly Dictionary<(TimelineEventKind, uint), string> cache = [];
    internal string Resolve(TimelineEventKind kind, uint id)
    {
        if (cache.TryGetValue((kind, id), out var known)) return known;
        var fallback = $"{kind} 0x{id:X}";
        string? name = kind switch
        {
            TimelineEventKind.CastStart => Services.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRowOrDefault(id)?.Name.ToString(),
            TimelineEventKind.StatusGain => Services.Data.GetExcelSheet<Lumina.Excel.Sheets.Status>().GetRowOrDefault(id)?.Name.ToString(),
            _ => null,
        };
        if (cache.Count >= 4096) cache.Clear();
        return cache[(kind, id)] = string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    internal string Territory(uint id) => Services.Data.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>().GetRowOrDefault(id)?.PlaceName.Value.Name.ToString() is { Length: > 0 } name
        ? name : "Territory " + id;
}
