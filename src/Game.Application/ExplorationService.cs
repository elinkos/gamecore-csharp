using Game.Foundation.Abstractions;
using Game.Core.Model;

namespace Game.Application;

/// <summary>
/// 探索与机缘系统。
/// 对应设计文档 05_任务副本/探索与机缘系统.md。
/// 提供地点探索、机缘触发、秘境探索等故事引擎调用接口。
/// </summary>
public sealed class ExplorationService
{
    private readonly GameSession _session;

    public ExplorationService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private IRandomService RandomService => _session.RandomService;

    /// <summary>
    /// 获取指定地点的探索收益描述（数值基于角色属性）。
    /// </summary>
    public ExplorationResult ExploreLocation(string locationType, string characterId)
    {
        if (!_session.PartyService.TryFindRosterMember(characterId, out var character))
            return new ExplorationResult(false, "角色不存在", 0, []);

        var luck = character.BaseStats.GetValueOrDefault(StatType.Fuyuan, 50);
        var perception = character.BaseStats.GetValueOrDefault(StatType.Dingli, 50);

        var success = RandomService.NextDouble() < 0.6 + luck / 500.0;
        if (!success)
            return new ExplorationResult(false, "探索一无所获", 0, []);

        var items = GenerateLoot(locationType, luck);
        foreach (var (itemId, qty) in items)
        {
            _session.InventoryService.AddItem(itemId, qty);
        }

        return new ExplorationResult(true, "探索获得了一些物品！", (int)(luck * 0.5), items);
    }

    /// <summary>
    /// 尝试触发紧急机缘事件。
    /// </summary>
    public string? TryTriggerFortuneEvent(string characterId)
    {
        if (!_session.PartyService.TryFindRosterMember(characterId, out var character))
            return null;

        var luck = character.BaseStats.GetValueOrDefault(StatType.Fuyuan, 50);
        if (RandomService.NextDouble() >= luck / 300.0)
            return null;

        return RandomService.Next(0, 3) switch
        {
            0 => "你在路边发现了一株罕见的灵药。",
            1 => "一位隐士高人指点你修行之道。",
            _ => "你偶然发现了一个隐蔽的宝藏。",
        };
    }

    private static List<(string ItemId, int Quantity)> GenerateLoot(string locationType, int luck)
    {
        var bonus = luck / 50;
        return locationType switch
        {
            "village" => [("herb_basic", 1 + bonus)],
            "wild" => [("herb_basic", 2 + bonus), ("material_common", 1)],
            "mountain" => [("herb_rare", 1), ("material_uncommon", 1)],
            "ruin" => [("equipment_blueprint", 1), ("material_rare", 1)],
            "secret" => [("herb_legendary", 1), ("skill_tome", 1)],
            _ => [("herb_basic", 1)],
        };
    }
}

public readonly record struct ExplorationResult(
    bool Success,
    string Message,
    int ExplorationPoints,
    IReadOnlyList<(string ItemId, int Quantity)> Loot);
