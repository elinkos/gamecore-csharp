using Game.Core;
using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 世界触发器服务。依赖世界模块上下文（状态 + 世界内容端口）、
/// 显式传入的条件评估器与随机源，不持有完整 GameSession。
/// </summary>
public sealed class WorldTriggerService
{
    private readonly WorldModuleContext _context;
    private readonly IRandomService _random;
    private readonly MapConditionEvaluator _conditionEvaluator;

    public WorldTriggerService(
        WorldModuleContext context,
        MapConditionEvaluator conditionEvaluator,
        IRandomService? random = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(conditionEvaluator);
        _context = context;
        _conditionEvaluator = conditionEvaluator;
        _random = random ?? SystemRandomService.Instance;
    }

    private GameState State => _context.State;

    public MapInteractionResult? ResolvePendingTrigger()
    {
        if (State.World.Triggers.IsBlocked)
        {
            return null;
        }

        foreach (var trigger in _context.Content.GetWorldTriggers())
        {
            if (IsCompleted(trigger))
            {
                continue;
            }

            if (!_conditionEvaluator.AreSatisfied(trigger.Conditions))
            {
                continue;
            }

            if (!Probability.RollPercentage(_random, trigger.Probability))
            {
                continue;
            }

            MarkCompletedIfNeeded(trigger);
            return BuildInteractionResult(trigger);
        }

        return null;
    }

    private bool IsCompleted(WorldTriggerDefinition trigger)
    {
        if (trigger.RepeatMode != RepeatMode.Once)
        {
            return false;
        }

        if (State.World.Triggers.IsCompleted(trigger.Id))
        {
            return true;
        }

        return string.Equals(trigger.Type, "story", StringComparison.Ordinal) &&
            State.Story.IsStoryCompleted(trigger.TargetId);
    }

    private void MarkCompletedIfNeeded(WorldTriggerDefinition trigger)
    {
        if (trigger.RepeatMode == RepeatMode.Once)
        {
            State.World.Triggers.MarkCompleted(trigger.Id);
        }
    }

    public void Block() => State.World.Triggers.Block();

    public void Unblock() => State.World.Triggers.Unblock();

    private static MapInteractionResult BuildInteractionResult(WorldTriggerDefinition trigger)
    {
        var flowRequest = GameFlowRequest.FromInteraction(trigger.Type, trigger.TargetId, trigger.Description);
        return flowRequest.Kind switch
        {
            InteractionFlowKind.Story => BuildInteractionResult(MapService.MapInteractionOutcome.StoryRequested, flowRequest),
            InteractionFlowKind.Shop => BuildInteractionResult(MapService.MapInteractionOutcome.ShopRequested, flowRequest),
            InteractionFlowKind.Chest => BuildInteractionResult(MapService.MapInteractionOutcome.ChestRequested, flowRequest),
            InteractionFlowKind.Battle => BuildInteractionResult(MapService.MapInteractionOutcome.BattleRequested, flowRequest),
            _ => BuildInteractionResult(MapService.MapInteractionOutcome.PlaceholderInteraction, flowRequest),
        };
    }

    private static MapInteractionResult BuildInteractionResult(
        MapService.MapInteractionOutcome outcome,
        GameFlowRequest flowRequest) =>
        new()
        {
            Outcome = outcome,
            Message = flowRequest.Message,
            TargetId = flowRequest.TargetId,
            ConsumedTimeSlots = 0,
            FlowRequest = flowRequest,
        };

}
