using System.Text.Json.Serialization;

namespace Game.Core.Dungeon;

public enum DungeonDifficulty { Normal, Hard, Nightmare, Hell }

public sealed record DungeonRoomDefinition(
    string Id,
    string Name,
    string Description,
    string? BattleId,
    IReadOnlyList<string>? RewardItemIds,
    int ExpReward);

public sealed record DungeonDefinition(
    string Id,
    string Name,
    string Description,
    DungeonDifficulty Difficulty,
    int RequiredLevel,
    int MaxAttemptsPerDay,
    IReadOnlyList<DungeonRoomDefinition> Rooms,
    string? BossRoomId = null);

public sealed class DungeonInstance
{
    public DungeonDefinition Definition { get; }

    [JsonInclude]
    public int CurrentRoomIndex { get; private set; }

    [JsonInclude]
    public bool IsCompleted { get; private set; }

    [JsonInclude]
    public bool IsFailed { get; private set; }

    [JsonInclude]
    public int TotalExpEarned { get; private set; }

    public List<string> ItemsCollected { get; set; } = new();

    [JsonConstructor]
    public DungeonInstance(DungeonDefinition def) => Definition = def;

    public DungeonRoomDefinition CurrentRoom =>
        Definition.Rooms[Math.Min(CurrentRoomIndex, Definition.Rooms.Count - 1)];

    public bool IsBossRoom => CurrentRoom.BattleId is not null
        && CurrentRoom.BattleId == Definition.BossRoomId;

    public bool Advance()
    {
        if (CurrentRoomIndex >= Definition.Rooms.Count - 1)
        {
            IsCompleted = true;
            return false;
        }
        CurrentRoomIndex++;
        return true;
    }

    public void AddRoomReward(int exp, string? itemId)
    {
        TotalExpEarned += exp;
        if (itemId is not null) ItemsCollected.Add(itemId);
    }

    public void Fail() => IsFailed = true;
}

/// <summary>
/// 副本状态（持久化）。
/// </summary>
public sealed class DungeonState
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> DailyCompletions { get; } = new();

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, int> DailyClaims { get; } = new();

    public DateTime LastDailyReset { get; set; } = DateTime.MinValue;

    public bool CanEnter(string dungeonId, int dailyLimit, DateTime todayUtc)
    {
        EnsureReset(todayUtc);
        return DailyCompletions.GetValueOrDefault(dungeonId) < dailyLimit;
    }

    public void RecordEntry(string dungeonId, DateTime todayUtc)
    {
        EnsureReset(todayUtc);
        DailyCompletions.TryGetValue(dungeonId, out var c);
        DailyCompletions[dungeonId] = c + 1;
    }

    public bool CanClaimDaily(string dungeonId, DateTime todayUtc)
    {
        EnsureReset(todayUtc);
        return !DailyClaims.ContainsKey(dungeonId);
    }

    public void RecordDailyClaim(string dungeonId, DateTime todayUtc)
    {
        EnsureReset(todayUtc);
        DailyClaims[dungeonId] = 1;
    }

    private void EnsureReset(DateTime todayUtc)
    {
        if (LastDailyReset < todayUtc)
        {
            DailyCompletions.Clear();
            DailyClaims.Clear();
            LastDailyReset = todayUtc;
        }
    }
}
