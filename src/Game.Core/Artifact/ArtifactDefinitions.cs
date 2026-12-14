using System.Text.Json.Serialization;

namespace Game.Core.Artifact;

/// <summary>
/// 法宝品阶。
/// </summary>
public enum ArtifactTier
{
    Common,     // 下品法器
    Uncommon,   // 中品法器
    Rare,       // 上品法器
    Epic,       // 极品法器
    Legendary,  // 灵宝
    Mythic,     // 仙器
    Divine,     // 圣器
    Primordial, // 混沌至宝
}

/// <summary>
/// 法宝功能类型。
/// </summary>
public enum ArtifactCategory
{
    Attack,     // 攻击型
    Defense,    // 防御型
    Support,    // 辅助型
    Control,    // 控制型
    Space,      // 空间型
    Special,    // 特殊型
}

/// <summary>
/// 法宝基础定义。
/// </summary>
public sealed record ArtifactDefinition(
    string Id,
    string Name,
    string Description,
    ArtifactTier Tier,
    ArtifactCategory Category,
    int RequiredLevel,
    IReadOnlyDictionary<string, int> BaseStats,  // StatType → 值
    IReadOnlyList<string> UnlockableSkillIds,    // 可解锁的法宝技能
    double BaseSynergy = 0.1);                   // 基础契合度

/// <summary>
/// 法宝实例（运行时）。
/// </summary>
public sealed class ArtifactInstance
{
    public string Id { get; }          // 实例ID
    public ArtifactDefinition Definition { get; }

    [JsonInclude]
    public int Level { get; private set; } = 1;

    [JsonInclude]
    public int Experience { get; private set; }

    [JsonInclude]
    public double Synergy { get; private set; } // 契合度 0.0-1.0

    public HashSet<string> UnlockedSkillIds { get; set; } = new();

    [JsonInclude]
    public string? OwnerId { get; private set; }

    [JsonConstructor]
    public ArtifactInstance(string id, ArtifactDefinition definition)
    {
        Id = id;
        Definition = definition;
        Synergy = definition.BaseSynergy;
    }

    /// <summary>添加经验。</summary>
    public void AddExperience(int amount)
    {
        Experience += amount;
        while (Experience >= GetExpForNextLevel())
        {
            Experience -= GetExpForNextLevel();
            Level++;
        }
    }

    /// <summary>提升契合度。</summary>
    public void AddSynergy(double amount)
    {
        Synergy = Math.Min(1.0, Synergy + amount);
    }

    /// <summary>认主。</summary>
    public void BindTo(string characterId)
    {
        OwnerId = characterId;
    }

    public static ArtifactInstance Restore(
        string id,
        ArtifactDefinition definition,
        int level,
        int experience,
        double synergy,
        IEnumerable<string> unlockedSkillIds,
        string? ownerId)
    {
        var instance = new ArtifactInstance(id, definition)
        {
            Level = level,
            Experience = experience,
            Synergy = synergy,
            OwnerId = ownerId,
        };
        instance.UnlockedSkillIds.UnionWith(unlockedSkillIds);
        return instance;
    }

    /// <summary>根据契合度获取解锁的技能数。</summary>
    public int GetUnlockableSkillCount() => Synergy switch
    {
        >= 0.9 => Definition.UnlockableSkillIds.Count,
        >= 0.7 => Math.Min(Definition.UnlockableSkillIds.Count, 3),
        >= 0.5 => Math.Min(Definition.UnlockableSkillIds.Count, 2),
        >= 0.3 => 1,
        _ => 0,
    };

    private static int GetExpForNextLevel() => 100; // 简化，每级100经验
}

/// <summary>
/// 法宝状态（持久化）。
/// </summary>
public sealed class ArtifactInventory
{
    /// <summary>已获取的法宝实例索引。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, ArtifactInstance> Artifacts { get; } = new();

    /// <summary>各角色当前装备的法宝实例ID。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, string> EquippedArtifactIds { get; } = new();

    /// <summary>添加法宝。</summary>
    public void AddArtifact(ArtifactInstance artifact) =>
        Artifacts[artifact.Id] = artifact;

    /// <summary>装备法宝到角色。</summary>
    public bool EquipTo(string artifactId, string characterId)
    {
        if (!Artifacts.ContainsKey(artifactId)) return false;
        EquippedArtifactIds[characterId] = artifactId;
        return true;
    }

    /// <summary>卸下法宝。</summary>
    public void Unequip(string characterId) =>
        EquippedArtifactIds.Remove(characterId);
}
