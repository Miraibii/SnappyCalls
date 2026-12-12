namespace SnappyCalls.Core;

/// <summary>One shared native party-chat budget across all callout sources, using a monotonic wall clock.</summary>
internal sealed class PartyDispatchBudget
{
    private double next;
    internal bool Available(double now) => double.IsFinite(now) && now >= next;
    internal void Committed(double now) => next = now + 1.1;
}
