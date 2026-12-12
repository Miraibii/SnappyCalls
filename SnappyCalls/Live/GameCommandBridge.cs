using System.Text;
using System.Diagnostics;
using SnappyCalls.Core;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace SnappyCalls.Live;

// API 15 has no public game-chat send method. ICommandManager processes plugin commands only.
// These generated ClientStructs members were checked against the installed API-15 assemblies.
// Call only on the framework thread. No offsets, signatures or native hooks are owned here.
internal static class GameCommandBridge
{
    private static readonly PartyDispatchBudget partyBudget = new();
    internal static bool CanSendParty => partyBudget.Available(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
    internal static unsafe bool Send(string command)
    {
        if (!Services.Framework.IsInFrameworkUpdateThread) throw new InvalidOperationException("Game commands require the framework update thread.");
        var chat = command.StartsWith("/p ", StringComparison.Ordinal) || command.StartsWith("/yell ", StringComparison.Ordinal) || command.StartsWith("/shout ", StringComparison.Ordinal);
        if (!(chat || command.StartsWith("/mk ", StringComparison.Ordinal)) ||
            command.Any(char.IsControl) || Encoding.UTF8.GetByteCount(command) > 400)
            return false;
        if (chat && !CanSendParty) return false;
        var module = UIModule.Instance();
        if (module == null) return false;
        var shell = module->GetRaptureShellModule();
        if (shell == null) return false;
        var text = Utf8String.FromString(command);
        if (text == null) return false;
        try { shell->ExecuteCommandInner(text, module); }
        finally { text->Dtor(true); }
        if (chat) partyBudget.Committed(Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        return true;
    }
}
