using Game.Foundation.Abstractions;

namespace Game.Core.Model;

/// <summary>
/// “重置日”的唯一计算入口。每日重置（活动积分/记录、副本每日次数、签到、市场刷新等）
/// 必须经本类取日期，不得再各自用 <c>DateTimeOffset.Date</c>（会随时钟自带偏移漂移）。
/// <para>
/// 当前口径：<b>UTC 日</b>——<c>clock.UtcNow</c> 的 UTC 日期部分，与 <see cref="IClock"/> 契约
/// （返回 UTC 时间）一致，因此同一 UTC 瞬间在不同宿主本地偏移下算出的重置日相同。
/// </para>
/// <para>
/// 将来若产品要按“固定服务器时区”而不是 UTC 重置，<b>只需改本类一个入口</b>，
/// 不必再逐个修改 Activity/Dungeon/Quest/Economy 等调用点。
/// </para>
/// </summary>
public static class DailyResetCalendar
{
    /// <summary>返回给定时刻的“重置日”（按 UTC 日计，Kind 归一化为 <see cref="DateTimeKind.Unspecified"/>，与存档约定一致）。</summary>
    public static DateTime ResetDayFor(DateTimeOffset now) =>
        DateTime.SpecifyKind(now.UtcDateTime.Date, DateTimeKind.Unspecified);

    /// <summary>返回注入时钟当前时刻的“重置日”。</summary>
    public static DateTime ResetDayFor(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return ResetDayFor(clock.UtcNow);
    }

    /// <summary>返回给定时刻所在周的周一（按 UTC 日计）。</summary>
    public static DateTime WeekStartFor(DateTimeOffset now)
    {
        var day = ResetDayFor(now);
        // 周日 DayOfWeek=0，直接按 Monday=1 相减会得到“下周一”，导致周日重复重置。
        var daysSinceMonday = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-daysSinceMonday);
    }
}
