using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;

namespace SnappyCalls.Live;

internal sealed class OutputDispatcher(Configuration config)
{
    private readonly HashSet<string> announced = [];
    private readonly Queue<string> nativeQueue = [];
    private readonly HashSet<int> markedSets = [];
    private long nextNativeSend;
    private bool marked;

    internal void Publish(Core.EncounterState state)
    {
        if (state.Fault != null)
        {
            nativeQueue.Clear();
            return;
        }
        var lines = state.SetLines(0, config.Role).Concat(state.SetLines(1, config.Role)).Concat(state.KefkaLines(false));
        foreach (var line in lines)
        {
            if (config.ChatEnabled && announced.Add(line.Key))
            {
                var text = line.Set >= 0 ? $"[{(line.Set == 0 ? "1st" : "2nd")}] {line.Text}" : line.Text;
                if (config.PartyChat && config.NativeCommands) Enqueue("/p " + text);
                else Services.Chat.Print(new XivChatEntry { Type = XivChatType.Echo, Message = new SeStringBuilder().AddText(text).Build() });
            }
            if (config.SelfMarking && config.NativeCommands && line.Spread && markedSets.Add(line.Set))
            {
                var marker = line.Set == 0 ? (config.IsSupport ? "ignore1" : "ignore2") : (config.IsSupport ? "bind1" : "bind2");
                Enqueue($"/mk {marker} <me>");
            }
        }
    }

    private void Enqueue(string command)
    {
        if (nativeQueue.Count < 32) nativeQueue.Enqueue(command);
        else Services.Log.Warning("Native output queue is full; callout discarded.");
    }

    internal void Tick()
    {
        if (!config.NativeCommands)
        {
            nativeQueue.Clear();
            return;
        }
        if (nativeQueue.Count == 0 || Environment.TickCount64 < nextNativeSend) return;
        if (nativeQueue.Peek().StartsWith("/p ", StringComparison.Ordinal) && !GameCommandBridge.CanSendParty) return;
        var command = nativeQueue.Dequeue();
        // Check the current options as well as the options at enqueue time.
        if (command.StartsWith("/p ") && (!config.ChatEnabled || !config.PartyChat)) return;
        if (command.StartsWith("/mk ") && !command.StartsWith("/mk off") && !config.SelfMarking) return;
        try
        {
            if (GameCommandBridge.Send(command))
            {
                if (command.StartsWith("/mk ")) marked = !command.StartsWith("/mk off");
            }
            else Services.Log.Warning("Native command could not be dispatched: {Command}", command);
        }
        catch (InvalidOperationException ex)
        {
            // Generated interop throws when a native member could not be resolved after an update.
            config.NativeCommands = false;
            nativeQueue.Clear();
            Services.PluginInterface.SavePluginConfig(config);
            Services.Log.Error(ex, "Native command bridge disabled after dispatch failed.");
            Services.Chat.PrintError("Native output was disabled. See /xllog; local panels remain available.");
        }
        nextNativeSend = Environment.TickCount64 + 1100;
    }

    internal void Reset(bool clearSelfMark = true)
    {
        nativeQueue.Clear();
        announced.Clear();
        markedSets.Clear();
        if (marked && config.NativeCommands && clearSelfMark) Enqueue("/mk off <me>");
        // Keep ownership until removal is dispatched. Wipe and combat-exit resets may arrive consecutively.
        else marked = false;
    }
}
