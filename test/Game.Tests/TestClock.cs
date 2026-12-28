using Game.Foundation.Abstractions;

namespace Game.Tests;

/// <summary>测试用固定时钟：领域测试用它验证时间相关规则的可复现性。</summary>
public sealed class FixedClock : IClock
{
    public FixedClock(DateTimeOffset utcNow) => UtcNow = utcNow;

    public DateTimeOffset UtcNow { get; private set; }

    /// <summary>手动推进时钟（仅测试辅助）。</summary>
    public void AdvanceTo(DateTimeOffset utcNow) => UtcNow = utcNow;
}
