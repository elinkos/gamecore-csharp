using System.Diagnostics;
using System.Text;

namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 尽力而为的原子文件写入：先写同目录临时文件并 flush 到磁盘，再原子替换目标文件。
/// 供 Godot 宿主侧全部本地 JSON 持久化（LocalSaveStore/LocalProfileStore/LocalOnlineIdentityStore/
/// LocalOnlineSettingsStore/LocalUserSettingsStore）使用，替代直接 <c>File.WriteAllText</c> 覆写。
/// </summary>
/// <remarks>
/// 语义与边界（如实声明，不伪称跨平台绝对原子）：
/// - 临时文件与目标同目录，命名 <c>{目标名}.tmp-{Guid:N}</c>，写完 <c>Flush(flushToDisk: true)</c> 后
///   经 <see cref="File.Replace"/>（目标已存在）或 <see cref="File.Move"/>（首次写入）换名——同目录保证同一卷，
///   Windows 上 Replace/Move 换名是原子操作；POSIX 上 rename 语义等价但崩溃窗口行为不同。
/// - 失败路径：写临时或换名抛出异常时，先尽力删除本次临时文件（删除失败不吞原始异常），再向上抛出；
///   目标旧文件由替换语义保全（Replace 失败时目标保持原内容）。未采用 .bak 备份，因此无需恢复策略；
///   极端崩溃窗口可能残留 temp 文件，由下次写入或人工清理，不影响目标读取。
/// - 未 fsync 父目录条目：目录元数据落盘时机由 OS 决定，掉电场景下可能丢失最近一次换名（文件内容本身已 flush）。
/// - 不创建目标目录：调用方先 <c>Directory.CreateDirectory</c>（与既有 Store 行为一致），
///   目录缺失时抛 <see cref="DirectoryNotFoundException"/> 且不产生半截文件。
/// - 覆盖语义与 <c>File.WriteAllText</c> 默认一致：UTF-8 无 BOM，读回用 <c>File.ReadAllText</c> 行为不变。
/// - 同目录换名不防并发多写者互相竞争（临时名唯一使竞争退化为失败而非损坏），运行时持久化路径为单进程单写者。
/// </remarks>
public static class AtomicFileWriter
{
    /// <summary>把 <paramref name="contents"/> 以 UTF-8（无 BOM）原子写入 <paramref name="path"/>。</summary>
    public static void WriteAllText(string path, string contents) =>
        WriteAllText(path, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));

    /// <summary>把 <paramref name="contents"/> 以指定编码原子写入 <paramref name="path"/>。</summary>
    public static void WriteAllText(string path, string contents, Encoding encoding) =>
        Write(path, stream =>
        {
            // StreamWriter 离开作用域时把缓冲刷入底层流（leaveOpen 保持流由外层统一 flush+dispose）。
            using var writer = new StreamWriter(stream, encoding, bufferSize: 1024, leaveOpen: true);
            writer.Write(contents);
        });

    /// <summary>
    /// 经 <paramref name="writeContent"/> 回调原子写入字节：内容生产失败（如序列化异常）发生在
    /// 临时文件阶段，目标文件不被触碰；回调结束后 flush 到磁盘再原子换名。
    /// </summary>
    public static void Write(string path, Action<Stream> writeContent)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.Trim().Length == 0)
        {
            throw new ArgumentException("Path must not be empty.", nameof(path));
        }

        ArgumentNullException.ThrowIfNull(writeContent);

        // Godot GlobalizePath 返回的绝对路径可能使用正斜杠；Path/Directory/File API 均可处理混合分隔符。
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException($"Atomic write requires a directory-qualified path: '{path}'");
        }

        var tempPath = $"{path}.tmp-{Guid.NewGuid():N}";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                writeContent(stream);
                stream.Flush(flushToDisk: true);
            }

            // 换名段持按路径写锁：同进程读者在读锁内做 File.Exists + ReadAllText，不会观察到
            // File.Replace 换名瞬间「目标名短暂不存在」，也不会在换名时持有句柄让写方吃共享冲突。
            // 锁只覆盖换名及其失败清理这一小段；写临时文件与 Flush(flushToDisk) 的慢活在锁外，不被串行化。
            using (PathReadWriteLock.AcquireWrite(path))
            {
                var lockStartTimestamp = Stopwatch.GetTimestamp();
                try
                {
                    if (File.Exists(path))
                    {
                        // 目标已存在：原子替换。目标被占用/卷错误时抛 IOException，旧文件保持原内容。
                        File.Replace(tempPath, path, destinationBackupFileName: null);
                    }
                    else
                    {
                        File.Move(tempPath, path);
                    }
                }
                catch
                {
                    // 换名失败：在同一把写锁内清理本次临时文件（删除失败不吞原始异常），避免外层重复删除。
                    TryDeleteTempFile(tempPath);
                    tempPath = string.Empty;
                    throw;
                }
                finally
                {
                    RecordWriteLockHold(Stopwatch.GetTimestamp() - lockStartTimestamp);
                }
            }
        }
        catch
        {
            if (!string.IsNullOrEmpty(tempPath))
            {
                TryDeleteTempFile(tempPath);
            }
            throw;
        }
    }

    /// <summary>最近一次写锁持有时间（仅诊断/测试用；AsyncLocal 保证并发用例互不串扰）。</summary>
    internal static TimeSpan LastWriteLockHoldDuration =>
        StopwatchTicksToTimeSpan(LastWriteLockHoldTicks.Value);

    private static readonly AsyncLocal<long> LastWriteLockHoldTicks = new();

    private static void RecordWriteLockHold(long elapsedTicks) => LastWriteLockHoldTicks.Value = elapsedTicks;

    private static TimeSpan StopwatchTicksToTimeSpan(long ticks) =>
        TimeSpan.FromSeconds((double)ticks / Stopwatch.Frequency);

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (IOException)
        {
            // 清理失败不吞原始异常；残留 temp 由下次写入或人工清理（见类型注释）。
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
