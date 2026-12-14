using System.Text.Json.Serialization;

namespace Game.Core.WorldBoss;

/// <summary>
/// 世界Boss难度。
/// </summary>
public enum BossDifficulty { Area, World, Legend, Mythic, Ancient }

/// <summary>
/// Boss 阶段触发条件。
/// </summary>
public enum PhaseTrigger { HpBelow75, HpBelow50, HpBelow25, HpBelow10, HpBelow5 }

/// <summary>
/// 阶段效果定义。
/// </summary>
public sealed record BossPhaseEffect(
    PhaseTrigger Trigger,
    string Description,
    double AttackMultiplier = 1.0,
    double DefenseMultiplier = 1.0,
    string? SkillId = null);

/// <summary>
/// 世界Boss定义。
/// 对应设计文档 05_任务副本/世界Boss系统详解.md。
/// </summary>
public sealed record WorldBossDefinition(
    string Id,
    string Name,
    string Description,
    BossDifficulty Difficulty,
    long MaxHp,
    long Attack,
    long Defense,
    double AttackMultiplier,
    double DefenseMultiplier,
    IReadOnlyList<BossPhaseEffect> PhaseEffects,
    IReadOnlyList<string>? RewardItemIds = null,
    long RewardExp = 0);

/// <summary>
/// 世界Boss实例（运行时）。
/// </summary>
public sealed class WorldBossInstance
{
    public WorldBossDefinition Definition { get; }
    public string? InstanceId { get; }

    [JsonInclude]
    public long CurrentHp { get; private set; }

    public bool IsAlive => CurrentHp > 0;
    public bool IsDefeated => CurrentHp <= 0;

    [JsonInclude]
    public int CurrentPhaseIndex { get; private set; } = -1;

    [JsonInclude]
    public long TotalDamageDealt { get; private set; }

    [JsonConstructor]
    public WorldBossInstance(WorldBossDefinition definition, string? instanceId = null)
    {
        Definition = definition;
        CurrentHp = definition.MaxHp;
        InstanceId = instanceId;
    }

    /// <summary>承受伤害，检查阶段转换。</summary>
    public BossPhaseEffect? TakeDamage(long damage)
    {
        if (!IsAlive) return null;

        var actualDamage = Math.Min(damage, CurrentHp);
        CurrentHp -= actualDamage;
        TotalDamageDealt += actualDamage;

        // 检查阶段触发
        var hpPercent = (double)CurrentHp / Definition.MaxHp;
        for (var i = Definition.PhaseEffects.Count - 1; i >= 0; i--)
        {
            var effect = Definition.PhaseEffects[i];
            if (i > CurrentPhaseIndex && IsPhaseTriggered(effect.Trigger, hpPercent))
            {
                CurrentPhaseIndex = i;
                return effect;
            }
        }

        return null;
    }

    private static bool IsPhaseTriggered(PhaseTrigger trigger, double hpPercent) => trigger switch
    {
        PhaseTrigger.HpBelow75 => hpPercent <= 0.75,
        PhaseTrigger.HpBelow50 => hpPercent <= 0.50,
        PhaseTrigger.HpBelow25 => hpPercent <= 0.25,
        PhaseTrigger.HpBelow10 => hpPercent <= 0.10,
        PhaseTrigger.HpBelow5 => hpPercent <= 0.05,
        _ => false,
    };

    public static WorldBossInstance Restore(
        WorldBossDefinition definition,
        string? instanceId,
        long currentHp,
        int currentPhaseIndex,
        long totalDamageDealt) =>
        new(definition, instanceId)
        {
            CurrentHp = currentHp,
            CurrentPhaseIndex = currentPhaseIndex,
            TotalDamageDealt = totalDamageDealt,
        };
}

/// <summary>
/// 世界Boss状态（持久化）。
/// </summary>
public sealed class WorldBossState
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public List<WorldBossInstance> ActiveBosses { get; } = new();

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, long> PlayerDamageRankings { get; } = new(); // playerId → damage

    public DateTime LastDefeatedTime { get; set; }
    public int DefeatCount { get; set; }

    public void SpawnBoss(WorldBossDefinition def, string instanceId)
    {
        ActiveBosses.Add(new WorldBossInstance(def, instanceId));
    }

    public void RecordDamage(string playerId, long damage)
    {
        PlayerDamageRankings.TryGetValue(playerId, out var current);
        PlayerDamageRankings[playerId] = current + damage;
    }
}
