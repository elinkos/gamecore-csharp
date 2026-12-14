using System.Text.Json.Serialization;

namespace Game.Core.Faction;

/// <summary>
/// 阵营。
/// </summary>
public enum Alignment { Orthodox, Neutral, Demonic, Secret }

/// <summary>
/// 势力关系。
/// </summary>
public enum FactionRelation { Hostile, Unfriendly, Neutral, Friendly, Allied }

/// <summary>
/// 势力战争状态。
/// </summary>
public enum WarState { None, Preparations, Active, Ceasefire, Resolved }

/// <summary>
/// 势力定义。
/// 对应设计文档 09_世界设定/势力与战争系统.md。
/// </summary>
public sealed record FactionDefinition(
    string Id,
    string Name,
    string Description,
    Alignment Alignment);

/// <summary>
/// 势力运行时状态（持久化）。
/// </summary>
public sealed class FactionState
{
    /// <summary>势力声望 (factionId → 声望值)。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> Reputation { get; } = new();

    /// <summary>势力关系 (factionId → factionId → 关系)。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, Dictionary<string, FactionRelation>> Relations { get; } = new();

    /// <summary>正在进行中的战争。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<FactionWar> ActiveWars { get; } = new();

    /// <summary>已完成的战争。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<FactionWar> CompletedWars { get; } = new();

    /// <summary>获取某势力声望等级。</summary>
    public int GetReputation(string factionId) =>
        Reputation.GetValueOrDefault(factionId);

    /// <summary>增加声望。</summary>
    public void AddReputation(string factionId, int amount)
    {
        Reputation.TryGetValue(factionId, out var current);
        Reputation[factionId] = current + amount;
    }

    /// <summary>获取两势力关系。</summary>
    public FactionRelation GetRelation(string from, string to)
    {
        if (Relations.TryGetValue(from, out var inner)
            && inner.TryGetValue(to, out var relation))
            return relation;
        return FactionRelation.Neutral;
    }

    /// <summary>设置两势力关系。</summary>
    public void SetRelation(string from, string to, FactionRelation relation)
    {
        if (!Relations.ContainsKey(from))
            Relations[from] = new Dictionary<string, FactionRelation>();
        Relations[from][to] = relation;
    }
}

/// <summary>
/// 战争。
/// </summary>
public sealed record FactionWar(
    string Id,
    string AttackerId,
    string DefenderId,
    int AttackerPower,
    int DefenderPower,
    WarState State = WarState.None);
