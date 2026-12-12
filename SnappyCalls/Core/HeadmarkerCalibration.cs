namespace SnappyCalls.Core;

// Current UMAD first player marker is the P1 tankbuster (0xDA). Never calibrate from a P4 boss marker.
internal sealed class HeadmarkerCalibration
{
    private bool attempted;
    private long offset;
    internal bool Ready { get; private set; }
    internal string? Issue { get; private set; }
    internal long? Offset => Ready ? offset : null;

    internal LockonObservation[] Normalize(LockonObservation[] markers, bool beforeP4, IReadOnlySet<uint> playerIds)
    {
        var result = new List<LockonObservation>();
        foreach (var marker in markers)
        {
            if (!attempted)
            {
                attempted = true;
                if (!beforeP4 || !playerIds.Contains(marker.EntityId))
                { Issue = "First marker was not observed on a player before P4; Kefka calls are disabled for this pull."; }
                else { offset = (long)marker.MarkerId - UmadDutyIds.FirstPullHeadmarker; Ready = true; }
            }
            if (!Ready) continue;
            var normalized = marker.MarkerId - offset;
            if (normalized >= 0 && normalized <= uint.MaxValue) result.Add(marker with { MarkerId = (uint)normalized });
        }
        return result.ToArray();
    }
}
