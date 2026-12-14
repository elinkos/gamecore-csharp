using Game.Application;

namespace Game.Headless;

/// <summary>
/// 控制台诊断日志：属于宿主设施（stdout/stderr 与本地时间戳由宿主环境决定），
/// 因此只存在于可执行宿主程序集中，通用核心不得直接写控制台或读取本地时钟。
/// </summary>
public sealed class ConsoleDiagnosticLogger : IDiagnosticLogger
{
    public void Log(DiagnosticLogLevel level, string message, Exception? exception = null)
    {
        // 时钟守卫豁免（已登记于 docs/architecture/architecture-guards.md §5 J 组豁免清单）：
        // 日志行前缀是宿主诊断输出，用本地系统时间戳是合理且期望的，不属于游戏规则时间。
        var line = $"[{DateTimeOffset.Now:O}] [{level}] {message}";
        if (exception is not null)
        {
            line = $"{line}{Environment.NewLine}{exception}";
        }

        switch (level)
        {
            case DiagnosticLogLevel.Warning:
            case DiagnosticLogLevel.Error:
                Console.Error.WriteLine(line);
                break;
            default:
                Console.WriteLine(line);
                break;
        }
    }
}
