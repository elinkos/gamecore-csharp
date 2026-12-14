using System.Text.Json.Serialization;

namespace Game.Core.Quest;

/// <summary>
/// 任务类型。
/// </summary>
public enum QuestType
{
    Main,        // 主线
    Side,        // 支线
    Daily,       // 日常
    Weekly,      // 周常
    Bounty,      // 悬赏
    Fortune,     // 奇遇
    Achievement, // 成就
}

/// <summary>
/// 任务状态。
/// </summary>
public enum QuestStatus
{
    NotStarted,
    InProgress,
    Completed,
    Failed,
    TurnedIn,
}

/// <summary>
/// 任务目标类型。
/// </summary>
public enum ObjectiveType
{
    Kill,          // 击杀指定敌人 × N
    Collect,       // 收集物品 × N
    Talk,          // 与NPC对话
    Explore,       // 到达地点
    Craft,         // 制作物品
    UseItem,       // 使用物品
    ReachRealm,    // 达到境界
    Escort,        // 护送
    TriggerEvent,  // 触发事件
}

/// <summary>
/// 任务目标定义。
/// </summary>
public sealed record QuestObjectiveDefinition(
    string Id,
    ObjectiveType Type,
    string TargetId,      // 目标实体ID（怪物/物品/NPC/地点）
    int RequiredCount,    // 所需数量（默认1）
    string Description);  // 目标描述

/// <summary>
/// 任务奖励定义。
/// </summary>
public sealed record QuestRewardItemDefinition(
    string ItemId,
    int Quantity);

public sealed record QuestRewardDefinition(
    int Experience,
    int Gold,
    IReadOnlyList<QuestRewardItemDefinition>? Items = null,
    string? UnlockAchievementId = null,
    int FavorabilityToNpc = 0,
    string? TitleId = null);

public sealed record QuestGenerationDefinition(
    IReadOnlyList<QuestObjectiveDefinition> ObjectivePool,
    int MinObjectives = 1,
    int MaxObjectives = 1,
    int MinRequiredCount = 1,
    int MaxRequiredCount = 1);

/// <summary>
/// 任务定义。
/// 对应设计文档 05_任务副本/任务系统详解.md。
/// </summary>
public sealed record QuestDefinition(
    string Id,
    string Name,
    string Description,
    QuestType Type,
    int RequiredLevel,
    IReadOnlyList<QuestObjectiveDefinition> Objectives,
    QuestRewardDefinition Reward,
    IReadOnlyList<string>? PrerequisiteQuestIds = null,
    string? GiverNpcId = null,
    string? TurnInNpcId = null,
    bool IsRepeatable = false,
    double TimeLimitHours = 0,
    QuestGenerationDefinition? Generation = null);

/// <summary>
/// 任务实例状态（运行时追踪）。
/// </summary>
public sealed class QuestInstance
{
    public string QuestId { get; }

    public string InstanceId { get; }

    public int GenerationSeed { get; }

    public string? RegionId { get; }

    public QuestRewardDefinition? RewardSnapshot { get; }

    [JsonInclude]
    public QuestStatus Status { get; internal set; } = QuestStatus.NotStarted;

    public Dictionary<string, int> ObjectiveProgress { get; set; } = new();

    public IReadOnlyDictionary<string, QuestObjectiveDefinition> ObjectiveSnapshots { get; set; } =
        new Dictionary<string, QuestObjectiveDefinition>(StringComparer.Ordinal);

    [JsonInclude]
    public DateTime AcceptedTime { get; internal set; }

    [JsonInclude]
    public string? AcceptedFromNpcId { get; internal set; }

    [JsonConstructor]
    public QuestInstance(
        string questId,
        string? instanceId = null,
        int generationSeed = 0,
        string? regionId = null,
        QuestRewardDefinition? rewardSnapshot = null,
        IReadOnlyDictionary<string, QuestObjectiveDefinition>? objectiveSnapshots = null)
    {
        QuestId = questId;
        InstanceId = string.IsNullOrWhiteSpace(instanceId) ? questId : instanceId;
        GenerationSeed = generationSeed;
        RegionId = regionId;
        RewardSnapshot = rewardSnapshot;
        if (objectiveSnapshots is not null)
        {
            ObjectiveSnapshots = new Dictionary<string, QuestObjectiveDefinition>(objectiveSnapshots, StringComparer.Ordinal);
        }
    }

    public void Accept(string? npcId, DateTime utcNow)
    {
        Status = QuestStatus.InProgress;
        AcceptedTime = utcNow;
        AcceptedFromNpcId = npcId;
    }

    /// <summary>
    /// 推进目标进度。
    /// </summary>
    /// <returns>目标是否已完成（进度刚好达到要求）</returns>
    public bool AdvanceObjective(string objectiveId, int amount = 1)
    {
        if (Status != QuestStatus.InProgress) return false;

        ObjectiveProgress.TryGetValue(objectiveId, out var current);
        ObjectiveProgress[objectiveId] = current + amount;
        return ObjectiveProgress[objectiveId] >= GetRequiredCount(objectiveId)
            && current < GetRequiredCount(objectiveId);
    }

    public void Complete()
    {
        if (Status == QuestStatus.InProgress)
            Status = QuestStatus.Completed;
    }

    public void Fail() => Status = QuestStatus.Failed;
    public void TurnIn() => Status = QuestStatus.TurnedIn;

    public int GetProgress(string objectiveId) =>
        ObjectiveProgress.GetValueOrDefault(objectiveId);

    private static int GetRequiredCount(string objectiveId) => 1; // 由 Definition 设置

    public IReadOnlyCollection<QuestObjectiveDefinition> GetObjectiveDefinitions() => ObjectiveSnapshots.Values.ToArray();
}

/// <summary>
/// 任务系统状态（持久化在 SaveGame/GameState）。
/// </summary>
public sealed class QuestState
{
    /// <summary>当前活跃任务。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, QuestInstance> ActiveQuests { get; } = new();

    /// <summary>已完成的任务ID列表（含已交付）。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public HashSet<string> CompletedQuestIds { get; } = new();

    /// <summary>日常/周常上次重置时间。</summary>
    public DateTime LastDailyReset { get; set; } = DateTime.MinValue;

    /// <summary>日常今日完成计数。</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> DailyCompletionCounts { get; } = new();

    /// <summary>接受任务。时间由调用方注入，本方法保持纯函数。</summary>
    public void AcceptQuest(string questId, string? npcId, DateTime utcNow)
        => AcceptQuestInstance(questId, questId, npcId, utcNow: utcNow);

    public void AcceptQuestInstance(
        string questId,
        string instanceId,
        string? npcId = null,
        int generationSeed = 0,
        string? regionId = null,
        QuestRewardDefinition? rewardSnapshot = null,
        IReadOnlyDictionary<string, QuestObjectiveDefinition>? objectiveSnapshots = null,
        DateTime utcNow = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        if (!ActiveQuests.ContainsKey(instanceId))
        {
            var instance = new QuestInstance(
                questId,
                instanceId,
                generationSeed,
                regionId,
                rewardSnapshot,
                objectiveSnapshots);
            instance.Accept(npcId, utcNow);
            ActiveQuests[instanceId] = instance;
        }
    }

    /// <summary>完成任务。</summary>
    public void CompleteQuest(string questId)
    {
        if (ActiveQuests.TryGetValue(questId, out var instance))
        {
            instance.Complete();
            CompletedQuestIds.Add(questId);
            ActiveQuests.Remove(questId);
        }
    }

    /// <summary>推进目标。</summary>
    public void Advance(string questId, string objectiveId, int amount = 1)
    {
        if (ActiveQuests.TryGetValue(questId, out var instance))
        {
            instance.AdvanceObjective(objectiveId, amount);
        }
    }
}
