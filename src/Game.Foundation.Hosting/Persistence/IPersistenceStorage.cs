namespace Game.Foundation.Hosting.Persistence;

public enum PersistenceReadStatus
{
    Success = 0,
    NotFound,
    TransientIoExhausted,
}

/// <summary>
/// 引擎与平台无关的持久化存储端口：以相对逻辑路径（'/' 分隔，如 "saves/save-slot-1.json"）为键，
/// 提供存在检查、并发安全文本读写与删除能力。
/// 默认文件系统适配器为 <see cref="FileSystemPersistenceStorage"/>；WebGL、主机、云存档或单元测试
/// 可提供内存或宿主原生实现而不依赖本地文件系统路径。
/// </summary>
public interface IPersistenceStorage
{
    string DescribeLocation(string logicalPath);

    bool Exists(string logicalPath);

    PersistenceReadStatus TryReadAllText(
        string logicalPath,
        out string? contents,
        out Exception? error,
        int maxRetries = 5,
        int retryDelayMilliseconds = 15);

    string WriteAllText(string logicalPath, string contents);

    bool Delete(string logicalPath);
}
