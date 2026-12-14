using Game.Application;
using Game.Core.Activity;
using Game.Core.Model;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 活动服务的状态写入入口测试。
/// 周期重置是事实状态变更，必须经由 Application 服务触发（架构守卫 Step 2）。
/// </summary>
public sealed class ActivityServiceTests
{
    [Fact]
    public void EnsurePeriodReset_AfterMidnight_ResetsDailyPointsAndRecords()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var state = session.State.Activities;
        state.DailyActivityPoints = 40;
        state.Records["daily_spar"] = new ActivityRecord("daily_spar");
        state.LastDailyReset = DateTime.UtcNow.Date.AddDays(-1);
        state.WeeklyActivityPoints = 120;
        state.LastWeeklyReset = DateTime.MinValue;

        session.ActivityService.EnsurePeriodReset();

        Assert.Equal(0, state.DailyActivityPoints);
        Assert.Empty(state.Records);
        Assert.Equal(DateTime.UtcNow.Date, state.LastDailyReset);
        Assert.Equal(0, state.WeeklyActivityPoints);
    }

    [Fact]
    public void EnsurePeriodReset_SameDay_IsIdempotent()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var state = session.State.Activities;
        state.DailyActivityPoints = 30;
        state.Records["daily_spar"] = new ActivityRecord("daily_spar");
        state.LastDailyReset = DateTime.UtcNow.Date;
        state.WeeklyActivityPoints = 90;
        state.LastWeeklyReset = DateTime.UtcNow;

        session.ActivityService.EnsurePeriodReset();

        Assert.Equal(30, state.DailyActivityPoints);
        Assert.Single(state.Records);
        Assert.Equal(90, state.WeeklyActivityPoints);
    }
}
