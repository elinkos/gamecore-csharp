using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Core.Activity;

/// <summary>
/// 活动周期类型。
/// </summary>
public enum ActivityCycle { Daily, Weekly }

/// <summary>
/// 活动类型。
/// </summary>
public enum ActivityCategory { Cultivation, Life, Social, Combat }

/// <summary>
/// 活动定义。
/// </summary>
public sealed record ActivityDefinition(
    string Id,
    string Name,
    string Description,
    ActivityCycle Cycle,
    ActivityCategory Category,
    int MaxCompletions,
    int PointsReward,
    int ExpReward,
    IReadOnlyList<string>? ItemRewardIds = null);

public sealed record ActivityRewardDefinition(
    int Silver = 0,
    int Exp = 0,
    IReadOnlyList<string>? ItemIds = null);

public sealed record ActivityTaskDefinition(
    string Id,
    string Name,
    string Description,
    ActivityCycle Cycle,
    ActivityCategory Category,
    int RequiredLevel,
    int MaxCompletions,
    ActivityRewardDefinition Reward,
    string? Note = null);

/// <summary>
/// 活动状态（运行时追踪）。
/// </summary>
public sealed class ActivityRecord
{
    public string ActivityId { get; }
    public int CompletionCount { get; set; }
    public bool HasClaimed { get; set; }

    [JsonConstructor]
    public ActivityRecord(string activityId) => ActivityId = activityId;
}

/// <summary>
/// 活动系统状态（持久化）。
/// </summary>
public sealed class ActivityState
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, ActivityRecord> Records { get; } = new();
    public int DailyActivityPoints { get; set; }
    public int WeeklyActivityPoints { get; set; }
    public int TotalDailyPointsEarned { get; set; }
    public int TotalWeeklyPointsEarned { get; set; }
    public DateTime LastDailyReset { get; set; } = DateTime.MinValue;
    public DateTime LastWeeklyReset { get; set; } = DateTime.MinValue;

    // 签到
    public int ConsecutiveSignInDays { get; set; }
    public int TotalSignInDays { get; set; }
    public DateTime LastSignInDate { get; set; } = DateTime.MinValue;

    /// <summary>进行日常重置（每日刷新）。时间由调用方注入，本方法保持纯函数。</summary>
    public bool TryDailyReset(DateTimeOffset now)
    {
        // 重置日统一由 DailyResetCalendar 计算（UTC 日），不再用随时钟偏移漂移的 now.Date。
        var today = DailyResetCalendar.ResetDayFor(now);
        if (LastDailyReset < today)
        {
            DailyActivityPoints = 0;
            Records.Clear();
            LastDailyReset = today;
            return true;
        }
        return false;
    }

    /// <summary>进行周常重置（每周一刷新）。时间由调用方注入，本方法保持纯函数。</summary>
    public bool TryWeeklyReset(DateTimeOffset now)
    {
        var thisMonday = DailyResetCalendar.WeekStartFor(now);
        if (LastWeeklyReset < thisMonday)
        {
            WeeklyActivityPoints = 0;
            LastWeeklyReset = thisMonday;
            return true;
        }
        return false;
    }

    /// <summary>签到。时间由调用方注入，本方法保持纯函数。</summary>
    public bool TrySignIn(DateTimeOffset now)
    {
        var today = DailyResetCalendar.ResetDayFor(now);
        if (LastSignInDate < today)
        {
            if (LastSignInDate == today.AddDays(-1))
                ConsecutiveSignInDays++;
            else
                ConsecutiveSignInDays = 1;

            TotalSignInDays++;
            LastSignInDate = today;
            return true;
        }
        return false;
    }
}
