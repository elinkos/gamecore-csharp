using Game.Application;
using Game.Core.Dungeon;
using Game.Core.Model;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 28 行（专项测试/安全性测试 · 协议安全 · 协议重放）在核心中的对应面。
/// 原名：原前置「抓取一次「领取奖励」的完整请求」；原步骤「原样重放 10 次」；
/// 原预期「只有 1 次成功，其余返回「已领取」；不发额外奖励」。
/// 核心没有网络协议重放层，但"同一奖励只能领一次"的本地幂等语义真实存在：
/// 签到（每日奖励）与秘境每日领取。本组验证本地状态对重复领取的幂等性。
/// </summary>
public sealed class QaReviewRow28_RewardReplayTests
{
    /// <summary>
    /// 原用例第 28 行 / 原测试目标：协议重放 / 核心对应面：<see cref="ActivityService.SignIn"/> 同日重复调用。
    /// 结论：同一时刻重放 10 次，只有第 1 次成功，签到天数只增加 1，不重复发奖。
    /// </summary>
    [Fact]
    public void QaReviewRow28_ReplaySignInTenTimes_SucceedsOnce()
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 3, 10, 9, 0, 0, TimeSpan.Zero));
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(), clock: clock);

        var successes = 0;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            if (session.ActivityService.SignIn())
            {
                successes++;
            }
        }

        Assert.Equal(1, successes);
        Assert.Equal(1, session.State.Activities.TotalSignInDays);
        Assert.Equal(1, session.State.Activities.ConsecutiveSignInDays);
    }

    /// <summary>
    /// 原用例第 28 行 / 原测试目标：协议重放 / 核心对应面：<see cref="DungeonState"/> 每日领取。
    /// 结论：首次领取后同日 10 次重放全部返回不可领取，DailyClaims 只有 1 条。
    /// </summary>
    [Fact]
    public void QaReviewRow28_ReplayDungeonDailyClaimTenTimes_SucceedsOnce()
    {
        var state = new DungeonState();
        var today = new DateTime(2026, 3, 10);

        Assert.True(state.CanClaimDaily("dungeon_1", today));
        state.RecordDailyClaim("dungeon_1", today);

        for (var attempt = 0; attempt < 10; attempt++)
        {
            Assert.False(state.CanClaimDaily("dungeon_1", today));
        }

        Assert.Single(state.DailyClaims);
    }
}
