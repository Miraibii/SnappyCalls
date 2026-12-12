using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Statuses;
using SnappyCalls.Core;

namespace SnappyCalls.Live;

internal static class SnapshotReader
{
    // Framework thread only. Persist values rather than native object wrappers.
    internal static CombatSnapshot Read(double now, LockonObservation[] markers, IReadOnlySet<uint>? preferredActions = null)
    {
        var local = Services.Objects.LocalPlayer;
        var actors = new List<ActorSnapshot>();
        var bosses = new List<ActorSnapshot>();
        foreach (var actor in Services.Objects)
        {
            if (actor is not IBattleChara battle || (actor.ObjectKind != ObjectKind.BattleNpc && actor.EntityId != local?.EntityId)) continue;
            var preferred = preferredActions == null ? AnoMechP4Ids.IsBoss(actor.BaseId) : battle.IsCasting && preferredActions.Contains(battle.CastActionId);
            if (!preferred && actors.Count >= 64) continue;
            var snapshot = new ActorSnapshot(actor.EntityId, actor.BaseId, battle.IsCasting ? battle.CastActionId : 0,
                battle.IsCasting ? battle.CurrentCastTime : 0, battle.IsCasting ? battle.TotalCastTime : 0, ReadStatuses(battle.StatusList));
            if (preferred) bosses.Add(snapshot); else actors.Add(snapshot);
        }
        return new(now, Services.ClientState.TerritoryType, Services.Condition[ConditionFlag.InCombat], local?.EntityId ?? 0,
            bosses.Concat(actors).Take(64).ToArray(), local == null ? [] : ReadStatuses(local.StatusList), markers);
    }

    private static StatusObservation[] ReadStatuses(StatusList statuses)
    {
        var result = new List<StatusObservation>();
        foreach (var s in statuses)
            if (s.StatusId != 0 && result.Count < 60) result.Add(new(s.StatusId, s.RemainingTime, s.SourceId, s.Param));
        return result.ToArray();
    }
}
