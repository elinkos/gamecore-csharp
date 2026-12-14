using Game.Core.Activity;
using Game.Core.Dungeon;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 41 行（专项测试/数据存盘 · 跨天临界 · 23:59 在线跨天）在核心中的对应面。
/// 原名：原前置「角色在 23:59 在线，任务/副本次数已用完」；原步骤「跨到 00:00 后立即查看次数、
/// 体力、每日奖励」；原预期「跨天刷新即时生效且只刷新一次；任务次数、副本次数、体力恢复数值均正确」。
/// 核心有活动/签到每日重置与秘境每日次数；没有"体力"系统（体力只作为角色属性上限存在），
/// 所以体力恢复部分在本核心无对应面。
/// </summary>
public sealed class QaReviewRow41_MidnightBoundaryTests
{
    private static readonly DateTimeOffset BeforeMidnight =
        new(2026, 3, 10, 23, 59, 59, TimeSpan.Zero);

    private static readonly DateTimeOffset AtMidnight =
        new(2026, 3, 11, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// 原用例第 41 行 / 原测试目标：23:59 在线跨天 / 核心对应面：<see cref="ActivityState.TryDailyReset"/>。
    /// 结论：23:59:59 不重置；00:00:00 重置且只重置一次；活动积分与记录被清空。
    /// </summary>
    [Fact]
    public void QaReviewRow41_ActivityReset_CrossingMidnight_AppliesExactlyOnce()
    {
        var state = new ActivityState
        {
            DailyActivityPoints = 40,
            LastDailyReset = BeforeMidnight.Date,
        };
        state.Records["daily_spar"] = new ActivityRecord("daily_spar");

        Assert.False(state.TryDailyReset(BeforeMidnight));
        Assert.Equal(40, state.DailyActivityPoints);
        Assert.Single(state.Records);

        Assert.True(state.TryDailyReset(AtMidnight));
        Assert.Equal(0, state.DailyActivityPoints);
        Assert.Empty(state.Records);
        Assert.Equal(AtMidnight.Date, state.LastDailyReset);

        Assert.False(state.TryDailyReset(AtMidnight));
        Assert.Equal(0, state.DailyActivityPoints);
    }

    /// <summary>
    /// 原用例第 41 行 / 原测试目标：23:59 在线跨天 / 核心对应面：<see cref="DungeonState"/> 每日次数。
    /// 结论：跨天前次数用尽；跨到 00:00 后可再次进入且计数重置为 1；同一时刻重复查询不会二次重置。
    /// </summary>
    [Fact]
    public void QaReviewRow41_DungeonDailyAttempts_ResetAtMidnight_AndOnlyOnce()
    {
        var state = new DungeonState();
        state.RecordEntry("dungeon_1", BeforeMidnight.Date);

        Assert.False(state.CanEnter("dungeon_1", dailyLimit: 1, BeforeMidnight.Date));

        Assert.True(state.CanEnter("dungeon_1", dailyLimit: 1, AtMidnight.Date));
        state.RecordEntry("dungeon_1", AtMidnight.Date);

        Assert.Equal(1, state.DailyCompletions["dungeon_1"]);
        Assert.Equal(AtMidnight.Date, state.LastDailyReset);
        Assert.False(state.CanEnter("dungeon_1", dailyLimit: 1, AtMidnight.Date));
        Assert.False(state.CanEnter("dungeon_1", dailyLimit: 1, AtMidnight.Date));
        Assert.Equal(1, state.DailyCompletions["dungeon_1"]);
    }
}
