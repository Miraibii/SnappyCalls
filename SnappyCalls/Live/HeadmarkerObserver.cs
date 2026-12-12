using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Network;
using SnappyCalls.Core;

namespace SnappyCalls.Live;

// AnoMech's SimCharacter.AttachLockonVfx -> ActorControl.HeadMarker calls this generated member.
// Signature: installed API-15 FFXIVClientStructs, PacketDispatcher.HandleActorControlPacket.
// Observe only category 0x22. Never modify, suppress or synthesize the original event.
internal sealed class HeadmarkerObserver : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ActorControlDelegate(uint entity, uint category, uint a1, uint a2, uint a3, uint a4,
        uint a5, uint a6, uint a7, uint a8, GameObjectId target, [MarshalAs(UnmanagedType.U1)] bool recorded);

    private Hook<ActorControlDelegate>? hook;
    private readonly ConcurrentQueue<LockonObservation> events = new();
    private int count;
    private int dropped;
    internal string? Error { get; private set; }
    internal int Dropped => Volatile.Read(ref dropped);
    internal void ResetLossCounter() => Interlocked.Exchange(ref dropped, 0);

    internal unsafe void Enable()
    {
        if (hook != null || Error != null) return;
        try
        {
            var address = (nint)PacketDispatcher.MemberFunctionPointers.HandleActorControlPacket;
            if (address == 0) throw new InvalidOperationException("Actor-control member is not resolved in this game build.");
            hook = Services.Interop.HookFromAddress<ActorControlDelegate>(address, Detour);
            hook.Enable();
        }
        catch (Exception ex)
        {
            hook?.Dispose(); hook = null;
            Error = ex.Message;
            Services.Log.Error(ex, "Could not enable the headmarker observer; no Kefka visual conclusions will be made.");
        }
    }

    private void Detour(uint entity, uint category, uint a1, uint a2, uint a3, uint a4, uint a5, uint a6, uint a7, uint a8, GameObjectId target, bool recorded)
    {
        // Call the original exactly once. No object-table access, file I/O, chat calls or UI locks here.
        hook!.Original(entity, category, a1, a2, a3, a4, a5, a6, a7, a8, target, recorded);
        if (category != AnoMechP4Ids.HeadmarkerCategory) return;
        if (Interlocked.Increment(ref count) > 4096)
        { Interlocked.Decrement(ref count); Interlocked.Increment(ref dropped); return; }
        events.Enqueue(new(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency, entity, a1));
    }

    internal LockonObservation[] Drain()
    {
        var result = new List<LockonObservation>();
        while (events.TryDequeue(out var item)) { Interlocked.Decrement(ref count); result.Add(item); }
        return result.ToArray();
    }

    /// <summary>Removes the observation hook and discards buffered events. Does not send game commands.</summary>
    public void Dispose()
    {
        hook?.Dispose(); hook = null;
        Drain();
    }
}
