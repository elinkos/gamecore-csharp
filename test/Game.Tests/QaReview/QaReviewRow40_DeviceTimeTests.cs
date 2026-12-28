using Game.Application;
using Game.Core.Model;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 40 行（专项测试/数据存盘 · 时间校验 · 设备时间被修改）在核心中的对应面。
/// 原名：原前置「角色有未领取的每日奖励与未冷却的 CD」；原步骤「将设备时间改早 1 天、改晚 1 天，
/// 分别重新登录并操作」；原预期「每日重置与 CD 一律以服务器时间为准；改客户端时间不影响任何收益与冷却」。
/// 核心的每日/签到/副本重置全部经 <see cref="Game.Foundation.Abstractions.IClock"/> 取时间，可注入；
/// 但默认实现 <see cref="SystemClock"/> 读设备时间，且核心没有"服务器时间对照/偏差拒绝"。
/// 本组刻意把注入时钟设在 2031 年（远离婚墙），证明判定只认注入时钟，而不是当前系统时间。
/// </summary>
public sealed class QaReviewRow40_DeviceTimeTests
{
    private static GameSession CreateSession(FixedClock clock) =>
        new(new GameState(), TestContentFactory.CreateRepository(), clock: clock);

    /// <summary>
    /// 原用例第 40 行 / 原测试目标：设备时间被修改 / 核心对应面：注入时钟向前拨 1 天。
    /// 结论：重置与签到完全跟随注入时钟——若宿主注入的是设备时间，"改晚 1 天"即可刷新每日收益。
    /// 核心没有服务器时间权威，也无偏差检测。
    /// </summary>
    [Fact]
    public void QaReviewRow40_ClockMovedForwardOneDay_ResetsDailyStateFromInjectedClock()
    {
        var clock = new FixedClock(new DateTimeOffset(2031, 5, 5, 8, 0, 0, TimeSpan.Zero));
        var session = CreateSession(clock);
        var activities = session.State.Activities;
        activities.LastDailyReset = new DateTime(2031, 5, 4);
        activities.DailyActivityPoints = 40;

        session.ActivityService.EnsurePeriodReset();

        Assert.Equal(0, activities.DailyActivityPoints);
        Assert.Equal(new DateTime(2031, 5, 5), activities.LastDailyReset);
        Assert.True(session.ActivityService.SignIn());
        Assert.Equal(new DateTime(2031, 5, 5), activities.LastSignInDate);
    }

    /// <summary>
    /// 原用例第 40 行 / 原测试目标：设备时间被修改 / 核心对应面：注入时钟向后拨 1 天。
    /// 结论：时钟早于存档里的重置日期时不会重置，也不会撤销已领取记录——"改早"不产生额外收益，
    /// 但直到真实日期越过存档日期前都不会再刷新（可用未来日期把玩家锁住，属存档/时间信任问题）。
    /// </summary>
    [Fact]
    public void QaReviewRow40_ClockMovedBackwardOneDay_DoesNotResetOrRegrant()
    {
        var clock = new FixedClock(new DateTimeOffset(2031, 5, 4, 8, 0, 0, TimeSpan.Zero));
        var session = CreateSession(clock);
        var activities = session.State.Activities;
        activities.LastDailyReset = new DateTime(2031, 5, 5);
        activities.LastSignInDate = new DateTime(2031, 5, 5);
        activities.DailyActivityPoints = 40;

        session.ActivityService.EnsurePeriodReset();

        Assert.Equal(40, activities.DailyActivityPoints);
        Assert.Equal(new DateTime(2031, 5, 5), activities.LastDailyReset);
        Assert.False(session.ActivityService.SignIn());
        Assert.Equal(0, activities.TotalSignInDays);
    }
}
