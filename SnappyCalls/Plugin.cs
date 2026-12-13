using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Game.DutyState;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using SnappyCalls.Core;
using SnappyCalls.Live;
using SnappyCalls.UI;
using System.Text.Json;

namespace SnappyCalls;

/// <summary>Dalamud API 15 entry point. Owns event subscriptions and serializes UI/framework state access.</summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/snappycalls";
    private readonly object gate = new();
    private readonly Configuration configuration;
    private readonly LiveController live;
    private readonly PluginUi ui;
    private bool disposed;

    /// <summary>Initializes configuration, the live-data controller and UI; subscribes to Dalamud lifecycle events.</summary>
    /// <param name="pluginInterface">The Dalamud-provided plugin interface.</param>
    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        var configDirectory = pluginInterface.GetPluginConfigDirectory();
        var legacyJson = LegacyDataMigration.ReadLegacyConfiguration(configDirectory);
        configuration = legacyJson != null
            ? JsonSerializer.Deserialize<Configuration>(legacyJson) ?? throw new InvalidDataException("Legacy configuration is empty.")
            : pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (configuration.Version != 1)
            throw new InvalidOperationException("Unsupported SnappyCalls configuration version; preserve the config and migrate it before loading.");
        configuration.Normalize();
        if (!configuration.ReadableNavigationApplied)
        {
            configuration.CompactNavigation = false;
            configuration.ReadableNavigationApplied = true;
            Save();
        }
        LegacyDataMigration.CopyLegacyProfile(configDirectory);
        if (legacyJson != null) { configuration.ImportedLegacyConfiguration = true; Save(); }
        if (!configuration.ChatOnlyLayoutApplied)
        {
            configuration.ShowPanels = false;
            configuration.ChatOnlyLayoutApplied = true;
            Save();
        }
        live = new(configuration, Save);
        ui = new(configuration, live, Save, Reset);
        if (!Services.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        { HelpMessage = "Open settings. Subcommands: config, hide, reset, reload, sim <trigger>." }))
            throw new InvalidOperationException("The /snappycalls command is already registered.");
        Services.PluginInterface.UiBuilder.Draw += Draw;
        Services.PluginInterface.UiBuilder.OpenConfigUi += OpenUi;
        Services.PluginInterface.UiBuilder.OpenMainUi += OpenUi;
        Services.Framework.Update += Update;
        Services.Duty.DutyWiped += OnDutyReset;
        Services.Duty.DutyCompleted += OnDutyReset;
    }

    private void Save() => Services.PluginInterface.SavePluginConfig(configuration);

    private void Reset() => live.Reset("Reset; waiting for fresh data", Services.Condition[ConditionFlag.InCombat]);

    private void OpenUi() { lock (gate) ui.Show(); }

    private void OnDutyReset(IDutyStateEventArgs args)
    {
        lock (gate)
        {
            if (!disposed && !live.TestMode) live.Reset("Duty wipe/completion", true);
        }
    }

    private void OnCommand(string command, string arguments)
    {
        lock (gate)
        {
            if (disposed) return;
            ui.InCombat = Services.Condition[ConditionFlag.InCombat];
            var parts = arguments.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            switch (parts.FirstOrDefault()?.ToLowerInvariant())
            {
                case "hide": configuration.ShowPanels = false; Save(); break;
                case "reset": Reset(); break;
                case "reload" when !ui.InCombat: live.Reload(); break;
                case "sim" when parts.Length == 2:
                    if (!Enum.TryParse<Trigger>(parts[1], true, out var trigger) || !Enum.IsDefined(trigger) || !ui.Simulate(trigger))
                        Services.Chat.PrintError("Simulator input rejected. Enable the simulator outside combat and follow Exdeath -> debuff -> Exdeath -> debuff.");
                    break;
                case "reload": Services.Chat.PrintError("Reload the profile outside combat."); break;
                default: ui.Show(); break;
            }
        }
    }

    private void Update(IFramework framework)
    {
        lock (gate)
        {
            if (disposed) return;
            live.Tick();
            ui.InCombat = Services.Condition[ConditionFlag.InCombat];
        }
    }

    private void Draw()
    {
        lock (gate) { if (!disposed) ui.Draw(); }
    }

    /// <summary>Unsubscribes every event and removes the slash command. Does not dispatch native commands during unload.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            Services.Framework.Update -= Update;
            Services.Duty.DutyWiped -= OnDutyReset;
            Services.Duty.DutyCompleted -= OnDutyReset;
            Services.PluginInterface.UiBuilder.Draw -= Draw;
            Services.PluginInterface.UiBuilder.OpenConfigUi -= OpenUi;
            Services.PluginInterface.UiBuilder.OpenMainUi -= OpenUi;
            Services.Commands.RemoveHandler(Command);
            try { ui.Dispose(); }
            finally { live.Dispose(); }
        }
    }
}
