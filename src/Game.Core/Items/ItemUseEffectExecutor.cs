using Game.Core.Definitions;

namespace Game.Core.Items;

public enum ItemUseEffectStatus
{
    Applied,
    NoChange,
    Unsupported,
}

public readonly record struct ItemUseEffectResult(
    ItemUseEffectStatus Status,
    string Reason = "")
{
    public static ItemUseEffectResult Applied() => new(ItemUseEffectStatus.Applied);

    public static ItemUseEffectResult NoChange(string reason) => new(ItemUseEffectStatus.NoChange, reason);

    public static ItemUseEffectResult Unsupported(string reason) => new(ItemUseEffectStatus.Unsupported, reason);
}

public interface IItemUseEffectContext
{
    ItemUseEffectResult RestoreHp(int amount, bool preview);

    ItemUseEffectResult RestoreMp(int amount, bool preview);

    ItemUseEffectResult AddMaxHp(int amount, bool preview);

    ItemUseEffectResult AddMaxMp(int amount, bool preview);

    ItemUseEffectResult AddRage(int amount, bool preview);

    ItemUseEffectResult AddBuff(AddBuffItemUseEffectDefinition effect, bool preview);

    ItemUseEffectResult Detoxify(DetoxifyItemUseEffectDefinition effect, bool preview);

    ItemUseEffectResult ApplyCustom(ItemUseEffectDefinition effect, bool preview);
}

public sealed record ItemUseEffectAnalysis(
    bool CanApply,
    string Reason,
    IReadOnlyList<ItemUseEffectResult> Effects);

public static class ItemUseEffectExecutor
{
    public static ItemUseEffectAnalysis Analyze(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        IItemUseEffectContext context)
    {
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentNullException.ThrowIfNull(context);

        if (effects.Count == 0)
        {
            return new ItemUseEffectAnalysis(false, "物品没有可用效果。", []);
        }

        var results = effects.Select(effect => Apply(effect, context, preview: true)).ToArray();
        var unsupported = results.FirstOrDefault(static result => result.Status == ItemUseEffectStatus.Unsupported);
        if (unsupported.Status == ItemUseEffectStatus.Unsupported)
        {
            return new ItemUseEffectAnalysis(false, unsupported.Reason, results);
        }

        if (!results.Any(static result => result.Status == ItemUseEffectStatus.Applied))
        {
            var reason = results.FirstOrDefault(static result => !string.IsNullOrWhiteSpace(result.Reason)).Reason;
            return new ItemUseEffectAnalysis(
                false,
                string.IsNullOrWhiteSpace(reason) ? "物品对当前目标没有效果。" : reason,
                results);
        }

        return new ItemUseEffectAnalysis(true, string.Empty, results);
    }

    public static ItemUseEffectAnalysis Execute(
        IReadOnlyList<ItemUseEffectDefinition> effects,
        IItemUseEffectContext context)
    {
        var analysis = Analyze(effects, context);
        if (!analysis.CanApply)
        {
            return analysis;
        }

        var results = effects.Select(effect => Apply(effect, context, preview: false)).ToArray();
        return new ItemUseEffectAnalysis(true, string.Empty, results);
    }

    private static ItemUseEffectResult Apply(
        ItemUseEffectDefinition effect,
        IItemUseEffectContext context,
        bool preview) =>
        effect switch
        {
            AddHpItemUseEffectDefinition hp => context.RestoreHp(hp.Value, preview),
            AddMpItemUseEffectDefinition mp => context.RestoreMp(mp.Value, preview),
            AddHpPercentItemUseEffectDefinition hpPercent =>
                context is IItemUsePercentEffectContext hpContext
                    ? context.RestoreHp(checked(hpContext.MaxHp * hpPercent.Value / 100), preview)
                    : ItemUseEffectResult.Unsupported("当前上下文不支持百分比气血恢复。"),
            AddMpPercentItemUseEffectDefinition mpPercent =>
                context is IItemUsePercentEffectContext mpContext
                    ? context.RestoreMp(checked(mpContext.MaxMp * mpPercent.Value / 100), preview)
                    : ItemUseEffectResult.Unsupported("当前上下文不支持百分比内力恢复。"),
            AddMaxHpItemUseEffectDefinition maxHp => context.AddMaxHp(maxHp.Value, preview),
            AddMaxMpItemUseEffectDefinition maxMp => context.AddMaxMp(maxMp.Value, preview),
            AddRageItemUseEffectDefinition rage => context.AddRage(rage.Value, preview),
            AddBuffItemUseEffectDefinition buff => context.AddBuff(buff, preview),
            DetoxifyItemUseEffectDefinition detoxify => context.Detoxify(detoxify, preview),
            _ => context.ApplyCustom(effect, preview),
        };
}

public interface IItemUsePercentEffectContext
{
    int MaxHp { get; }

    int MaxMp { get; }
}
