using Game.Application;
using Game.Core.Model;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 26 行（专项测试/安全性测试 · 客户端作弊 · 加速器与变速）在核心中的对应面。
/// 原名：原测试目标「加速器与变速」；原步骤「加速状态下打副本、刷 CD、抢限时活动」；
/// 原预期「服务端以服务器时间判定，异常行为被拦截或标记；不得因加速获得额外收益」。
/// 核心的时间入口是 <see cref="Game.Foundation.Abstractions.IClock"/>（可注入），没有"服务器时间"概念，
/// 也没有对时间跳跃频率/合理性的检测；本组验证"注入时钟连续快进"能否无限领取每日收益。
/// </summary>
public sealed class QaReviewRow26_SpeedHackTests
{
    private static GameSession CreateSession(FixedClock clock) =>
        new(new GameState(), TestContentFactory.CreateRepository(), clock: clock);

    /// <summary>
    /// 原用例第 26 行 / 原测试目标：加速器与变速 / 核心对应面：连续把注入时钟向前拨。
    /// 结论：每次跨日都会签到成功，核心不做任何速率/合理性判定，变速可稳定套取每日收益；
    /// 只能在宿主/服务端时间源一侧解决，不属核心缺陷。
    /// </summary>
    [Fact]
    public void QaReviewRow26_ClockAcceleratedForward_DailyRewardClaimedEveryJump_NoThrottle()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero));
        var session = CreateSession(clock);

        var successes = 0;
        for (var day = 0; day < 10; day++)
        {
            clock.AdvanceTo(clock.UtcNow.AddDays(1));
            if (session.ActivityService.SignIn())
            {
                successes++;
            }
        }

        Assert.Equal(10, successes);
        Assert.Equal(10, session.State.Activities.TotalSignInDays);
    }
}
