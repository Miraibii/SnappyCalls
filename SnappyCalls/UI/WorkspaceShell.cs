using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using SnappyCalls.UI.Atelier;
using SnappyCalls.UI.Atelier.Components;

namespace SnappyCalls.UI;

internal enum WorkspacePage { Overview, Encounters, Presets, Timeline, Practice, Help }

// Epithet's Atelier shell, adapted to a callout workspace. No encounter state lives here.
internal sealed partial class PluginUi : IDisposable
{
    private static readonly (WorkspacePage Page, string Title, string Subtitle, FontAwesomeIcon Icon)[] Pages =
    [
        (WorkspacePage.Overview, "Home", "Enable callouts, choose output, and see what is happening.", FontAwesomeIcon.Star),
        (WorkspacePage.Encounters, "Fights & callouts", "Choose a fight or edit its instructions.", FontAwesomeIcon.Users),
        (WorkspacePage.Timeline, "Timeline", "Observed mechanics, IDs and times.", FontAwesomeIcon.Clock),
        (WorkspacePage.Practice, "Tools", "Optional recordings, replay and diagnostics.", FontAwesomeIcon.Wrench),
    ];
    private int fightSection;
    private int NavigationIndex => Math.Max(0, Array.FindIndex(Pages, p => p.Page == page));
    private WorkspacePage page;
    private long sectionStart = Environment.TickCount64;
    private bool fontsReady;
    private bool folded;
    private bool wasOpen;
    private Vector2 normalSize = new(1160, 800);
    private Vector2? nextPosition;
    private Vector2? nextSize;
    private bool restoreRequested;
    private Vector2 dragStart;
    private Vector2 dragMouse;
    private Vector2 resizeStart;
    private Vector2 resizeMouse;
    private Vector2 resizeOrigin;
    private int resizeEdge;
    private int practiceSection;
    private int encounterCategory;

    internal void Show()
    {
        Open = true;
        if (folded) { folded = false; restoreRequested = true; }
    }
    private string encounterSearch = "";

    private void Navigate(WorkspacePage destination)
    {
        if (destination == WorkspacePage.Presets) { fightSection = 1; destination = WorkspacePage.Encounters; }
        else if (destination == WorkspacePage.Help) { practiceSection = 4; destination = WorkspacePage.Practice; }
        if (page == destination) return;
        page = destination;
        sectionStart = Environment.TickCount64;
    }

    private void DrawWorkspace()
    {
        if (!fontsReady) { Fonts.Initialize(); fontsReady = true; }
        Themes.Select(config.UiTheme);
        Motion.ReducedMotion = config.ReduceUiMotion;
        using var chrome = Styling.PushChrome(Vector2.Zero);
        using var font = Fonts.PushBody();
        var s = ImGuiHelpers.GlobalScale;
        if (restoreRequested) { nextSize = normalSize * s; restoreRequested = false; }
        var viewport = ImGui.GetMainViewport();
        var minimum = Vector2.Min(new Vector2(900, 600) * s, viewport.WorkSize);
        var maximum = Vector2.Max(minimum, viewport.WorkSize);
        if (!wasOpen) { sectionStart = Environment.TickCount64; wasOpen = true; }
        ImGui.SetNextWindowSize(normalSize * s, ImGuiCond.FirstUseEver);
        if (nextSize is { } size) { ImGui.SetNextWindowSize(size); nextSize = null; }
        if (nextPosition is { } position) { ImGui.SetNextWindowPos(position); nextPosition = null; }
        if (folded) ImGui.SetNextWindowSize(new Vector2(normalSize.X * s, 52 * s));
        ImGui.SetNextWindowSizeConstraints(folded ? new Vector2(minimum.X, 52 * s) : minimum, maximum);
        var visible = ImGui.Begin("SnappyCalls###SnappyCalls.Settings", ref Open,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize |
            ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoBackground);
        try
        {
            if (!visible) return;
            var origin = ImGui.GetWindowPos();
            var dimensions = ImGui.GetWindowSize();
            if (!folded) normalSize = dimensions / s;
            var dl = ImGui.GetWindowDrawList();
            Paint.Fill(dl, origin, origin + dimensions, Styling.WindowBg, Styling.WindowRounding * s);
            var rail = (config.CompactNavigation ? 64 : 184) * s;
            var header = 52 * s;
            var footer = 32 * s;
            if (!folded) Ambient.Draw(dl, origin + new Vector2(rail, header), origin + dimensions - new Vector2(1, footer));
            DrawAppBar(origin, dimensions, s);
            if (folded) return;
            var height = MathF.Max(1, dimensions.Y - header - footer);
            ImGui.SetCursorScreenPos(origin + new Vector2(8 * s, header));
            using (var nav = ImRaii.Child("##snappy-navigation", new Vector2(rail - 8 * s, height), false))
                if (nav.Success) DrawNavigation(s);
            Paint.Hairline(dl, origin + new Vector2(rail, header), origin + new Vector2(rail, dimensions.Y - footer));
            ImGui.SetCursorScreenPos(origin + new Vector2(rail, header));
            using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(24, 20) * s))
            using (var content = ImRaii.Child("##workspace-" + page, new Vector2(dimensions.X - rail - 8 * s, height), false,
                       ImGuiWindowFlags.AlwaysUseWindowPadding))
            {
                if (content.Success)
                {
                    using var reveal = Motion.PushReveal(Motion.Reveal(sectionStart, Themes.Current.RevealMs), 5);
                    PageHeader.Draw(Pages[NavigationIndex].Title, Pages[NavigationIndex].Subtitle);
                    if (simulator) UiKit.Note("Isolated simulator is active. It never sends chat.", warning: true);
                    switch (page)
                    {
                        case WorkspacePage.Overview: DrawOverview(); break;
                        case WorkspacePage.Encounters: DrawFightsPage(); break;
                        case WorkspacePage.Presets: DrawPresets(); break;
                        case WorkspacePage.Timeline: DrawTimelinePage(); break;
                        case WorkspacePage.Practice: DrawPracticePage(); break;
                        case WorkspacePage.Help: DrawHelp(); break;
                    }
                }
            }
            Paint.Hairline(dl, origin + new Vector2(rail, dimensions.Y - footer), origin + dimensions - new Vector2(12 * s, footer));
            TextDraw.At("/snappycalls", origin + new Vector2(rail + 24 * s, dimensions.Y - 23 * s), Styling.TextSecondary);
            TextDraw.Right(InCombat ? "IN COMBAT · changes may be locked" : live.TestMode ? "PRACTICE / REPLAY" : "Changes save automatically · presets use Save",
                origin.X + dimensions.X - 30 * s, origin.Y + dimensions.Y - 23 * s, Styling.TextDim);
            DrawResizeHandles(origin, dimensions, minimum, maximum, s);
        }
        finally { ImGui.End(); if (!Open) wasOpen = false; }
    }

    private void DrawAppBar(Vector2 origin, Vector2 size, float s)
    {
        var dl = ImGui.GetWindowDrawList();
        Paint.Fill(dl, origin, origin + new Vector2(size.X, 52 * s), Styling.Surface1, Styling.WindowRounding * s);
        TextDraw.IconCentered(FontAwesomeIcon.Comment, origin + new Vector2(30, 26) * s, Styling.AccentGlow);
        using (Fonts.PushHeadline()) TextDraw.At("SnappyCalls", origin + new Vector2(55 * s, (52 * s - ImGui.GetFontSize()) / 2), Styling.TextStrong);
        TextDraw.At("0.7.0", origin + new Vector2(200, 19) * s, Styling.TextDim);
        var status = !config.LiveEnabled ? "CALLOUTS PAUSED" : live.TestMode ? "RECORDING / REPLAY" : live.AnoMech.Active ? "ANOMECH AUTO" : "LIVE ENABLED";
        var color = config.LiveEnabled ? Styling.AccentMint : Styling.AccentRose;
        var statusWidth = ImGui.CalcTextSize(status).X + 30 * s;
        var statusPos = origin + new Vector2(size.X - statusWidth - 100 * s, 13 * s);
        Paint.Pill(dl, statusPos, statusPos + new Vector2(statusWidth, 26 * s), Styling.WithAlpha(color, .12f), Styling.WithAlpha(color, .3f));
        TextDraw.At(status, statusPos + new Vector2(15, 5) * s, color);
        ImGui.SetCursorScreenPos(origin);
        ImGui.InvisibleButton("##window-drag", new Vector2(MathF.Max(1, statusPos.X - origin.X - 8 * s), 52 * s));
        if (ImGui.IsItemActivated()) { dragStart = origin; dragMouse = ImGui.GetIO().MousePos; }
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            nextPosition = ShellGeometry.KeepHeaderVisible(dragStart + ImGui.GetIO().MousePos - dragMouse, size, ImGui.GetMainViewport().WorkPos, ImGui.GetMainViewport().WorkSize, s);
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) ToggleFold(s);
        ImGui.SetCursorScreenPos(origin + new Vector2(size.X - 82 * s, 11 * s));
        if (IconButton.Draw(folded ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.ChevronDown, "##fold", 30 * s, tooltip: folded ? "Expand" : "Minimize")) ToggleFold(s);
        ImGui.SetCursorScreenPos(origin + new Vector2(size.X - 44 * s, 11 * s));
        if (IconButton.Draw(FontAwesomeIcon.Times, "##close", 30 * s, tooltip: "Close window · callouts keep running")) Open = false;
    }

    private void ToggleFold(float s)
    {
        folded = !folded;
        if (!folded) nextSize = normalSize * s;
    }

    private void DrawNavigation(float s)
    {
        var p = ImGui.GetCursorScreenPos() + new Vector2(4, 12) * s;
        var width = ImGui.GetContentRegionAvail().X - 8 * s;
        var h = 44 * s;
        var index = Motion.Approach(Motion.Key("nav.selection"), NavigationIndex, 15);
        var highlight = p + new Vector2(0, index * 52 * s);
        Paint.Glass(ImGui.GetWindowDrawList(), highlight, highlight + new Vector2(width, h), 10 * s, Styling.AccentGlow, .20f);
        for (var i = 0; i < Pages.Length; i++)
        {
            ImGui.SetCursorScreenPos(p + new Vector2(0, i * 52 * s));
            var at = ImGui.GetCursorScreenPos();
            var hit = Hit.Area("##nav-" + i, new Vector2(width, h));
            var hover = Motion.Hover(Motion.Key("nav.hover-" + i), hit.Hovered);
            if (i != NavigationIndex && hover > .01f) Paint.Glass(ImGui.GetWindowDrawList(), at, at + new Vector2(width, h), 10 * s, Styling.AccentGlow, .05f, hover);
            var ink = i == NavigationIndex ? Styling.AccentGlowSoft : Styling.Mix(Styling.TextDim, Styling.TextStrong, hover);
            TextDraw.IconCentered(Pages[i].Icon, at + new Vector2(22 * s, h / 2), ink);
            if (!config.CompactNavigation) TextDraw.At(TextDraw.Truncate(Pages[i].Title, width - 49 * s), at + new Vector2(43 * s, (h - ImGui.GetFontSize()) / 2), ink);
            if (hit.Hovered) Tooltip.Show(Pages[i].Title);
            if (hit.Clicked) Navigate(Pages[i].Page);
        }
        ImGui.SetCursorScreenPos(p + new Vector2(0, Pages.Length * 52 * s));
        ImGui.Dummy(Vector2.One);
    }

    // Resize targets stay in the parent window, outside scrolling content.
    private void DrawResizeHandles(Vector2 p, Vector2 size, Vector2 minimum, Vector2 maximum, float s)
    {
        var dl = ImGui.GetWindowDrawList();
        for (var i = 0; i < 3; i++)
            dl.AddLine(p + size - new Vector2(5 + i * 5, 5) * s, p + size - new Vector2(5, 5 + i * 5) * s, Paint.Col(Styling.TextDim));
        var boxes = new (Vector2 Offset, Vector2 Size)[]
        {
            (new(0, 6 * s), new(6 * s, size.Y - 12 * s)),
            (new(size.X - 6 * s, 6 * s), new(6 * s, size.Y - 32 * s)),
            (new(6 * s, 0), new(size.X - 12 * s, 6 * s)),
            (new(6 * s, size.Y - 6 * s), new(size.X - 32 * s, 6 * s)),
            (size - new Vector2(25 * s), new(25 * s)),
        };
        var held = false;
        for (var edge = 0; edge < boxes.Length; edge++)
        {
            ImGui.SetCursorScreenPos(p + boxes[edge].Offset);
            ImGui.InvisibleButton("##resize-" + edge, Vector2.Max(Vector2.One, boxes[edge].Size));
            if (ImGui.IsItemHovered() || ImGui.IsItemActive()) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemActivated()) { resizeEdge = edge; resizeStart = size; resizeOrigin = p; resizeMouse = ImGui.GetIO().MousePos; }
            if (!ImGui.IsItemActive()) continue;
            held = true;
            if (!ImGui.IsMouseDragging(ImGuiMouseButton.Left)) continue;
            var delta = ImGui.GetIO().MousePos - resizeMouse;
            var result = ShellGeometry.Resize(resizeOrigin, resizeStart, delta, resizeEdge, minimum, maximum);
            nextPosition = result.Position; nextSize = result.Size;
        }
        if (!held) resizeEdge = -1;
    }

    /// <summary>Releases only UI resources; never changes live encounter state or output.</summary>
    public void Dispose()
    {
        Ambient.Reset(); Motion.Reset(); Fonts.Dispose(); fontsReady = false;
    }
}
