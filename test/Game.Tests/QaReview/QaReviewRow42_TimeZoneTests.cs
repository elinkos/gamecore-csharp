using Game.Core.Activity;
using Game.Core.Dungeon;
using Game.Core.Model;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 42 行（专项测试/跨服 · 时区 · 设备时区切换）在核心中的对应面。
/// 原名：原前置「设备时区从 UTC+8 切换为 UTC-5」；原步骤「重启客户端，查看活动开启时间与剩余时间显示」；
/// 原预期「按服务器时区显示，或明确标注时区；不出现「活动已结束」误判与倒计时错乱」。
/// 核心没有"活动开启/剩余时间显示"层；本组只锁定"每日重置日"的口径：
/// 重置日以 UTC 计，与宿主本地偏移无关，同一 UTC 瞬间在 +08 与 -05 下必须落到同一天。
/// 存档时间戳的偏移保真由 Game.Tests.Persistence.LocalSaveTimeZoneTests.H1_/H2_ 覆盖。
/// </summary>
public sealed class QaReviewRow42_TimeZoneTests
{
    private static readonly DateTime PreviousDay = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
    private static readonly DateTime UtcResetDay = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// 原用例第 42 行 / 原测试目标：设备时区切换 / 核心对应面：同一 UTC 瞬间、不同偏移的注入时钟。
    /// 正确口径：重置日按 <see cref="DailyResetCalendar"/> 的 UTC 日计算（不是 <c>DateTimeOffset.Date</c>）。
    /// 取 2026-01-02T00:30Z 这个"在 +08 已是次日、在 -05 仍是前一日"的临界瞬间：
    /// 旧实现（按传入偏移取 Date）会让两个时钟判成不同的一天、重置结果相反；
    /// 新实现两者都落到 UTC 日 2026-01-02，活动每日重置与副本每日次数结果一致。
    /// </summary>
    [Fact]
    public void QaReviewRow42_SameInstantDifferentClockOffset_UsesSameUtcResetDay()
    {
        var utcInstant = new DateTimeOffset(2026, 1, 2, 0, 30, 0, TimeSpan.Zero);
        var plusEight = utcInstant.ToOffset(TimeSpan.FromHours(8));   // 2026-01-02 08:30 +08:00
        var minusFive = utcInstant.ToOffset(TimeSpan.FromHours(-5));  // 2026-01-01 19:30 -05:00
        Assert.Equal(utcInstant.UtcDateTime, plusEight.UtcDateTime);
        Assert.Equal(utcInstant.UtcDateTime, minusFive.UtcDateTime);

        // 旧口径下这两个偏移会给出 1/2 与 1/1 两个不同日期；新口径统一为 UTC 日 1/2。
        Assert.Equal(UtcResetDay, DailyResetCalendar.ResetDayFor(plusEight));
        Assert.Equal(UtcResetDay, DailyResetCalendar.ResetDayFor(minusFive));

        var plusEightActivity = new ActivityState { DailyActivityPoints = 40, LastDailyReset = PreviousDay };
        var minusFiveActivity = new ActivityState { DailyActivityPoints = 40, LastDailyReset = PreviousDay };

        Assert.True(plusEightActivity.TryDailyReset(plusEight));
        Assert.True(minusFiveActivity.TryDailyReset(minusFive));
        Assert.Equal(UtcResetDay, plusEightActivity.LastDailyReset);
        Assert.Equal(UtcResetDay, minusFiveActivity.LastDailyReset);
        Assert.Equal(0, plusEightActivity.DailyActivityPoints);
        Assert.Equal(0, minusFiveActivity.DailyActivityPoints);

        // 副本每日次数使用同一个重置日入口，因此同一瞬间也必须一致。
        var plusEightDungeon = new DungeonState { LastDailyReset = PreviousDay };
        var minusFiveDungeon = new DungeonState { LastDailyReset = PreviousDay };
        plusEightDungeon.RecordEntry("secret_realm", DailyResetCalendar.ResetDayFor(plusEight));
        minusFiveDungeon.RecordEntry("secret_realm", DailyResetCalendar.ResetDayFor(minusFive));

        Assert.Equal(UtcResetDay, plusEightDungeon.LastDailyReset);
        Assert.Equal(UtcResetDay, minusFiveDungeon.LastDailyReset);
        Assert.Equal(1, plusEightDungeon.DailyCompletions["secret_realm"]);
        Assert.Equal(1, minusFiveDungeon.DailyCompletions["secret_realm"]);
    }
}
