namespace Game.Foundation.Abstractions;

/// <summary>
/// 时钟能力端口。规则层（Core/Application 规则路径）不得直接读取系统时间；
/// 时间由装配入口（GameSession、服务构造）经本端口注入，测试可替换为固定时钟。
/// </summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

/// <summary>默认实现：真实系统时钟。仅供装配入口与宿主使用。</summary>
public sealed class SystemClock : IClock
{
    public static SystemClock Instance { get; } = new();

    private SystemClock()
    {
    }

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
