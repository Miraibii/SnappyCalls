using System.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using SnappyCalls.Core;
using SnappyCalls.Core.Presets;

namespace SnappyCalls.Live;

internal sealed class LiveController : IDisposable
{
    private readonly Configuration config;
    private readonly OutputDispatcher output;
    private ObservationTracker? tracker;
    private bool previousCombat;
    private bool armed;
    private uint territory;
    private bool wasLoggedIn;
    private int lastRevision = -1;

    internal EncounterState State { get; } = new();
    internal DiagnosticSession Diagnostics { get; }
    internal AutomaticAnoMechSession AnoMech { get; }
    internal bool PracticeActive => TestMode || AnoMech.Active;
    internal LimitCutTestSession LimitCut { get; }
    internal RealUmadSession Real { get; }
    internal UltimateSession Ultimates { get; }
    internal PresetWorkspace Presets { get; }
    internal TimelineSession Timeline { get; }
    internal bool TestMode => Diagnostics.Active || Diagnostics.PendingStart || Diagnostics.IsReplay || LimitCut.Active || LimitCut.PendingStart || LimitCut.IsReplay;
    internal EncounterState DisplayState => LimitCut.Active || LimitCut.PendingStart || LimitCut.IsReplay ? State : TestMode ? Diagnostics.Observer.State : Real.OwnsDuty ? Real.Panels : State;
    internal ProfileStore Profiles { get; }
    internal string Status { get; private set; } = "Initializing";
    internal List<string> Observations { get; } = [];

    internal LiveController(Configuration config, Action saveConfiguration)
    {
        this.config = config;
        Presets = new(config, saveConfiguration);
        Timeline = new(config, Presets);
        Diagnostics = new(config, Presets, Timeline);
        AnoMech = new(config, Presets, Timeline);
        LimitCut = new(config);
        output = new(config);
        Real = new(config, Presets, Timeline);
        Ultimates = new(config, Presets, Timeline);
        Profiles = new(Services.PluginInterface.GetPluginConfigDirectory());
        Profiles.Reload();
        territory = Services.ClientState.TerritoryType;
        previousCombat = Services.Condition[ConditionFlag.InCombat];
        armed = !previousCombat;
        wasLoggedIn = Services.ClientState.IsLoggedIn;
    }

    internal void Reset(string reason, bool waitForNextPull = false)
    {
        AnoMech.Suspend();
        Real.Reset(reason);
        Ultimates.Reset();
        Timeline.Reset();
        State.Reset();
        tracker = null;
        Observations.Clear();
        output.Reset(Services.ClientState.IsLoggedIn);
        lastRevision = -1;
        if (waitForNextPull) armed = false;
        Status = reason;
        Services.Log.Information("Encounter reset: {Reason}", reason);
    }

    internal void Reload()
    {
        Profiles.Reload();
        Reset("Profile reloaded; waiting for a fresh pull", Services.Condition[ConditionFlag.InCombat]);
    }

    internal void StartAnoTest()
    {
        if (LimitCut.Active || LimitCut.PendingStart || LimitCut.Busy) return;
        LimitCut.HideReplay();
        Real.Suspend();
        Ultimates.Suspend();
        Reset("Starting AnoMech live test", true);
        output.Reset(false);
        Diagnostics.Start(config.Role, config.SeparateCallouts);
    }

    internal void StartLimitCutTest()
    {
        if (!config.LiveEnabled || Services.Condition[ConditionFlag.InCombat] || Diagnostics.Active || Diagnostics.PendingStart || Diagnostics.Busy || LimitCut.Active || LimitCut.PendingStart || LimitCut.Busy) return;
        Diagnostics.HideReplay(); Real.Suspend(); Ultimates.Suspend();
        Reset("Starting explicit LC Echo test", true);
        output.Reset(false); LimitCut.Start();
    }

    internal void StopLimitCutTest()
    {
        LimitCut.StopAndSave();
        Reset("LC test stopped", Services.Condition[ConditionFlag.InCombat]);
        previousCombat = Services.Condition[ConditionFlag.InCombat];
    }

    internal void StopAnoTest()
    {
        Diagnostics.StopAndSave();
        Reset("AnoMech test stopped", Services.Condition[ConditionFlag.InCombat]);
        previousCombat = Services.Condition[ConditionFlag.InCombat];
    }

    internal void ReplayLimitCut()
    {
        if (Services.Condition[ConditionFlag.InCombat] || Diagnostics.Active || Diagnostics.PendingStart || Diagnostics.Busy || LimitCut.Active || LimitCut.PendingStart || LimitCut.Busy) return;
        Diagnostics.HideReplay(); Real.Suspend(); Ultimates.Suspend();
        Reset("Silent LC replay", false); LimitCut.ReplayLast();
    }

    internal void ReplayAnoTest()
    {
        if (Services.Condition[ConditionFlag.InCombat] || LimitCut.Active || LimitCut.PendingStart || LimitCut.Busy || Diagnostics.Active || Diagnostics.PendingStart || Diagnostics.Busy) return;
        LimitCut.HideReplay(); Diagnostics.ReplayLast();
    }

    internal void LeaveReplay()
    {
        if (Diagnostics.Active || Diagnostics.PendingStart || Diagnostics.Busy || LimitCut.Active || LimitCut.PendingStart || LimitCut.Busy) return;
        Diagnostics.HideReplay(); LimitCut.HideReplay();
        var combat = Services.Condition[ConditionFlag.InCombat];
        Reset("Replay closed; waiting for fresh combat data", combat);
        previousCombat = combat;
    }

    internal void Tick()
    {
        var completed = false;
        try { TickCore(); completed = true; }
        finally
        {
            if (PresetOutputPolicy.CanFlushCustom(completed, Real.HasPendingOutput || Diagnostics.HasPendingOutput || Ultimates.HasPendingOutput || AnoMech.HasPendingOutput))
                Timeline.FlushCustom();
        }
    }

    private void TickCore()
    {
        Diagnostics.PollPendingWork(); LimitCut.CompleteWork();
        Real.PollPendingWork(); Ultimates.PollPendingWork();
        var oldCallerLoaded = Services.PluginInterface.InstalledPlugins.Any(p => p.InternalName == "SnazzyReworked" && p.IsLoaded);
        var mayOutput = config.LiveEnabled && !oldCallerLoaded;
        AnoMech.Prepare(TestMode || !mayOutput);
        Timeline.BeginTick(mayOutput && (Diagnostics.Active || Diagnostics.PendingStart || Real.OwnsDuty || AnoMech.Active),
            Diagnostics.Active || Diagnostics.PendingStart || AnoMech.Active,
            mayOutput && (!Real.OwnsDuty || Real.ReadyForCustomOutput || Diagnostics.Active || Diagnostics.PendingStart || AnoMech.Active), Diagnostics.IsReplay || LimitCut.IsReplay, LimitCut.Active || LimitCut.PendingStart || AnoMech.IsLimitCut);
        if (!config.LiveEnabled || oldCallerLoaded)
        {
            AnoMech.Suspend();
            if (Diagnostics.Active || Diagnostics.PendingStart) Diagnostics.StopAndSave();
            if (LimitCut.Active || LimitCut.PendingStart) LimitCut.StopAndSave();
            Real.Suspend();
            Ultimates.Suspend();
            output.Reset(false);
            Status = oldCallerLoaded ? "Paused: disable the old SnazzyReworked plugin to prevent duplicate callers" : "All live callouts paused (master switch off)";
            return;
        }
        AnoMech.Tick();
        Diagnostics.Tick(); LimitCut.Tick();
        if (TestMode)
        {
            Real.Suspend();
            Ultimates.Suspend();
            if (LimitCut.Active || LimitCut.PendingStart || LimitCut.IsReplay) { Status = LimitCut.Status; return; }
            Status = Diagnostics.IsReplay ? "REPLAY: stored observations, no chat output" : Diagnostics.Observer.Status;
            return;
        }
        if (AnoMech.Active)
        { Real.Suspend(); Ultimates.Suspend(); output.Reset(false); Status = AnoMech.Status; return; }
        Ultimates.Tick();
        if (Ultimates.OwnsDuty) { Real.Suspend(); Status = Ultimates.Status; return; }
        Real.Tick();
        if (UltimateCatalog.ForTerritory(Services.ClientState.TerritoryType) == null &&
            config.EnabledCustomFights.Contains(Services.ClientState.TerritoryType) && Presets.ActiveForTerritory(Services.ClientState.TerritoryType) != null)
        { Status = Timeline.Status; return; }
        if (Real.OwnsDuty || config.EnableRealUmad && !Profiles.Ready) { Status = Real.Status; return; }
        var combat = Services.Condition[ConditionFlag.InCombat];
        var loggedIn = Services.ClientState.IsLoggedIn;
        var currentTerritory = Services.ClientState.TerritoryType;
        if (currentTerritory != territory || wasLoggedIn != loggedIn)
        {
            territory = currentTerritory;
            wasLoggedIn = loggedIn;
            Reset("Territory/session changed", combat);
        }
        if (previousCombat && !combat) Reset("Combat ended");
        if (!previousCombat && combat)
        {
            Reset("Fresh pull");
            armed = true;
        }
        previousCombat = combat;
        if (!combat) armed = true;
        // Clear commands may still run after combat; stale callouts are discarded by Reset.
        if (!combat && loggedIn && Services.Objects.LocalPlayer != null) output.Tick();

        if (!config.LiveEnabled) { Status = "Live detection disabled"; return; }
        if (!Profiles.Ready) { Status = "Live detection blocked: configure EncounterIds.json"; return; }
        var ids = Profiles.Profile!;
        if (!loggedIn || !ids.Territories.Contains(currentTerritory)) { Status = "Outside configured duty"; return; }
        if (!combat) { Status = "Ready; waiting for combat"; return; }
        if (!armed) { Status = "Waiting for next pull (loaded/reset during combat)"; return; }
        var player = Services.Objects.LocalPlayer;
        if (player == null)
        {
            Reset("Local player unavailable; wait for next pull", true);
            return;
        }

        tracker ??= new(ids, State);
        var casts = new List<CastObservation>();
        foreach (var actor in Services.Objects)
        {
            if (actor is not IBattleChara battle || !battle.IsCasting ||
                !(ids.ExdeathDataIds.Contains(actor.BaseId) || ids.ChaosDataIds.Contains(actor.BaseId) || ids.KefkaDataIds.Contains(actor.BaseId))) continue;
            casts.Add(new(actor.EntityId, actor.BaseId, battle.CastActionId, battle.CurrentCastTime, battle.TotalCastTime));
        }
        var statuses = new List<StatusObservation>();
        foreach (var status in player.StatusList)
            if (status.StatusId != 0) statuses.Add(new(status.StatusId, status.RemainingTime, status.SourceId));

        var triggers = tracker.Observe(casts, statuses, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency);
        foreach (var trigger in triggers)
        {
            Observations.Add($"{DateTime.Now:HH:mm:ss} {trigger}");
            if (Observations.Count > 40) Observations.RemoveAt(0);
            Services.Log.Debug("Live trigger: {Trigger}", trigger);
        }
        Status = State.Fault != null ? "UNRESOLVED: " + State.Fault
            : $"Live: Exdeath {State.ExdeathCount}/2, debuffs {State.SelectionCount}/2";
        if (State.Revision != lastRevision)
        {
            lastRevision = State.Revision;
            output.Publish(State);
            if (State.Fault != null) Services.Log.Warning("Encounter unresolved: {Reason}", State.Fault);
        }
        // Resolve or reject this frame's observations before dispatching queued callouts.
        output.Tick();
    }

    /// <summary>Stops diagnostic capture and releases its optional native observation hook.</summary>
    public void Dispose() { AnoMech.Dispose(); LimitCut.Dispose(); Diagnostics.Dispose(); Real.Dispose(); Ultimates.Dispose(); Timeline.Dispose(); }

    internal void OutputOptionsChanged()
    {
        AnoMech.OptionsChanged(); Real.ClearPendingOutput(); Diagnostics.ClearPendingOutput(); Ultimates.ClearPendingOutput();
        Timeline.OptionsChanged();
        output.Reset(false);
    }
}
