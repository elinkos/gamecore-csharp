using Game.Core.Battle;
using Game.Core.Model;

namespace Game.Application;

public sealed class BattleItemUseService
{
    private readonly GameSession _session;

    public BattleItemUseService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public BattleActionResult Use(
        BattleEngine engine,
        BattleState state,
        string sourceUnitId,
        InventoryEntry entry,
        string targetUnitId)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUnitId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetUnitId);

        if (!_session.State.Inventory.Entries.Any(candidate => ReferenceEquals(candidate, entry)))
        {
            return BattleActionResult.Failed("物品已不在背包中。");
        }

        var availability = engine.EvaluateItemUse(state, sourceUnitId, entry.Definition, targetUnitId);
        if (!availability.CanUse)
        {
            return BattleActionResult.Failed(availability.Reason);
        }

        var result = engine.UseItem(state, sourceUnitId, entry.Definition, targetUnitId);
        // 只在物品真实被使用（产生 ItemUsed 事件）时扣除背包：行动前钩子致死的收束
        // 结果同样 Success，但物品未使用，不扣。
        if (result.Success &&
            result.Events.Any(static battleEvent => battleEvent.Kind == BattleEventKind.ItemUsed))
        {
            _session.InventoryService.RemoveItem(entry.Definition);
        }
        return result;
    }
}
