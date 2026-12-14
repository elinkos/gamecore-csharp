using Game.Core.Definitions;
using Game.Core.Items;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Quest;

namespace Game.Application;

public sealed class ItemUseService
{
    private readonly GameSession _session;

    public ItemUseService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;
    private GameConfig Config => _session.Config;

    public ItemUseAnalysis Analyze(InventoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var support = ResolveSupport(entry);
        if (!support.IsSupported)
        {
            return new ItemUseAnalysis(false, support.Message, []);
        }

        var targets = State.Party.Members
            .Select(character => AnalyzeTarget(entry, character))
            .ToList();
        return new ItemUseAnalysis(true, support.Message, targets);
    }

    public ItemUseTargetCandidate AnalyzeTarget(InventoryEntry entry, CharacterInstance character)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(character);

        var support = ResolveSupport(entry);
        if (!support.IsSupported)
        {
            return ItemUseTargetCandidate.Disabled(character.Id, support.Message);
        }

        var requirementFailure = ItemRequirementEvaluator.GetFailure(entry.Definition, character);
        if (requirementFailure is not null)
        {
            return ItemUseTargetCandidate.Disabled(character.Id, requirementFailure);
        }

        var specificFailure = ValidateSpecificTarget(support.Kind, support.Effects, entry, character);
        if (specificFailure is not null)
        {
            return ItemUseTargetCandidate.Disabled(character.Id, specificFailure);
        }

        return ItemUseTargetCandidate.Enabled(character.Id);
    }

    public ItemUseResult Use(InventoryEntry entry, string targetCharacterId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetCharacterId);

        if (!State.Inventory.Entries.Any(candidate => ReferenceEquals(candidate, entry)))
        {
            return ItemUseResult.Failed("物品已不在背包中。");
        }

        var target = State.Party.GetMember(targetCharacterId);
        var candidate = AnalyzeTarget(entry, target);
        if (!candidate.CanUse)
        {
            return ItemUseResult.Failed(candidate.Reason);
        }

        var support = ResolveSupport(entry);
        if (!support.IsSupported)
        {
            return ItemUseResult.Failed(support.Message);
        }

        var result = support.Kind switch
        {
            ItemUseKind.Equipment => UseEquipment(entry, target),
            ItemUseKind.SkillBook => UseSkillBook(entry, target, support.Effects),
            ItemUseKind.SpecialSkillBook => UseSpecialSkillBook(entry, target, support.Effects),
            ItemUseKind.TalentBook => UseTalentBook(entry, target, support.Effects),
            ItemUseKind.Booster => UseBooster(entry, target, support.Effects),
            ItemUseKind.Consumable => UseConsumable(entry, target, support.Effects),
            _ => ItemUseResult.Failed("该物品暂不可使用。"),
        };
        if (result.Success)
        {
            _session.QuestService.RecordItemUsed(entry.Definition.Id);
            _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.UseItem), entry.Definition.Id);
        }

        return result;
    }

    private ItemUseResult UseEquipment(InventoryEntry entry, CharacterInstance target)
    {
        switch (entry)
        {
            case StackInventoryEntry { Item: EquipmentDefinition equipmentDefinition }:
                _session.InventoryService.EquipFromStack(target, equipmentDefinition);
                return ItemUseResult.Succeeded($"【{target.Name}】装备【{equipmentDefinition.Name}】");

            case EquipmentInstanceInventoryEntry equipmentEntry:
                _session.InventoryService.EquipInstance(target, equipmentEntry.Equipment.Id);
                return ItemUseResult.Succeeded($"【{target.Name}】装备【{equipmentEntry.Equipment.Definition.Name}】");

            default:
                return ItemUseResult.Failed("该装备条目无效。");
        }
    }

    private ItemUseResult UseSkillBook(
        InventoryEntry entry,
        CharacterInstance target,
        IReadOnlyList<ItemUseEffectDefinition> effects)
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case GrantExternalSkillItemUseEffectDefinition externalSkill:
                {
                    var level = ResolveTargetSkillLevel(
                        target.GetExternalSkillLevel(externalSkill.SkillId),
                        externalSkill.Level,
                        _session.SkillMasteryService.GetEffectiveMaxLevel(externalSkill.SkillId));
                    _session.CharacterService.LearnExternalSkill(
                        target,
                        externalSkill.SkillId,
                        level);
                    break;
                }
                case GrantInternalSkillItemUseEffectDefinition internalSkill:
                {
                    var level = ResolveTargetSkillLevel(
                        target.GetInternalSkillLevel(internalSkill.SkillId),
                        internalSkill.Level,
                        _session.SkillMasteryService.GetEffectiveMaxLevel(internalSkill.SkillId));
                    _session.CharacterService.LearnInternalSkill(
                        target,
                        internalSkill.SkillId,
                        level);
                    break;
                }
            }
        }

        return ItemUseResult.Succeeded("");
    }

    private ItemUseResult UseSpecialSkillBook(
        InventoryEntry entry,
        CharacterInstance target,
        IReadOnlyList<ItemUseEffectDefinition> effects)
    {
        foreach (var effect in effects.OfType<GrantSpecialSkillItemUseEffectDefinition>())
        {
            _session.CharacterService.LearnSpecialSkill(target, effect.SkillId);
        }

        return ItemUseResult.Succeeded("");
    }

    private ItemUseResult UseTalentBook(
        InventoryEntry entry,
        CharacterInstance target,
        IReadOnlyList<ItemUseEffectDefinition> effects)
    {
        foreach (var effect in effects.OfType<GrantTalentItemUseEffectDefinition>())
        {
            _session.CharacterService.LearnTalent(target, effect.TalentId);
        }

        _session.InventoryService.RemoveItem(entry.Definition);
        return ItemUseResult.Succeeded("");
    }

    private ItemUseResult UseBooster(
        InventoryEntry entry,
        CharacterInstance target,
        IReadOnlyList<ItemUseEffectDefinition> effects)
    {
        var effectResult = ItemUseEffectExecutor.Execute(effects, new PersistentItemUseEffectContext(target));
        if (!effectResult.CanApply)
        {
            return ItemUseResult.Failed(effectResult.Reason);
        }

        target.RebuildSnapshot();
        _session.InventoryService.RemoveItem(entry.Definition);
        _session.Events.Publish(new CharacterChangedEvent(target.Id));
        return ItemUseResult.Succeeded($"【{target.Name}】使用【{entry.Definition.Name}】");
    }

    private ItemUseResult UseConsumable(
        InventoryEntry entry,
        CharacterInstance target,
        IReadOnlyList<ItemUseEffectDefinition> effects)
    {
        var context = new PersistentItemUseEffectContext(target);
        var effectResult = ItemUseEffectExecutor.Execute(effects, context);
        if (!effectResult.CanApply)
        {
            return ItemUseResult.Failed(effectResult.Reason);
        }

        _session.InventoryService.RemoveItem(entry.Definition);
        _session.Events.Publish(new CharacterChangedEvent(target.Id));
        return ItemUseResult.Succeeded(
            $"【{target.Name}】使用【{entry.Definition.Name}】 HP +{context.RestoredHp} MP +{context.RestoredMp}");
    }

    private static ItemUseSupport ResolveSupport(InventoryEntry entry)
    {
        var item = entry.Definition;
        if (item is EquipmentDefinition)
        {
            return ItemUseSupport.Supported(ItemUseKind.Equipment, "请选择装备目标。", item.UseEffects);
        }

        return item.Type switch
        {
            ItemType.Consumable => IsSupportedConsumable(item)
                ? ItemUseSupport.Supported(ItemUseKind.Consumable, "请选择使用目标。", item.UseEffects)
                : ItemUseSupport.Unsupported("该消耗品的效果只能在战斗中使用。"),
            ItemType.Utility => ItemUseSupport.Unsupported("该道具暂无可用效果。"),
            ItemType.QuestItem => ItemUseSupport.Unsupported("剧情物品暂不可主动使用。"),
            ItemType.SkillBook => ResolveSkillBookSupport(item),
            ItemType.SpecialSkillBook => item.UseEffects.OfType<GrantSpecialSkillItemUseEffectDefinition>().Any()
                ? ItemUseSupport.Supported(ItemUseKind.SpecialSkillBook, "请选择研习目标。", item.UseEffects)
                : ItemUseSupport.Unsupported("该绝技书没有可用学习效果。"),
            ItemType.TalentBook => item.UseEffects.OfType<GrantTalentItemUseEffectDefinition>().Any()
                ? ItemUseSupport.Supported(ItemUseKind.TalentBook, "请选择研习目标。", item.UseEffects)
                : ItemUseSupport.Unsupported("该天赋书没有可用学习效果。"),
            ItemType.Booster => IsSupportedBooster(item)
                ? ItemUseSupport.Supported(ItemUseKind.Booster, "请选择使用目标。", item.UseEffects)
                : ItemUseSupport.Unsupported("该强化道具暂无可用效果。"),
            _ => ItemUseSupport.Unsupported("该物品暂不可使用。"),
        };
    }

    private static ItemUseSupport ResolveSkillBookSupport(ItemDefinition item)
    {
        var hasSkillEffect = item.UseEffects.Any(effect =>
            effect is GrantExternalSkillItemUseEffectDefinition ||
            effect is GrantInternalSkillItemUseEffectDefinition);
        return hasSkillEffect
            ? ItemUseSupport.Supported(ItemUseKind.SkillBook, "请选择研习目标。", item.UseEffects)
            : ItemUseSupport.Unsupported("该道术书没有可用研习效果。");
    }

    private static bool IsSupportedBooster(ItemDefinition item) =>
        item.UseEffects.Count > 0 &&
        item.UseEffects.All(effect =>
            effect is AddMaxHpItemUseEffectDefinition ||
            effect is AddMaxMpItemUseEffectDefinition);

    private static bool IsSupportedConsumable(ItemDefinition item) =>
        item.UseEffects.Count > 0 &&
        item.UseEffects.All(effect =>
            effect is AddHpItemUseEffectDefinition ||
            effect is AddMpItemUseEffectDefinition ||
            effect is AddHpPercentItemUseEffectDefinition ||
            effect is AddMpPercentItemUseEffectDefinition);

    private string? ValidateSpecificTarget(
        ItemUseKind kind,
        IReadOnlyList<ItemUseEffectDefinition> effects,
        InventoryEntry entry,
        CharacterInstance target) =>
        kind switch
        {
            ItemUseKind.Equipment => null,
            ItemUseKind.SkillBook => ValidateSkillBookTarget(effects, target),
            ItemUseKind.SpecialSkillBook => ValidateSpecialSkillTarget(effects, target),
            ItemUseKind.TalentBook => ValidateTalentBookTarget(effects, target),
            ItemUseKind.Booster => null,
            ItemUseKind.Consumable => ValidateConsumableTarget(effects, target),
            _ => "该物品暂不可使用。",
        };

    private string? ValidateSkillBookTarget(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        CharacterInstance target)
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case GrantExternalSkillItemUseEffectDefinition externalSkill:
                {
                    var currentLevel = target.GetExternalSkillLevel(externalSkill.SkillId);
                    if (currentLevel is not null &&
                        currentLevel.Value >= ResolveEffectiveMaxLevel(
                            externalSkill.Level,
                            _session.SkillMasteryService.GetEffectiveMaxLevel(externalSkill.SkillId)))
                    {
                        return "该外功已达上限";
                    }
                    break;
                }
                case GrantInternalSkillItemUseEffectDefinition internalSkill:
                {
                    var currentLevel = target.GetInternalSkillLevel(internalSkill.SkillId);
                    if (currentLevel is not null &&
                        currentLevel.Value >= ResolveEffectiveMaxLevel(
                            internalSkill.Level,
                            _session.SkillMasteryService.GetEffectiveMaxLevel(internalSkill.SkillId)))
                    {
                        return "该内功已达上限";
                    }
                    break;
                }
            }
        }

        return null;
    }

    private static string? ValidateSpecialSkillTarget(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        CharacterInstance target)
    {
        foreach (var effect in effects.OfType<GrantSpecialSkillItemUseEffectDefinition>())
        {
            if (target.GetSpecialSkills().Any(skill => string.Equals(skill.Definition.Id, effect.SkillId, StringComparison.Ordinal)))
            {
                return "已领悟该绝技";
            }
        }

        return null;
    }

    private static string? ValidateTalentBookTarget(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        CharacterInstance target)
    {
        foreach (var effect in effects.OfType<GrantTalentItemUseEffectDefinition>())
        {
            if (target.HasTalent(effect.TalentId))
            {
                return "已习得该天赋";
            }
        }

        return null;
    }

    private static string? ValidateConsumableTarget(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        CharacterInstance target)
    {
        var canRestoreHp = effects.Any(effect =>
            effect is AddHpItemUseEffectDefinition ||
            effect is AddHpPercentItemUseEffectDefinition) &&
            target.CurrentHp < target.MaxHp;
        var canRestoreMp = effects.Any(effect =>
            effect is AddMpItemUseEffectDefinition ||
            effect is AddMpPercentItemUseEffectDefinition) &&
            target.CurrentMp < target.MaxMp;

        return canRestoreHp || canRestoreMp
            ? null
            : "气血和内力已满";
    }

    private static int ResolveTargetSkillLevel(int? currentLevel, int? effectLevel, int configuredMaxLevel)
    {
        var targetLevel = ResolveEffectiveMaxLevel(effectLevel, configuredMaxLevel);
        return currentLevel is null
            ? targetLevel
            : Math.Max(currentLevel.Value, targetLevel);
    }

    private static int ResolveEffectiveMaxLevel(int? effectLevel, int configuredMaxLevel) =>
        effectLevel ?? configuredMaxLevel;

    private enum ItemUseKind
    {
        Equipment,
        SkillBook,
        SpecialSkillBook,
        TalentBook,
        Booster,
        Consumable,
    }

    private sealed record ItemUseSupport(
        bool IsSupported,
        ItemUseKind Kind,
        string Message,
        IReadOnlyList<ItemUseEffectDefinition> Effects)
    {
        public static ItemUseSupport Supported(
            ItemUseKind kind,
            string message,
            IReadOnlyList<ItemUseEffectDefinition> effects) =>
            new(true, kind, message, effects);

        public static ItemUseSupport Unsupported(string message) =>
            new(false, default, message, []);
    }

    private sealed class PersistentItemUseEffectContext : IItemUseEffectContext, IItemUsePercentEffectContext
    {
        private readonly CharacterInstance _target;

        public PersistentItemUseEffectContext(CharacterInstance target)
        {
            _target = target;
        }

        public int MaxHp => _target.MaxHp;

        public int MaxMp => _target.MaxMp;

        public int RestoredHp { get; private set; }

        public int RestoredMp { get; private set; }

        public ItemUseEffectResult RestoreHp(int amount, bool preview)
        {
            if (amount <= 0 || _target.CurrentHp >= _target.MaxHp)
            {
                return ItemUseEffectResult.NoChange("目标气血已满。");
            }

            if (!preview)
            {
                RestoredHp += _target.RestoreHp(amount);
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult RestoreMp(int amount, bool preview)
        {
            if (amount <= 0 || _target.CurrentMp >= _target.MaxMp)
            {
                return ItemUseEffectResult.NoChange("目标内力已满。");
            }

            if (!preview)
            {
                RestoredMp += _target.RestoreMp(amount);
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult AddMaxHp(int amount, bool preview)
        {
            if (amount <= 0)
            {
                return ItemUseEffectResult.NoChange("气血上限没有变化。");
            }

            if (!preview)
            {
                _target.AddBaseStat(StatType.MaxHp, amount);
                _target.RestoreHp(amount);
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult AddMaxMp(int amount, bool preview)
        {
            if (amount <= 0)
            {
                return ItemUseEffectResult.NoChange("内力上限没有变化。");
            }

            if (!preview)
            {
                _target.AddBaseStat(StatType.MaxMp, amount);
                _target.RestoreMp(amount);
            }
            return ItemUseEffectResult.Applied();
        }

        public ItemUseEffectResult AddRage(int amount, bool preview) =>
            ItemUseEffectResult.Unsupported("增加怒气的物品只能在战斗中使用。");

        public ItemUseEffectResult AddBuff(AddBuffItemUseEffectDefinition effect, bool preview) =>
            ItemUseEffectResult.Unsupported("施加战斗状态的物品只能在战斗中使用。");

        public ItemUseEffectResult Detoxify(DetoxifyItemUseEffectDefinition effect, bool preview) =>
            ItemUseEffectResult.Unsupported("解毒物品只能在战斗中使用。");

        public ItemUseEffectResult ApplyCustom(ItemUseEffectDefinition effect, bool preview) =>
            ItemUseEffectResult.Unsupported($"效果 {effect.GetType().Name} 不能在当前场景使用。");
    }
}

public sealed record ItemUseAnalysis(
    bool IsSupported,
    string Message,
    IReadOnlyList<ItemUseTargetCandidate> Targets);

public sealed record ItemUseTargetCandidate(
    string CharacterId,
    bool CanUse,
    string Reason)
{
    public static ItemUseTargetCandidate Enabled(string characterId) =>
        new(characterId, true, string.Empty);

    public static ItemUseTargetCandidate Disabled(string characterId, string reason) =>
        new(characterId, false, reason);
}

public sealed record ItemUseResult(
    bool Success,
    string Message)
{
    public static ItemUseResult Succeeded(string message = "") => new(true, message);

    public static ItemUseResult Failed(string message) => new(false, message);
}
