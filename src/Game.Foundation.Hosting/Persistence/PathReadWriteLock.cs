namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 进程内按「规范化绝对路径」注册的读写锁管理器：让同一进程里的原子写入（换名段）与读档互斥。
/// <para>
/// 背景：Windows 上 <see cref="File.Replace(string, string, string)"/> 换名瞬间目标文件名会短暂不存在，
/// 并发读者会拿到瞬态 <c>MissingFile</c>；读者在换名时持有句柄还会让写方收到共享冲突 <see cref="IOException"/>。
/// 写方在换名段持写锁、读方在「存在性检查 + 读文本」段持读锁后，换名窗口对同进程读者不可见。
/// </para>
/// <para>
/// 键：<see cref="Path.GetFullPath(string)"/> 规范化后的绝对路径；Windows 下用 <see cref="StringComparer.OrdinalIgnoreCase"/>。
/// 锁对象是进程级静态的，跨多个 <see cref="LocalSaveStore"/> 实例共享（写方与读方常是不同实例、同一目录）。
/// </para>
/// <para>
/// 键数量天然有限：运行时只有 4 个存档槽 + 自动存档 + profile / 在线身份 / 在线设置 / 用户设置等个位数文件。
/// 因此不做清理：每个被访问过的路径常驻一把轻量 <see cref="ReaderWriterLockSlim"/>（约百字节），
/// 进程退出即释放；测试进程会为每个临时根目录登记少量键，同样随进程结束回收。若将来出现按玩家输入
/// 生成路径的调用方，需要补上引用计数/过期回收。
/// </para>
/// <para>
/// 递归策略固定为 <see cref="LockRecursionPolicy.NoRecursion"/>：持有读锁再取写锁、或重复取同类锁会直接抛
/// <see cref="LockRecursionException"/>，把潜在的死锁路径暴露成显式失败，而不是静默自锁。
/// </para>
/// </summary>
internal static class PathReadWriteLock
{
    internal sealed class LockEntry(string key)
    {
        public string Key { get; } = key;
        public ReaderWriterLockSlim Slim { get; } = new(LockRecursionPolicy.NoRecursion);
        public int RefCount;
        public LinkedListNode<LockEntry>? LruNode;
    }

    private const int MaxCachedLocks = 256;
    private static readonly object MapLock = new();
    private static readonly Dictionary<string, LockEntry> Locks = new(PathComparer);
    private static readonly LinkedList<LockEntry> LruOrder = new();

    private static StringComparer PathComparer =>
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    internal enum LockedReadStatus
    {
        Success,
        NotFound,
        TransientIoExhausted,
    }

    internal static bool Exists(string path)
    {
        using (AcquireRead(path))
        {
            return File.Exists(path);
        }
    }

    internal static LockedReadStatus TryReadAllText(
        string path,
        out string? content,
        out Exception? ioException,
        int maxRetries = 5,
        int retryDelayMilliseconds = 15)
    {
        if (maxRetries < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxRetries), "MaxRetries cannot be negative.");
        }

        if (retryDelayMilliseconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(retryDelayMilliseconds), "RetryDelayMilliseconds cannot be negative.");
        }

        // 重试退避放在读锁之外，避免瞬态分享冲突期间阻塞同路径写锁
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                using (AcquireRead(path))
                {
                    if (!File.Exists(path))
                    {
                        content = null;
                        ioException = null;
                        return LockedReadStatus.NotFound;
                    }

                    content = File.ReadAllText(path);
                    ioException = null;
                    return LockedReadStatus.Success;
                }
            }
            catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                content = null;
                ioException = exception;
                return LockedReadStatus.NotFound;
            }
            catch (Exception exception) when (IsTransientReadFailure(exception))
            {
                if (attempt >= maxRetries)
                {
                    content = null;
                    ioException = exception;
                    return LockedReadStatus.TransientIoExhausted;
                }
            }

            if (retryDelayMilliseconds > 0)
            {
                Thread.Sleep(retryDelayMilliseconds);
            }
        }
    }

    /// <summary>取得 <paramref name="path"/> 的读锁；释放返回的租约即退出读锁。</summary>
    internal static Lease AcquireRead(string path) => Acquire(path, write: false);

    /// <summary>取得 <paramref name="path"/> 的写锁；释放返回的租约即退出写锁。</summary>
    internal static Lease AcquireWrite(string path) => Acquire(path, write: true);

    private static bool IsTransientReadFailure(Exception exception) =>
        exception is UnauthorizedAccessException
        || (exception is IOException and not FileNotFoundException and not DirectoryNotFoundException);

    /// <summary>
    /// 统计 <paramref name="directory"/> 目录下已登记的锁数量（仅测试用于证明不会重复建锁/不会遗漏登记）。
    /// </summary>
    internal static int CountRegisteredUnder(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        var prefix = Path.GetFullPath(directory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        lock (MapLock)
        {
            return Locks.Keys.Count(key => key.StartsWith(prefix, comparison));
        }
    }

    private static Lease Acquire(string path, bool write)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var key = Path.GetFullPath(path);
        LockEntry entry;
        lock (MapLock)
        {
            if (!Locks.TryGetValue(key, out entry!))
            {
                entry = new LockEntry(key);
                Locks[key] = entry;
                entry.LruNode = LruOrder.AddLast(entry);
            }
            else if (entry.LruNode is not null)
            {
                LruOrder.Remove(entry.LruNode);
                LruOrder.AddLast(entry.LruNode);
            }

            entry.RefCount++;
            EvictIdleEntriesIfNeeded();
        }

        try
        {
            if (write)
            {
                entry.Slim.EnterWriteLock();
            }
            else
            {
                entry.Slim.EnterReadLock();
            }
        }
        catch
        {
            ReleaseRef(entry);
            throw;
        }

        return new Lease(entry, write);
    }

    private static void ReleaseRef(LockEntry entry)
    {
        lock (MapLock)
        {
            entry.RefCount--;
            EvictIdleEntriesIfNeeded();
        }
    }

    private static void EvictIdleEntriesIfNeeded()
    {
        var node = LruOrder.First;
        while (Locks.Count > MaxCachedLocks && node is not null)
        {
            var next = node.Next;
            var candidate = node.Value;
            if (candidate.RefCount == 0)
            {
                LruOrder.Remove(node);
                candidate.LruNode = null;
                Locks.Remove(candidate.Key);
                candidate.Slim.Dispose();
            }

            node = next;
        }
    }

    /// <summary>一次性锁租约：释放即退出对应模式的锁；重复 Dispose 安全（幂等）。</summary>
    internal sealed class Lease : IDisposable
    {
        private readonly bool _write;
        private LockEntry? _entry;

        internal Lease(LockEntry entry, bool write)
        {
            _entry = entry;
            _write = write;
        }

        public void Dispose()
        {
            var entry = Interlocked.Exchange(ref _entry, null);
            if (entry is null)
            {
                return;
            }

            try
            {
                if (_write)
                {
                    entry.Slim.ExitWriteLock();
                }
                else
                {
                    entry.Slim.ExitReadLock();
                }
            }
            finally
            {
                ReleaseRef(entry);
            }
        }
    }
}
