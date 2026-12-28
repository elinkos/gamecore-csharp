namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 基于 <see cref="IUserDirectory"/> 与本地原子写盘/读写锁实现的 <see cref="IPersistenceStorage"/>。
/// </summary>
public sealed class FileSystemPersistenceStorage : IPersistenceStorage
{
    private readonly IUserDirectory _userDirectory;

    public FileSystemPersistenceStorage(IUserDirectory userDirectory)
    {
        ArgumentNullException.ThrowIfNull(userDirectory);
        _userDirectory = userDirectory;
    }

    public string DescribeLocation(string logicalPath) =>
        _userDirectory.ResolveAbsolutePath(logicalPath);

    public bool Exists(string logicalPath) =>
        PathReadWriteLock.Exists(DescribeLocation(logicalPath));

    public PersistenceReadStatus TryReadAllText(
        string logicalPath,
        out string? contents,
        out Exception? error,
        int maxRetries = 5,
        int retryDelayMilliseconds = 15)
    {
        var absolutePath = DescribeLocation(logicalPath);
        var status = PathReadWriteLock.TryReadAllText(
            absolutePath,
            out contents,
            out error,
            maxRetries,
            retryDelayMilliseconds);

        return status switch
        {
            PathReadWriteLock.LockedReadStatus.Success => PersistenceReadStatus.Success,
            PathReadWriteLock.LockedReadStatus.NotFound => PersistenceReadStatus.NotFound,
            PathReadWriteLock.LockedReadStatus.TransientIoExhausted => PersistenceReadStatus.TransientIoExhausted,
            _ => throw new InvalidOperationException($"Unsupported read status '{status}'."),
        };
    }

    public string WriteAllText(string logicalPath, string contents)
    {
        ArgumentNullException.ThrowIfNull(contents);

        var absolutePath = DescribeLocation(logicalPath);
        var directoryPath = Path.GetDirectoryName(absolutePath);
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new InvalidOperationException($"Invalid storage path: {logicalPath}");
        }

        Directory.CreateDirectory(directoryPath);
        AtomicFileWriter.WriteAllText(absolutePath, contents);
        return absolutePath;
    }

    public bool Delete(string logicalPath)
    {
        var absolutePath = DescribeLocation(logicalPath);
        using (PathReadWriteLock.AcquireWrite(absolutePath))
        {
            if (!File.Exists(absolutePath))
            {
                return false;
            }

            File.Delete(absolutePath);
            return true;
        }
    }
}
