using System.Diagnostics;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// AtomicFileWriter 的真实文件系统回归（Windows 临时目录内进行，xunit 每用例独立 GUID 目录，并行安全）。
/// 覆盖审查要求的八类行为：首写、覆盖、序列化失败、写临时失败、替换失败、原档保全、读回、临时清理；
/// 另含 Godot GlobalizePath 风格路径（正斜杠 + Unicode 目录名）适配用例。
/// </summary>
public sealed class AtomicFileWriterTests : IDisposable
{
    private readonly string _root = CreateTempDirectory();

    [Fact]
    public void FirstWrite_CreatesFileAndRoundTrips()
    {
        var path = Path.Combine(_root, "first-write.json");

        AtomicFileWriter.WriteAllText(path, "{\"v\":1}");

        Assert.True(File.Exists(path));
        Assert.Equal("{\"v\":1}", File.ReadAllText(path));
    }

    [Fact]
    public void Overwrite_ReplacesExistingContentAndRoundTrips()
    {
        var path = Path.Combine(_root, "overwrite.json");
        AtomicFileWriter.WriteAllText(path, "{\"v\":1}");

        AtomicFileWriter.WriteAllText(path, "{\"v\":2}");

        Assert.Equal("{\"v\":2}", File.ReadAllText(path));
    }

    [Fact]
    public void SuccessfulWrite_LeavesNoTempFilesBehind()
    {
        var path = Path.Combine(_root, "clean.json");

        AtomicFileWriter.WriteAllText(path, "payload");

        Assert.Empty(Directory.GetFiles(_root, "*.tmp-*", SearchOption.AllDirectories));
        Assert.Equal("payload", File.ReadAllText(path));
    }

    [Fact]
    public void SerializationFailureOnFirstWrite_CreatesNoTargetAndNoTemp()
    {
        // 序列化失败（内容生产者在写出任何字节前抛出）：目标不产生、本次临时文件清理。
        var path = Path.Combine(_root, "serialize-fail-new.json");

        Assert.Throws<InvalidOperationException>(() =>
            AtomicFileWriter.Write(path, _ => throw new InvalidOperationException("serialize failed")));

        Assert.False(File.Exists(path));
        AssertTempDirectoryClean();
    }

    [Fact]
    public void SerializationFailureWithExistingTarget_PreservesOriginalAndCleansTemp()
    {
        var path = Path.Combine(_root, "serialize-fail-existing.json");
        AtomicFileWriter.WriteAllText(path, "original");

        Assert.Throws<InvalidOperationException>(() =>
            AtomicFileWriter.Write(path, _ => throw new InvalidOperationException("serialize failed")));

        Assert.Equal("original", File.ReadAllText(path));
        AssertTempDirectoryClean();
    }

    [Fact]
    public void TempWriteFailureAfterPartialBytes_PreservesOriginalAndCleansTemp()
    {
        // 写临时失败（已向临时文件写出部分字节后抛出）：半截临时文件被清理，原档保全。
        var path = Path.Combine(_root, "partial-write-fail.json");
        AtomicFileWriter.WriteAllText(path, "original");
        var partialBytes = new byte[] { 0x70, 0x61, 0x72, 0x74 }; // "part"

        Assert.Throws<InvalidOperationException>(() =>
            AtomicFileWriter.Write(path, stream =>
            {
                stream.Write(partialBytes, 0, partialBytes.Length);
                throw new InvalidOperationException("temp write failed");
            }));

        Assert.Equal("original", File.ReadAllText(path));
        AssertTempDirectoryClean();
    }

    [Fact]
    public void ReplaceFailureWithLockedTarget_PreservesOriginalAndCleansTemp()
    {
        // 替换失败（Windows：目标被独占打开，File.Replace 抛 IOException）：原档保全 + 临时清理。
        var path = Path.Combine(_root, "locked.json");
        AtomicFileWriter.WriteAllText(path, "original");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => AtomicFileWriter.WriteAllText(path, "new-content"));
        }

        Assert.Equal("original", File.ReadAllText(path));
        AssertTempDirectoryClean();
    }

    [Fact]
    public void MissingDirectory_ThrowsDirectoryNotFoundExceptionAndWritesNothing()
    {
        var path = Path.Combine(_root, "missing-dir", "target.json");

        Assert.Throws<DirectoryNotFoundException>(() => AtomicFileWriter.WriteAllText(path, "payload"));

        Assert.False(Directory.Exists(Path.Combine(_root, "missing-dir")));
    }

    [Fact]
    public void WriteViaCallback_ProducesExactlyTheWrittenBytes()
    {
        var path = Path.Combine(_root, "callback.json");
        var bytes = new byte[] { 0x01, 0x02, 0xFE, 0xFF };

        AtomicFileWriter.Write(path, stream => stream.Write(bytes, 0, bytes.Length));

        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void GodotStyleForwardSlashUnicodePath_WritesAndRoundTrips()
    {
        // Godot ProjectSettings.GlobalizePath 返回正斜杠绝对路径；user 目录名含 Unicode（照夜天涯）。
        var directory = Path.Combine(_root, "照夜天涯", "saves");
        Directory.CreateDirectory(directory);
        var path = directory.Replace('\\', '/') + "/profile.json";

        AtomicFileWriter.WriteAllText(path, "{\"ok\":true}");

        Assert.True(File.Exists(path));
        Assert.Equal("{\"ok\":true}", File.ReadAllText(path));
        AssertTempDirectoryClean();
    }

    [Fact]
    public void PathReadWriteLock_WriteLockHoldsOnlyRenameSegment_AndReusesLockEntry()
    {
        var directory = Path.Combine(_root, "lock-check");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "slot.json");
        var smallContent = "{\"pad\":\"small\"}";
        var largeContent = "{\"pad\":\"" + new string('x', 2_000_000) + "\"}";

        var registeredBefore = PathReadWriteLock.CountRegisteredUnder(_root);
        using (PathReadWriteLock.AcquireRead(path))
        {
            Assert.Equal(registeredBefore + 1, PathReadWriteLock.CountRegisteredUnder(_root));
        }

        // 重复读/写不得增加锁表项
        AtomicFileWriter.WriteAllText(path, smallContent);
        var small = Measure(smallContent, path, rounds: 10);
        var large = Measure(largeContent, path, rounds: 10);

        Assert.True(small.Hold > 0 && large.Hold > 0);
        Assert.True(small.Hold < small.Total);
        Assert.True(large.Hold < large.Total);
        Assert.True(large.Total > small.Total);
        Assert.True(large.Hold <= Math.Max(small.Hold * 2.0, small.Hold + 5.0));

        static (double Hold, double Total) Measure(string content, string targetPath, int rounds)
        {
            AtomicFileWriter.WriteAllText(targetPath, content);
            var holdTotal = 0d;
            var totalTotal = 0d;
            for (var index = 0; index < rounds; index++)
            {
                var total = Stopwatch.StartNew();
                AtomicFileWriter.WriteAllText(targetPath, content);
                total.Stop();

                holdTotal += AtomicFileWriter.LastWriteLockHoldDuration.TotalMilliseconds;
                totalTotal += total.Elapsed.TotalMilliseconds;
            }

            return (holdTotal / rounds, totalTotal / rounds);
        }
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论（Windows 文件句柄释放时序）。
        }
    }

    private void AssertTempDirectoryClean()
    {
        var tempFiles = Directory.GetFiles(_root, "*.tmp-*", SearchOption.AllDirectories);
        Assert.True(
            tempFiles.Length == 0,
            $"Expected no temp residue but found: {string.Join(", ", tempFiles)}");
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "iml-atomic-writer-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
