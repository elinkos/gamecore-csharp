using System.Diagnostics;
using Game.Application;
using Game.Core.Persistence;
using Game.Infrastructure.Persistence;
using Xunit.Abstractions;

using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// K 组：读档瞬态 IO 误判回归防护。
/// 背景（已复现的缺陷）：写端 <see cref="AtomicFileWriter"/> 用 <see cref="File.Replace(string, string, string)"/>
/// 原子换名，换名瞬间目标名会短暂不存在，读者也可能撞上共享冲突（Windows ERROR_SHARING_VIOLATION 32）。
/// 旧实现的裸 <c>catch (Exception)</c> 把这些瞬态 IO 全部映射成 <see cref="LocalSaveReadFailureReason.InvalidFormat"/>，
/// 存档完好却提示"存档损坏"。本组锁定：IO 类失败永不判成 InvalidFormat，真正的坏内容仍是 InvalidFormat，
/// 且读取恢复后同一份文件必须完好。
/// </summary>
public sealed class LocalSaveStoreTransientReadTests : IDisposable
{
    private const int StressMaxWrites = 2000;
    private const int StressMinWrites = 250;
    private const int StressReaderCount = 3;

    // 时间窗只是"跑够时长"的软预算：满 10 秒即收尾（除非还没写满 StressMinWrites）。
    // 不要用"10 秒内至少写 N 次"表达压力强度——读写吞吐随整机负载变化很大：
    // 实测本类独占运行时 10 秒可写 513~564 次（约 52 次/秒），而在全量并行测试（xunit 默认跨
    // Collection 并行，其他用例同时在读 JSON 内容、做磁盘 IO）时只有 238~323 次（约 24~32 次/秒），
    // 同一台机器相差一倍以上。因此"压力是否有效"用"写满下限为止"表达，时间只作上限。
    private static readonly TimeSpan StressTimeBudget = TimeSpan.FromSeconds(10);

    // 硬上限：未写满 StressMinWrites 时最多再跑这么久，避免极慢环境把测试拖成无限运行。
    // 实测全量并行下最坏 238 次/10 秒（23.8 次/秒），写满 250 次约需 10.5 秒；
    // 30 秒对应 8.3 次/秒，仍有约 3 倍余量，因此它只会在环境病态时触发，不会成为常态门槛。
    private static readonly TimeSpan StressHardDeadline = TimeSpan.FromSeconds(30);

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly SaveGame _saveA = PersistenceTestSupport.CreateTypicalSave();
    private readonly SaveGame _saveB = PersistenceTestSupport.CreateDifferentSave();
    private readonly ITestOutputHelper _output;

    public LocalSaveStoreTransientReadTests(ITestOutputHelper output) => _output = output;

    private LocalSaveStore CreateStore(Func<SaveGame>? createSave = null) =>
        new(new FileSystemUserDirectory(_root), createSave ?? (() => _saveA), NullDiagnosticLogger.Instance);

    private string SlotPath(int slotIndex) => Path.Combine(_root, "saves", $"save-slot-{slotIndex}.json");

    private void WriteRawSlot(int slotIndex, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath(slotIndex))!);
        File.WriteAllText(SlotPath(slotIndex), content);
    }

    [Fact]
    public void K1_MissingFile_ReportsMissingFile_NotInvalidFormat()
    {
        var store = CreateStore();

        Assert.False(store.TryLoad(2, out var envelope, out var failureReason));

        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        Assert.False(store.TryLoadAutoSave(out var autoEnvelope, out var autoReason));
        Assert.Null(autoEnvelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, autoReason);
    }

    [Theory]
    [InlineData("this is not json at all")]
    [InlineData("{")]
    [InlineData("{\"Version\": 2, \"SaveGame\": {")]
    [InlineData("   \r\n")]
    public void K2_BrokenContent_StaysInvalidFormat(string content)
    {
        WriteRawSlot(1, content);
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out var envelope, out var failureReason));

        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, failureReason);
    }

    [Fact]
    public void K3_NullSaveGamePayload_StaysInvalidFormat()
    {
        // 合法 JSON 但负载为空：旧实现的裸 catch 会把 UpgradeToCurrent 的 NullReferenceException
        // 归为 InvalidFormat。修复后不得改判为 IO 类原因，也不得把 NRE 抛给调用方。
        WriteRawSlot(1, "{\"Version\": 2, \"SaveGame\": null, \"SavedAtUtc\": \"2026-12-01T00:00:00+00:00\"}");
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out var envelope, out var failureReason));

        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, failureReason);
    }

    [Fact]
    public void K4_SharingViolationOnRead_MapsToMissingFile_AndFileStaysIntact()
    {
        var store = CreateStore(() => _saveA);
        store.SaveCurrentSession(1);
        var expectedJson = PersistenceTestSupport.SerializeSave(_saveA);

        using (var exclusive = new FileStream(SlotPath(1), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // 先证明这确实是一次真实的共享冲突 IOException（HResult 32/33），而不是别的原因。
            var directFailure = Assert.ThrowsAny<IOException>(() => File.ReadAllText(SlotPath(1)));
            if (OperatingSystem.IsWindows())
            {
                var win32 = directFailure.HResult & 0xFFFF;
                Assert.True(win32 is 32 or 33, $"expected ERROR_SHARING_VIOLATION (32/33), got {win32} ({directFailure.Message})");
            }

            _output.WriteLine(
                $"K4 direct read under exclusive lock: {directFailure.GetType().Name}, HResult=0x{directFailure.HResult:X8}, Message={directFailure.Message}");

            var stopwatch = Stopwatch.StartNew();
            var loaded = store.TryLoad(1, out var envelope, out var failureReason);
            stopwatch.Stop();

            _output.WriteLine($"K4 TryLoad under exclusive lock: loaded={loaded}, reason={failureReason}, elapsedMs={stopwatch.ElapsedMilliseconds}");

            Assert.False(loaded);
            Assert.Null(envelope);
            Assert.NotEqual(LocalSaveReadFailureReason.InvalidFormat, failureReason);
            Assert.Equal(LocalSaveReadFailureReason.TransientIoExhausted, failureReason);
            // 有上限的短暂重试：重试预算用尽就返回，不得无限等待。
            Assert.InRange(stopwatch.ElapsedMilliseconds, 30, 5_000);
        }

        // 锁释放后同一份文件必须完好可读——存档从未损坏。
        Assert.True(store.TryLoad(1, out var recovered, out var recoveredReason), recoveredReason.ToString());
        Assert.Equal(expectedJson, PersistenceTestSupport.SerializeSave(recovered!.SaveGame));
    }

    [Fact]
    public void K5_SharingViolationThatClearsWithinRetryBudget_LoadsSuccessfully()
    {
        var store = CreateStore(() => _saveA);
        store.SaveCurrentSession(1);
        var expectedJson = PersistenceTestSupport.SerializeSave(_saveA);

        using var lockHeld = new ManualResetEventSlim(false);
        var locker = new Thread(() =>
        {
            using var exclusive = new FileStream(SlotPath(1), FileMode.Open, FileAccess.Read, FileShare.None);
            lockHeld.Set();
            Thread.Sleep(20);
        })
        {
            IsBackground = true,
        };

        locker.Start();
        Assert.True(lockHeld.Wait(TimeSpan.FromSeconds(5)), "locker thread failed to acquire the exclusive handle");

        var loaded = store.TryLoad(1, out var envelope, out var failureReason);
        locker.Join();

        Assert.True(loaded, $"transient lock (20 ms) should be absorbed by the bounded retry, got {failureReason}");
        Assert.Equal(expectedJson, PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
    }

    [Fact]
    public async Task K6_Stress_ConcurrentAtomicWritesAndReads_NeverReportsInvalidFormat()
    {
        var jsonA = PersistenceTestSupport.SerializeSave(_saveA);
        var jsonB = PersistenceTestSupport.SerializeSave(_saveB);
        var writerA = CreateStore(() => _saveA);
        var writerB = CreateStore(() => _saveB);
        // 预置槽 1：读者启动前文件必须已存在。否则"首写前文件确实不存在"的合法缺失会和
        // 换名窗口的瞬态缺失混在一起，missingFile == 0 断言就失去区分力。
        writerA.SaveCurrentSession(1);
        var stats = new StressStats(jsonA, jsonB);

        using var cancellation = new CancellationTokenSource();
        var readers = new Task[StressReaderCount];
        for (var index = 0; index < readers.Length; index++)
        {
            var reader = CreateStore(() => _saveA);
            readers[index] = Task.Run(() => ReadLoop(reader, stats, cancellation.Token));
        }

        var stopwatch = Stopwatch.StartNew();
        var writes = 0;
        var writerIoFailures = 0;
        var writerAttempts = 0;
        try
        {
            while (ShouldContinueStress(writes, stopwatch.Elapsed))
            {
                writerAttempts++;
                try
                {
                    (writes % 2 == 0 ? writerA : writerB).SaveCurrentSession(1);
                    writes++;
                }
                catch (IOException)
                {
                    writerIoFailures++;
                }
            }
        }
        finally
        {
            cancellation.Cancel();
        }

        await Task.WhenAll(readers);
        stopwatch.Stop();

        _output.WriteLine(
            $"K6 stats: writes={writes}/{StressMaxWrites} (attempts={writerAttempts}, writerIoFailures={writerIoFailures}), " +
            $"elapsedMs={stopwatch.ElapsedMilliseconds}, readers={StressReaderCount}, reads={stats.TotalReads}, " +
            $"ok={stats.OkReads}, missingFile={stats.MissingFile}, invalidFormat={stats.InvalidFormat}, " +
            $"otherFailure={stats.OtherFailures}, torn={stats.TornReads}");

        Assert.True(
            writes >= StressMinWrites,
            $"writer completed only {writes} writes in {stopwatch.ElapsedMilliseconds} ms " +
            $"(min {StressMinWrites}, hard deadline {StressHardDeadline.TotalSeconds:0}s)");
        Assert.True(
            stopwatch.Elapsed >= TimeSpan.FromSeconds(3) || writes >= StressMaxWrites,
            $"stress window too short: {stopwatch.ElapsedMilliseconds} ms for {writes} writes");
        Assert.True(stats.TotalReads > 0, "readers never ran");
        Assert.True(stats.OkReads > 0, "readers never observed a successful load");
        Assert.True(stats.TornReads == 0, $"reader observed {stats.TornReads} torn read(s): {string.Join(" | ", stats.TornExamples)}");
        // 核心断言：并发换名读档绝不能把完好存档判成"损坏"。
        Assert.True(
            stats.InvalidFormat == 0,
            $"reader reported InvalidFormat {stats.InvalidFormat} time(s) while the file was never corrupt");
        Assert.Equal(0, stats.OtherFailures);
        // 方案 A（按路径读写锁）核心断言：读者在读段持读锁、写方在换名段持写锁，
        // File.Replace 换名窗口对同进程读者不可见——槽 1 在压力开始前就已存在，不得再报瞬态 MissingFile。
        Assert.True(
            stats.MissingFile == 0,
            $"reader reported MissingFile {stats.MissingFile} time(s) although slot 1 existed before the stress run " +
            "(the rename window must be hidden by the in-process path read/write lock)");
        // 读者持读锁期间写方无法进入换名段，写方不应再撞上读者句柄导致的共享冲突 IOException。
        Assert.True(
            writerIoFailures == 0,
            $"writer hit {writerIoFailures} IOException(s) during atomic rename; in-process readers should be " +
            "excluded by the per-path write lock (no reader handle open at rename time)");

        Assert.True(CreateStore().TryLoad(1, out var finalEnvelope, out var finalReason), finalReason.ToString());
        Assert.Contains(PersistenceTestSupport.SerializeSave(finalEnvelope!.SaveGame), new[] { jsonA, jsonB });
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    /// <summary>
    /// K7：K6 压力循环的收工条件必须是"写满下限为止、时间只作上限"，而不是"每 10 秒至少写 250 次"。
    /// 这条用例是 K6 间歇性失败的确定性锚点：修复前（预算一到就收工）第一条数据会返回 false，本用例必红。
    /// </summary>
    [Theory]
    [InlineData(238, 10.026, true)] // 预算已到但还差 12 次：必须继续写（修复前在此收工，K6 判失败）
    [InlineData(250, 10.0, false)]  // 已写满下限且预算用尽：收工
    [InlineData(1999, 9.5, true)]   // 未到写入上限、预算未到：继续
    [InlineData(2000, 5.0, false)]  // 已到写入上限：收工（不必等预算）
    [InlineData(100, 29.9, true)]   // 仍差下限，硬截止未到：继续
    [InlineData(100, 30.0, false)]  // 硬截止到：收工（随后断言给出明确诊断，而不是无限等待）
    public void K7_StressLoop_KeepsWritingPastBudgetUntilMinWritesReached(
        int writes, double elapsedSeconds, bool expected)
    {
        Assert.Equal(expected, ShouldContinueStress(writes, TimeSpan.FromSeconds(elapsedSeconds)));
    }

    /// <summary>
    /// K8：跨实例协调。两个不同的 <see cref="LocalSaveStore"/> 实例指向同一目录，一个写、一个读，
    /// 读者不得看到瞬态 <see cref="LocalSaveReadFailureReason.MissingFile"/>（锁必须按路径进程级共享）。
    /// </summary>
    [Fact]
    public async Task K8_CrossInstance_WriterAndReader_NeverObservesMissingFile()
    {
        var jsonA = PersistenceTestSupport.SerializeSave(_saveA);
        var jsonB = PersistenceTestSupport.SerializeSave(_saveB);
        var writerA = CreateStore(() => _saveA);
        var writerB = CreateStore(() => _saveB);
        var reader = CreateStore(() => _saveA); // 与写方是不同实例、同一目录
        writerA.SaveCurrentSession(1);          // 预置：读者启动前槽 1 已存在

        var stats = new StressStats(jsonA, jsonB);
        using var cancellation = new CancellationTokenSource();
        var readerTask = Task.Run(() => ReadLoop(reader, stats, cancellation.Token));
        try
        {
            for (var index = 0; index < 120; index++)
            {
                (index % 2 == 0 ? writerA : writerB).SaveCurrentSession(1);
            }
        }
        finally
        {
            cancellation.Cancel();
        }

        await readerTask;

        _output.WriteLine(
            $"K8 stats: writes=120, reads={stats.TotalReads}, ok={stats.OkReads}, missingFile={stats.MissingFile}, " +
            $"invalidFormat={stats.InvalidFormat}, otherFailure={stats.OtherFailures}, torn={stats.TornReads}");

        Assert.True(stats.TotalReads > 0, "reader never ran");
        Assert.True(stats.OkReads > 0, "reader never observed a successful load");
        Assert.True(stats.MissingFile == 0, $"cross-instance reader reported MissingFile {stats.MissingFile} time(s)");
        Assert.Equal(0, stats.InvalidFormat);
        Assert.Equal(0, stats.OtherFailures);
        Assert.Equal(0, stats.TornReads);
    }

    /// <summary>
    /// K9：首次读取不受影响。没有存档文件时 <c>TryLoad</c> 立即返回 MissingFile，不进入 15ms 重试；
    /// 且锁管理器只为该路径登记一把锁，重复读不会继续新增锁对象（也不会死等）。
    /// </summary>
    [Fact]
    public void K9_FirstReadOfAbsentSave_ReturnsImmediately_AndRegistersSingleLock()
    {
        var store = CreateStore();
        var registeredBefore = PathReadWriteLock.CountRegisteredUnder(_root);

        var stopwatch = Stopwatch.StartNew();
        Assert.False(store.TryLoad(3, out var envelope, out var failureReason));
        stopwatch.Stop();

        _output.WriteLine(
            $"K9 first read of absent slot: elapsedMs={stopwatch.Elapsed.TotalMilliseconds:F3}, reason={failureReason}, " +
            $"locksBefore={registeredBefore}, locksAfter={PathReadWriteLock.CountRegisteredUnder(_root)}");

        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        // 取值依据：无文件时 TryReadEnvelope 在 File.Exists 后立即返回，不进入 5×15ms=75ms 的重试预算；
        // 50ms 高于单次 File.Exists（实测亚毫秒）一个数量级以上，又远低于重试预算，足以区分"立即返回"与"阻塞"。
        Assert.True(
            stopwatch.ElapsedMilliseconds < 50,
            $"first read of an absent save took {stopwatch.ElapsedMilliseconds} ms (expected immediate MissingFile)");

        // 只登记实际访问的这一条路径；重复读取复用同一把锁，不产生多余对象。
        Assert.Equal(registeredBefore + 1, PathReadWriteLock.CountRegisteredUnder(_root));
        for (var index = 0; index < 50; index++)
        {
            Assert.False(store.TryLoad(3, out _, out var repeatedReason));
            Assert.Equal(LocalSaveReadFailureReason.MissingFile, repeatedReason);
        }

        Assert.Equal(registeredBefore + 1, PathReadWriteLock.CountRegisteredUnder(_root));
    }

    /// <summary>
    /// K10：写锁只占换名那一小段，没有把写临时文件与 Flush(flushToDisk) 的慢活锁进去。
    /// 用 <see cref="AtomicFileWriter.LastWriteLockHoldDuration"/>（内部诊断值）对比整次原子写盘耗时；
    /// 关键是「锁持有时间不随负载大小增长，而整次写盘时间随负载增长」——换名只动目录元数据，与内容大小无关。
    /// </summary>
    [Fact]
    public void K10_WriteLock_HoldsOnlyRenameSegment_NotWholeAtomicWrite()
    {
        var directory = Path.Combine(_root, "saves");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "save-slot-1.json");
        var smallContent = PersistenceTestSupport.SerializeSave(_saveA);
        var largeContent = "{\"pad\":\"" + new string('x', 2_000_000) + "\"}";
        AtomicFileWriter.WriteAllText(path, smallContent); // 预置，使后续走 File.Replace 换名

        var small = Measure(smallContent, path, rounds: 15);
        var large = Measure(largeContent, path, rounds: 15);

        _output.WriteLine(
            $"K10 small payload ({smallContent.Length} chars): write-lock hold avg={small.Hold:F4} ms, " +
            $"full atomic write avg={small.Total:F4} ms, ratio={small.Hold / small.Total:P2}");
        _output.WriteLine(
            $"K10 large payload ({largeContent.Length} chars): write-lock hold avg={large.Hold:F4} ms, " +
            $"full atomic write avg={large.Total:F4} ms, ratio={large.Hold / large.Total:P2}");

        Assert.True(small.Hold > 0 && large.Hold > 0, "write lock hold duration was not measured");
        Assert.True(small.Hold < small.Total, "small write: lock hold must be shorter than the whole atomic write");
        Assert.True(large.Hold < large.Total, "large write: lock hold must be shorter than the whole atomic write");
        // 慢活（写临时文件 + flush 到盘）在锁外：内容大 1000 倍时整次写盘应明显变慢。
        Assert.True(
            large.Total > small.Total,
            $"expected the ~2MB atomic write to take longer than the small save " +
            $"(small={small.Total:F4} ms, large={large.Total:F4} ms)");
        // 换名段只动目录元数据：锁持有时间不随负载增长（允许抖动与固定开销，放宽到 2 倍或 +5ms）。
        Assert.True(
            large.Hold <= Math.Max(small.Hold * 2.0, small.Hold + 5.0),
            $"write-lock hold grew from {small.Hold:F4} ms (small) to {large.Hold:F4} ms (large) — " +
            "the lock appears to include the temp write/flush instead of only the rename segment");

        static (double Hold, double Total) Measure(string content, string path, int rounds)
        {
            // 内容大小改变后重新预置，保证每次都是 File.Replace 覆盖路径。
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            AtomicFileWriter.WriteAllText(path, content);
            var holdTotal = 0d;
            var totalTotal = 0d;
            for (var index = 0; index < rounds; index++)
            {
                var total = Stopwatch.StartNew();
                AtomicFileWriter.WriteAllText(path, content);
                total.Stop();

                holdTotal += AtomicFileWriter.LastWriteLockHoldDuration.TotalMilliseconds;
                totalTotal += total.Elapsed.TotalMilliseconds;
            }

            return (holdTotal / rounds, totalTotal / rounds);
        }
    }

    /// <summary>
    /// K6 压力循环的继续条件（纯函数，便于确定性锁定"时间窗只是上限"这一契约）。
    /// 修复前该判定等价于 <c>writes &lt; Max &amp;&amp; elapsed &lt; Budget</c>：10 秒预算一到就收工，
    /// 于是"写满 250 次"被隐式变成"每 10 秒至少写 250 次"的吞吐门槛，全量并行时会间歇性红。
    /// 现在的语义：未写满 <see cref="StressMinWrites"/> 就一直写，直到写满 <see cref="StressMaxWrites"/>
    /// 或用尽 <see cref="StressHardDeadline"/>；时间窗只决定"最早何时可以收工"。
    /// </summary>
    internal static bool ShouldContinueStress(int writes, TimeSpan elapsed) =>
        writes < StressMaxWrites
        && elapsed < StressHardDeadline
        && (elapsed < StressTimeBudget || writes < StressMinWrites);

    private static void ReadLoop(LocalSaveStore reader, StressStats stats, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            stats.IncrementReads();
            if (reader.TryLoad(1, out var envelope, out var failureReason))
            {
                var json = PersistenceTestSupport.SerializeSave(envelope!.SaveGame);
                if (json == stats.JsonA || json == stats.JsonB)
                {
                    stats.IncrementOk();
                }
                else
                {
                    stats.RecordTorn($"unexpected content length={json.Length}");
                }

                continue;
            }

            switch (failureReason)
            {
                case LocalSaveReadFailureReason.MissingFile:
                    stats.IncrementMissingFile();
                    break;
                case LocalSaveReadFailureReason.InvalidFormat:
                    stats.IncrementInvalidFormat();
                    break;
                default:
                    stats.IncrementOtherFailure();
                    break;
            }
        }
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);

    /// <summary>并发读统计：计数全部走 <see cref="Interlocked"/>，多读者线程共享。</summary>
    private sealed class StressStats(string jsonA, string jsonB)
    {
        private int _totalReads;
        private int _okReads;
        private int _missingFile;
        private int _invalidFormat;
        private int _otherFailures;
        private int _tornReads;

        public string JsonA { get; } = jsonA;

        public string JsonB { get; } = jsonB;

        public List<string> TornExamples { get; } = [];

        public int TotalReads => Volatile.Read(ref _totalReads);

        public int OkReads => Volatile.Read(ref _okReads);

        public int MissingFile => Volatile.Read(ref _missingFile);

        public int InvalidFormat => Volatile.Read(ref _invalidFormat);

        public int OtherFailures => Volatile.Read(ref _otherFailures);

        public int TornReads => Volatile.Read(ref _tornReads);

        public void IncrementReads() => Interlocked.Increment(ref _totalReads);

        public void IncrementOk() => Interlocked.Increment(ref _okReads);

        public void IncrementMissingFile() => Interlocked.Increment(ref _missingFile);

        public void IncrementInvalidFormat() => Interlocked.Increment(ref _invalidFormat);

        public void IncrementOtherFailure() => Interlocked.Increment(ref _otherFailures);

        public void RecordTorn(string example)
        {
            Interlocked.Increment(ref _tornReads);
            lock (TornExamples)
            {
                if (TornExamples.Count < 3)
                {
                    TornExamples.Add(example);
                }
            }
        }
    }
}
