namespace SnappyCalls.Core;

/// <summary>Output-only switches. Observers must advance before applying this policy.</summary>
internal static class CalloutSelection
{
    internal static bool Allows(bool master, bool pack, IReadOnlySet<string> disabledPhases,
        IReadOnlySet<string> disabledCalls, string encounter, string phase, string call)
        => master && pack && !disabledPhases.Contains(encounter + "/" + phase)
            && !disabledCalls.Contains(encounter + "/" + call);
}
