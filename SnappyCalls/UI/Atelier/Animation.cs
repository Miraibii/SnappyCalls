using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace SnappyCalls.UI.Atelier;

// Frame-rate independent damped interpolation; no per-frame allocations.
internal static class Motion
{
    private static readonly Dictionary<int, float> channels = new();
    private static string activeTheme = "";
    public static bool ReducedMotion { get; set; }
    public static void Reset()
    {
        channels.Clear();
        springs.Clear();
        popups.Clear();
        activeTheme = "";
    }
    private static void EnsureTheme()
    {
        if (activeTheme == Themes.Current.Id) return;
        Reset();
        activeTheme = Themes.Current.Id;
    }
    public static bool Reduced => ReducedMotion || Services.PluginInterface.UiBuilder.ShouldUseReducedMotion;
    public static int Key(string name) => unchecked((int)ImGui.GetID(name));
    public static int Key(string name, int dimension) => HashCode.Combine(ImGui.GetID(name), dimension);
    public static float Approach(int channel, float target, float responsiveness = 12f)
    {
        EnsureTheme();
        if (!channels.ContainsKey(channel) && channels.Count >= 1024) channels.Clear();
        if (Reduced) { channels[channel] = target; return target; }
        float current = channels.TryGetValue(channel, out float known) ? known : target;
        float dt = Math.Clamp(ImGui.GetIO().DeltaTime, 0f, .07f);
        float rate = 1f - MathF.Exp(-responsiveness * (Themes.Current.Response / 15f) * dt);
        current = MathF.Abs(target - current) < .0003f ? target : current + (target - current) * rate;
        channels[channel] = current;
        return current;
    }
    private static readonly Dictionary<int, (float Position, float Velocity)> springs = new();
    public static float Press(int channel, bool held)
    {
        EnsureTheme();
        float target = held ? 1 : 0;
        if (Themes.Current.Atmosphere != ThemeAtmosphere.Petals || Reduced)
            return Approach(channel, target, 24f);
        if (!springs.ContainsKey(channel) && springs.Count >= 1024) springs.Clear();
        var state = springs.TryGetValue(channel, out var value) ? value : (Position: 0f, Velocity: 0f);
        state = ThemeMotion.Spring(state.Position, state.Velocity, target, ImGui.GetIO().DeltaTime);
        springs[channel] = state;
        return state.Position;
    }
    public static float Hover(int channel, bool isHover) => Approach(channel, isHover ? 1f : 0f, 19f);
    public static float Reveal(long began, float milliseconds, float pause = 0f)
    {
        return ThemeMotion.Reveal(Environment.TickCount64 - began - pause, milliseconds, Reduced);
    }
    private static readonly Dictionary<int, long> popups = new();
    public static ImRaii.StyleDisposable PopupReveal(string id)
    {
        EnsureTheme();
        int key = Key(id);
        if (!popups.ContainsKey(key) && popups.Count >= 128) popups.Clear();
        if (ImGui.IsWindowAppearing() || !popups.ContainsKey(key)) popups[key] = Environment.TickCount64;
        return ImRaii.PushStyle(ImGuiStyleVar.Alpha,
            MathF.Max(.001f, ImGui.GetStyle().Alpha * Reveal(popups[key], Themes.Current.RevealMs)));
    }
    public static ImRaii.StyleDisposable PushReveal(float progress, float verticalOffset = 8f)
    {
        if (progress < .999f) ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (1f - progress) * verticalOffset * ImGuiHelpers.GlobalScale);
        return ImRaii.PushStyle(ImGuiStyleVar.Alpha, MathF.Max(.001f, ImGui.GetStyle().Alpha * Math.Clamp(progress, 0f, 1f)));
    }
}
