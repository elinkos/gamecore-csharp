using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Skills;
using Game.Core.Items;

namespace Game.Core.Battle;

public sealed partial class BattleEngine
{
    public BattleActionResult CastSkill(BattleState state, string unitId, SkillInstance skill, GridPosition target)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(skill);

        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: true);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        var sourcePosition = unit.Position;
        var targetUnitId = state.GetUnitAt(target, unit.Id)?.Id;
        var eventStartIndex = state.Events.Count;
        if (!ReferenceEquals(skill.Owner, unit.Character))
        {
            return BattleActionResult.Failed("Skill does not belong to acting unit.");
        }

        if (!skill.IsActive)
        {
            return BattleActionResult.Failed("Skill is not active.");
        }

        var availability = EvaluateSkillAvailabilityCore(state, unit, skill);
        if (!availability.IsAvailable)
        {
            return BattleActionResult.Failed(GetSkillUnavailableMessage(availability));
        }

        var mpCost = ResolveSkillMpCostExecute(state, unit, skill);
        if (unit.Mp < mpCost)
        {
            return BattleActionResult.Failed("Not enough MP.");
        }

        var random = GetRandom(state);
        var resolvedSkill = _legendSkillResolver.Resolve(_legendSkillsProvider(), skill, random);
        var resolvedSpecialSkill = resolvedSkill as SpecialSkillInstance;
        var skillCastInfo = BattleSkillCastInfo.Create(skill, resolvedSkill);

        if (unit.Rage < resolvedSkill.RageCost)
        {
            return BattleActionResult.Failed("Not enough rage.");
        }

        if (state.Grid.Topology.GetDistance(unit.Position, target) > skill.CastSize)
        {
            return BattleActionResult.Failed("Target is out of cast range.");
        }

        TriggerHooks(state, HookTiming.BeforeSkillCast, unit, context =>
        {
            context.Source = unit;
            context.Skill = resolvedSkill;
        });

        if (resolvedSpecialSkill is not null)
        {
            TryRequestSpecialSkillSpeech(state, unit, resolvedSpecialSkill);
        }

        if (mpCost > 0)
        {
            unit.SpendMp(mpCost);
            AddEvent(state, new BattleEvent(
                BattleEventKind.ResourceChanged,
                unit.Id,
                Detail: $"skill:{resolvedSkill.Id}",
                Resource: new BattleResourceChange(BattleResourceKinds.Mp, -mpCost, unit.Mp, unit.Id)));
        }
        if (resolvedSkill.RageCost > 0)
        {
            unit.SpendRage(resolvedSkill.RageCost);
            AddEvent(state, new BattleEvent(
                BattleEventKind.RageChanged,
                unit.Id,
                Detail: $"skill:{resolvedSkill.Id}",
                Resource: new BattleResourceChange(BattleResourceKinds.Rage, -resolvedSkill.RageCost, unit.Rage, unit.Id)));
        }
        resolvedSkill.CurrentCooldown = resolvedSkill.Cooldown;
        UpdateFacingByTarget(unit, target);

        var impactedPositions = ResolveImpactPositions(state.Grid.Topology, unit.Position, target, resolvedSkill.ImpactType, resolvedSkill.ImpactSize)
            .Where(state.Grid.Contains)
            .ToHashSet();
        var targets = BattleSkillTargeting.ResolveEffectiveTargets(state, unit, resolvedSkill, impactedPositions);

        foreach (var targetUnit in targets)
        {
            var hit = ApplySkillDamage(state, unit, targetUnit, resolvedSkill);
            TryGainRageFromTakingDamage(state, unit, targetUnit, hit.Damage);
            if (hit.IsHitConfirmed)
            {
                TriggerHooks(state, HookTiming.OnHitConfirmed, unit, context =>
                {
                    context.Source = unit;
                    context.Target = targetUnit;
                    context.Skill = resolvedSkill;
                    context.DamageAmount = hit.Damage;
                });
                TryTriggerChains(
                    state,
                    BattleChainTimings.AfterSkillHit,
                    unit,
                    targetUnit,
                    [targetUnit],
                    resolvedSkill,
                    hit.Damage,
                    depth: 0);
            }

            if (!hit.SuppressHitEffects)
            {
                ApplySkillBuffs(state, unit, targetUnit, resolvedSkill.Buffs);
            }

            if (!unit.IsAlive)
            {
                // 行动者施法途中被反应/钩子反杀：与移动途中死亡对齐，停止命中剩余目标。
                break;
            }
        }

        if (unit.IsAlive)
        {
            if (resolvedSpecialSkill is not null)
            {
                ApplySpecialSkillEffects(state, unit, targets, resolvedSpecialSkill.Definition.Effects);
            }

            if (targets.Any(targetUnit => state.AreEnemies(unit, targetUnit)))
            {
                TryGainRageFromAttack(state, unit);
            }
        }

        var battleEvent = new BattleEvent(
            BattleEventKind.SkillCast,
            unit.Id,
            Detail: resolvedSkill.Id,
            SkillCast: skillCastInfo);
        AddEvent(state, battleEvent);
        if (unit.IsAlive)
        {
            TriggerHooks(state, HookTiming.AfterSkillCast, unit, context =>
            {
                context.Source = unit;
                context.Skill = resolvedSkill;
            });
            TryTriggerChains(
                state,
                BattleChainTimings.AfterSkillCast,
                unit,
                target: null,
                targets,
                resolvedSkill,
                damage: 0,
                depth: 0);
            EndActionCore(state, unit, committedMainAction: true);
        }
        else
        {
            // 死者收束：不执行 AfterSkillCast 钩子/链与 ActionEnd 阶段（防死者借
            // 治疗触发器等效果复活或继续生效），命令照记供重放。
            CollapseDefeatedActingUnit(state, unit);
        }

        state.RecordCommand(
            BattleCommandKinds.CastSkill,
            unit.Id,
            sourcePosition,
            target,
            targetUnitId,
            skill.Id,
            resolvedSkill.Id,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(
            unit.IsAlive ? string.Empty : "Cast; the acting unit was defeated during the cast.",
            targets.Select(static targetUnit => targetUnit.Id).ToList(),
            [battleEvent],
            impactedPositions.OrderBy(static position => position.Y).ThenBy(static position => position.X).ToList(),
            skillCastInfo);
    }

    private void TryRequestSpecialSkillSpeech(
        BattleState state,
        BattleUnit source,
        SpecialSkillInstance specialSkill)
    {
        var line = BattleSpeechRuntime.TryPickLine(specialSkill.Definition.Speech, GetRandom(state));
        BattleSpeechRuntime.TryEmit(state, source, line);
    }

    private static string GetSkillUnavailableMessage(BattleSkillAvailability availability) =>
        availability.Status switch
        {
            BattleSkillAvailabilityStatus.Cooldown => "Skill is disabled.",
            BattleSkillAvailabilityStatus.Disabled => "Skill is disabled.",
            BattleSkillAvailabilityStatus.NotEnoughMp => "Not enough MP.",
            BattleSkillAvailabilityStatus.NotEnoughRage => "Not enough rage.",
            _ => "Skill is not available.",
        };

    public BattleActionResult UseItem(
        BattleState state,
        string unitId,
        ItemDefinition item,
        string targetUnitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetUnitId);

        var availability = EvaluateItemUse(state, unitId, item, targetUnitId);
        if (!availability.CanUse)
        {
            return BattleActionResult.Failed(availability.Reason);
        }

        var unit = state.GetUnit(unitId);
        var sourcePosition = unit.Position;
        var eventStartIndex = state.Events.Count;
        var target = state.GetUnit(targetUnitId);

        TriggerHooks(state, HookTiming.BeforeItemUse, unit);
        if (!unit.IsAlive)
        {
            // 行动前钩子致死：物品不使用（无 ItemUsed 事件，服务层据此保留背包物品），
            // 按死亡收束模式收束行动——死者不进入 ActionEnd 阶段。
            return CollapseDefeatedActingUnitWithCommand(
                state,
                unit,
                BattleCommandKinds.UseItem,
                sourcePosition,
                eventStartIndex,
                "Item not used; the acting unit was defeated.");
        }

        var effectResult = ItemUseEffectExecutor.Execute(
            item.UseEffects,
            new BattleItemUseEffectContext(this, state, unit, target));
        if (!effectResult.CanApply)
        {
            return BattleActionResult.Failed(effectResult.Reason);
        }
        target.AddItemCooldown(item.Cooldown);
        UpdateFacingByTarget(unit, target.Position);

        var battleEvent = new BattleEvent(BattleEventKind.ItemUsed, unit.Id, Detail: item.Id);
        AddEvent(state, battleEvent);
        TriggerHooks(state, HookTiming.AfterItemUse, unit);
        if (!unit.IsAlive)
        {
            // 物品已使用但 AfterItemUse 钩子致死：收束行动而非让死者进入 ActionEnd 阶段。
            return CollapseDefeatedActingUnitWithCommand(
                state,
                unit,
                BattleCommandKinds.UseItem,
                sourcePosition,
                eventStartIndex,
                "Item used; the acting unit was defeated.",
                battleEvent);
        }

        EndActionCore(state, unit, committedMainAction: true);
        state.RecordCommand(
            BattleCommandKinds.UseItem,
            unit.Id,
            sourcePosition,
            target.Position,
            target.Id,
            itemId: item.Id,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded("Item used.", [target.Id], [battleEvent]);
    }

    public BattleItemAvailability EvaluateItemUse(
        BattleState state,
        string unitId,
        ItemDefinition item,
        string targetUnitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetUnitId);

        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: true);
        if (!validation.Success)
        {
            return BattleItemAvailability.Unavailable(validation.Message);
        }

        if (item.Type != ItemType.Consumable)
        {
            return BattleItemAvailability.Unavailable("该物品不能在战斗中使用。");
        }

        var unit = state.GetUnit(unitId);
        var target = state.TryGetUnit(targetUnitId);
        if (target is null || !target.IsAlive)
        {
            return BattleItemAvailability.Unavailable("物品目标无效。");
        }

        if (target.Id != unit.Id)
        {
            if (state.AreEnemies(unit, target))
            {
                return BattleItemAvailability.Unavailable("物品不能对敌人使用。");
            }

            if (!unit.HasTrait(TraitId.CanUseItemOnAlly))
            {
                return BattleItemAvailability.Unavailable("当前角色不能对队友使用物品。");
            }

            if (state.Grid.Topology.GetDistance(unit.Position, target.Position) > 2)
            {
                return BattleItemAvailability.Unavailable("队友超出物品使用范围。");
            }
        }

        if (target.ItemCooldown > 0 && !unit.HasTrait(TraitId.IgnoreItemCooldown))
        {
            return BattleItemAvailability.Unavailable($"物品仍在冷却，剩余 {target.ItemCooldown} 回合。");
        }

        var requirementFailure = ItemRequirementEvaluator.GetFailure(item, target.Character);
        if (requirementFailure is not null)
        {
            return BattleItemAvailability.Unavailable(requirementFailure);
        }

        var effects = ItemUseEffectExecutor.Analyze(
            item.UseEffects,
            new BattleItemUseEffectContext(this, state, unit, target));
        return effects.CanApply
            ? BattleItemAvailability.Available(unit.Id, target.Id)
            : BattleItemAvailability.Unavailable(effects.Reason);
    }

    public BattleActionResult Rest(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: true);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        var sourcePosition = unit.Position;
        var eventStartIndex = state.Events.Count;
        TriggerHooks(state, HookTiming.BeforeRest, unit);
        if (!unit.IsAlive)
        {
            // 行动前钩子致死：休息整体不再执行（治疗守卫已防复活），按死亡收束模式
            // 收束行动——死者不进入 ActionEnd 阶段，ActionEnd 触发器不被无效果消耗。
            return CollapseDefeatedActingUnitWithCommand(
                state,
                unit,
                BattleCommandKinds.Rest,
                sourcePosition,
                eventStartIndex,
                "Rest aborted; the acting unit was defeated.");
        }

        var recovery = BattleRestCalculator.Roll(unit, GetRandom(state));
        var restoredHp = ApplyHealing(state, unit, unit, recovery.Hp, "rest");
        var restoredMp = ChangeMp(state, unit, unit, recovery.Mp, "rest");

        var battleEvent = new BattleEvent(
            BattleEventKind.Rested,
            unit.Id,
            Rest: new BattleRestRecovery(restoredHp, restoredMp));
        AddEvent(state, battleEvent);
        TriggerHooks(state, HookTiming.AfterRest, unit);
        if (!unit.IsAlive)
        {
            // 休息已执行但 AfterRest 钩子致死：收束行动而非让死者进入 ActionEnd 阶段。
            return CollapseDefeatedActingUnitWithCommand(
                state,
                unit,
                BattleCommandKinds.Rest,
                sourcePosition,
                eventStartIndex,
                "Rest completed; the acting unit was defeated.",
                battleEvent);
        }

        EndActionCore(state, unit, committedMainAction: true);
        state.RecordCommand(
            BattleCommandKinds.Rest,
            unit.Id,
            sourcePosition,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(string.Empty, [unit.Id], [battleEvent]);
    }

    public BattleActionResult EndAction(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return EndActionWithCommand(state, unitId, BattleCommandKinds.EndAction, "Action ended.");
    }

    public BattleActionResult Wait(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return EndActionWithCommand(
            state,
            unitId,
            BattleCommandKinds.Wait,
            "Waited.",
            BattleEventKind.Waited);
    }

    public BattleActionResult Guard(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return EndActionWithCommand(
            state,
            unitId,
            BattleCommandKinds.Guard,
            "Guarded.",
            BattleEventKind.Guarded,
            configure: (unit, context) =>
            {
                unit.SetGuarding(true);
                context.MarkGuarding();
            },
            committedMainAction: true);
    }

    public BattleActionResult SelectReaction(BattleState state, string unitId, string reactionId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(reactionId);

        var normalizedReactionId = reactionId.Trim();
        if (!_reactionsById.ContainsKey(normalizedReactionId))
        {
            return BattleActionResult.Failed($"Battle reaction '{normalizedReactionId}' is not defined.");
        }

        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: false);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        if (!CanSelectReaction(unit, _reactionsById[normalizedReactionId]))
        {
            return BattleActionResult.Failed($"Battle reaction '{normalizedReactionId}' cannot be selected by unit '{unitId}'.");
        }

        return EndActionWithCommand(
            state,
            unitId,
            BattleCommandKinds.SelectReaction,
            "Reaction selected.",
            BattleEventKind.ReactionSelected,
            detail: normalizedReactionId,
            reactionId: normalizedReactionId,
            configure: (unit, context) =>
            {
                unit.SelectReaction(normalizedReactionId);
                context.SetReaction(normalizedReactionId);
            },
            committedMainAction: true);
    }

    public BattleActionResult Retreat(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return EndActionWithCommand(
            state,
            unitId,
            BattleCommandKinds.Retreat,
            "Retreated.",
            BattleEventKind.Retreated,
            configure: (unit, context) =>
            {
                unit.SetRetreated(true);
                context.MarkRetreated();
            },
            committedMainAction: true);
    }

    public BattleActionResult Surrender(BattleState state, string unitId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        if (state.IsEnded)
        {
            return BattleActionResult.Failed($"Battle has ended with outcome '{state.Outcome}'.");
        }

        var eventStartIndex = state.Events.Count;
        state.TryEnd(BattleResultProjectionOutcomes.Lose);
        state.RecordCommand(
            BattleCommandKinds.Surrender,
            unitId,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded("Surrendered.", [unitId]);
    }

    public BattleActionResult InteractBattleObject(BattleState state, string unitId, string objectId)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectId);

        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: true);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        var sourcePosition = unit.Position;
        var battleObject = state.TryGetObject(objectId);
        if (battleObject is null)
        {
            return BattleActionResult.Failed($"Battle object '{objectId}' was not found.");
        }

        if (!battleObject.CanInteract)
        {
            return BattleActionResult.Failed($"Battle object '{battleObject.Id}' cannot be interacted with.");
        }

        if (state.Grid.Topology.GetDistance(unit.Position, battleObject.Position) > battleObject.InteractionRange)
        {
            return BattleActionResult.Failed("Battle object is out of interaction range.");
        }

        var eventStartIndex = state.Events.Count;
        UpdateFacingByTarget(unit, battleObject.Position);
        ApplyBattleObjectEffects(state, unit, battleObject);
        battleObject.Consume();
        var battleEvent = new BattleEvent(
            BattleEventKind.BattleObjectInteracted,
            unit.Id,
            Detail: battleObject.Id);
        AddEvent(state, battleEvent);

        if (!unit.IsAlive)
        {
            // 对象效果致死：无论是否消耗主行动都收束行动——否则 CurrentAction 会永久
            // 卡在死者上（死者后续所有行动被存活校验拒绝），时间轴无法推进。
            CollapseDefeatedActingUnit(state, unit);
        }
        else if (battleObject.ConsumeMainAction)
        {
            EndActionCore(state, unit, committedMainAction: true);
        }

        state.RecordCommand(
            BattleCommandKinds.InteractBattleObject,
            unit.Id,
            sourcePosition,
            battleObject.Position,
            battleObjectId: battleObject.Id,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(
            unit.IsAlive ? "Interacted." : "Interacted; the acting unit was defeated.",
            [unit.Id],
            [battleEvent],
            [battleObject.Position]);
    }

    /// <summary>
    /// 行动内死亡（UseItem/Rest 等行动前/行动后钩子致死）的统一收束出口：
    /// <see cref="CollapseDefeatedActingUnit"/> 收束行动（死者不执行 ActionEnd 阶段，
    /// ActionEnd 触发器/钩子不被无效果消耗或施加），命令照记保持"成功结果=一条命令
    /// 轨迹"的重放不变量。调用方负责先确认 <c>!unit.IsAlive</c>。
    /// </summary>
    private BattleActionResult CollapseDefeatedActingUnitWithCommand(
        BattleState state,
        BattleUnit unit,
        string commandKind,
        GridPosition sourcePosition,
        int eventStartIndex,
        string message,
        BattleEvent? battleEvent = null)
    {
        CollapseDefeatedActingUnit(state, unit);
        state.RecordCommand(
            commandKind,
            unit.Id,
            sourcePosition,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(
            message,
            [unit.Id],
            battleEvent is null ? [] : [battleEvent]);
    }

    private BattleActionResult EndActionWithCommand(
        BattleState state,
        string unitId,
        string commandKind,
        string message,
        BattleEventKind? eventKind = null,
        string? detail = null,
        string? reactionId = null,
        Action<BattleUnit, BattleActionContext>? configure = null,
        bool committedMainAction = false)
    {
        var validation = ValidateActingUnit(state, unitId, requireMainActionAvailable: false);
        if (!validation.Success)
        {
            return validation;
        }

        var unit = state.GetUnit(unitId);
        if (committedMainAction && state.CurrentAction?.HasCommittedMainAction == true)
        {
            return BattleActionResult.Failed("Main action has already been committed.");
        }

        var context = state.CurrentAction
            ?? throw new InvalidOperationException("No unit is acting.");
        var sourcePosition = unit.Position;
        var eventStartIndex = state.Events.Count;
        configure?.Invoke(unit, context);
        BattleEvent? battleEvent = null;
        if (eventKind is { } resolvedEventKind)
        {
            battleEvent = new BattleEvent(resolvedEventKind, unit.Id, Detail: detail);
            AddEvent(state, battleEvent);
        }

        EndActionCore(state, unit, committedMainAction);
        state.RecordCommand(
            commandKind,
            unit.Id,
            sourcePosition,
            reactionId: reactionId,
            eventStartIndex: eventStartIndex,
            eventCount: state.Events.Count - eventStartIndex);
        return BattleActionResult.Succeeded(
            message,
            [unit.Id],
            battleEvent is null ? [] : [battleEvent]);
    }
}
