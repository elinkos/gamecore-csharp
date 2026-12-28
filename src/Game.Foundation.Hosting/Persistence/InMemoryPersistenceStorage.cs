namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 纯内存的 <see cref="IPersistenceStorage"/> 实现：零磁盘 I/O，适用于单元测试、无文件系统宿主
/// （如浏览器 WASM/WebGL 会话状态预载）或作为云端快照的本地暂存层。
/// </summary>
public sealed class InMemoryPersistenceStorage : IPersistenceStorage
{
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _entries;

    public InMemoryPersistenceStorage()
        : this(StringComparer.Ordinal)
    {
    }

    public InMemoryPersistenceStorage(IEnumerable<KeyValuePair<string, string>> initialEntries)
        : this(StringComparer.Ordinal)
    {
        ArgumentNullException.ThrowIfNull(initialEntries);
        foreach (var entry in initialEntries)
        {
            _entries[PersistencePath.NormalizeRelativePath(entry.Key)] = entry.Value
                ?? throw new ArgumentNullException(nameof(initialEntries));
        }
    }

    private InMemoryPersistenceStorage(StringComparer comparer)
    {
        _entries = new Dictionary<string, string>(comparer);
    }

    public string DescribeLocation(string logicalPath) =>
        PersistencePath.NormalizeRelativePath(logicalPath);

    public bool Exists(string logicalPath)
    {
        var key = DescribeLocation(logicalPath);
        lock (_gate)
        {
            return _entries.ContainsKey(key);
        }
    }

    public PersistenceReadStatus TryReadAllText(
        string logicalPath,
        out string? contents,
        out Exception? error,
        int maxRetries = 5,
        int retryDelayMilliseconds = 15)
    {
        var key = DescribeLocation(logicalPath);
        error = null;
        lock (_gate)
        {
            if (_entries.TryGetValue(key, out contents))
            {
                return PersistenceReadStatus.Success;
            }
        }

        contents = null;
        return PersistenceReadStatus.NotFound;
    }

    public string WriteAllText(string logicalPath, string contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        var key = DescribeLocation(logicalPath);
        lock (_gate)
        {
            _entries[key] = contents;
        }

        return key;
    }

    public bool Delete(string logicalPath)
    {
        var key = DescribeLocation(logicalPath);
        lock (_gate)
        {
            return _entries.Remove(key);
        }
    }

    public IReadOnlyDictionary<string, string> Snapshot()
    {
        lock (_gate)
        {
            return new Dictionary<string, string>(_entries, StringComparer.Ordinal);
        }
    }
}
