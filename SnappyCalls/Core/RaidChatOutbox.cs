using SnappyCalls.Core.Presets;

namespace SnappyCalls.Core;

internal sealed record QueuedRaidMessage(string Text, double ObservedAtSeconds, string Key = "",
    PresetOutput Output = PresetOutput.Inherit, string OriginalText = "", int SetNumber = 0);

// Bounded native-chat pacing. Never replay a stale queued instruction after a pause.
internal sealed class RaidChatOutbox(double maximumAgeSeconds = 3)
{
    private readonly Queue<QueuedRaidMessage> queue = [];
    private double nextSend;
    internal int Count => queue.Count;
    internal int ExpiredCount { get; private set; }
    internal int OverflowCount { get; private set; }

    internal void Enqueue(IEnumerable<RaidCallout> calls, bool separator)
    {
        var batch = calls.ToArray();
        foreach (var call in batch)
            if (queue.Count < 24) queue.Enqueue(new(call.Text, call.ObservedAtSeconds, call.Key, call.Output, call.OriginalText, call.SetNumber));
            else OverflowCount++;
        if (separator && batch.Length > 0 && queue.Count < 24) queue.Enqueue(new(EchoCalloutFormatter.Separator, batch.Max(c => c.ObservedAtSeconds), Output: batch[^1].Output));
    }

    internal QueuedRaidMessage? Take(double now)
    {
        while (queue.TryPeek(out var item) && now - item.ObservedAtSeconds > maximumAgeSeconds) { queue.Dequeue(); ExpiredCount++; }
        if (now < nextSend || queue.Count == 0) return null;
        var queued = queue.Dequeue();
        var result = queued;
        nextSend = now + 1.1;
        return result;
    }

    internal void Clear() { queue.Clear(); nextSend = 0; }

    internal List<QueuedRaidMessage> DrainValid(double now)
    {
        var result = new List<QueuedRaidMessage>();
        while (queue.TryDequeue(out var item))
            if (now - item.ObservedAtSeconds <= maximumAgeSeconds) result.Add(item); else ExpiredCount++;
        Clear(); return result;
    }
}

internal static class RaidOutputPolicy
{
    // AnoMech 0.5.3 PartyHud writes 0xFFFFFFFF as PartyId when no server party existed.
    // With a real party it preserves that party's ID while replacing the visible roster.
    internal static bool HasPracticeServerParty(long partyId) => partyId != 0 && partyId != 0xFFFFFFFF;

    internal static bool CanSendPracticeParty(bool requested, bool nativeEnabled, int partySize, bool active, bool replay)
        => requested && nativeEnabled && partySize > 1 && active && !replay;

    internal static bool CanSendParty(bool requested, bool nativeEnabled, int partySize, bool calibrated, bool practice)
        => requested && nativeEnabled && partySize > 1 && calibrated && !practice;
}
