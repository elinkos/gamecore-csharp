using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;
using System.Collections.Concurrent;
using System.Text.Json;
using Xunit.Abstractions;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// C 组：异常中断矩阵（P0）——写者/读者并发时永不读到撕裂文件、并发写同一槽、
/// 临时文件残留、写到一半崩溃（只有临时文件没有目标）。
/// 并发用例在 Windows 真实文件系统上运行；写者可能因读者持有句柄而收到共享冲突 IOException，
/// 读者也可能在换名瞬间收到共享冲突——AtomicFileWriter 的声明语义是"竞争退化为失败而非损坏"。
/// 本组断言的核心是"从未观察到损坏内容"；Windows 上 File.Replace 换名瞬间目标名短暂不存在，
/// 读者会看到瞬态 MissingFile / 共享冲突（被 catch-all 映射成 InvalidFormat），这些单独计数并输出，
/// 不与撕裂文件混为一谈（实测见 C1 输出：torn=0、contentInvalid=0）。
/// </summary>
public sealed class LocalSaveStoreInterruptionTests : IDisposable
{
    private const int WriterIterations = 200;
    private const int ConcurrentWriterIterations = 50;

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly SaveGame _saveA = PersistenceTestSupport.CreateTypicalSave();
    private readonly SaveGame _saveB = PersistenceTestSupport.CreateDifferentSave();
    private readonly ITestOutputHelper _output;

    public LocalSaveStoreInterruptionTests(ITestOutputHelper output) => _output = output;

    private LocalSaveStore CreateStore(Func<SaveGame> createSave) =>
        new(new FileSystemUserDirectory(_root), createSave, NullDiagnosticLogger.Instance);

    private string SlotPath(int slotIndex) => Path.Combine(_root, "saves", $"save-slot-{slotIndex}.json");

    [Fact]
    public async Task C1_ReaderNeverObservesTornFile_WhileWriterAlternatesTwoSaves()
    {
        var jsonA = PersistenceTestSupport.SerializeSave(_saveA);
        var jsonB = PersistenceTestSupport.SerializeSave(_saveB);
        var writerA = CreateStore(() => _saveA);
        var writerB = CreateStore(() => _saveB);
        var reader = CreateStore(() => _saveA);
        var stats = new ReaderStats(jsonA, jsonB, SlotPath(1));
        using var cancellation = new CancellationTokenSource();
        var readerTask = Task.Run(() => ReadUntilCancelled(reader, stats, cancellation.Token));

        var writerFailures = new ConcurrentQueue<Exception>();
        var successfulWrites = 0;
        var attempts = 0;
        try
        {
            while (successfulWrites < WriterIterations && attempts < WriterIterations * 40)
            {
                attempts++;
                var writer = successfulWrites % 2 == 0 ? writerA : writerB;
                try
                {
                    writer.SaveCurrentSession(1);
                    successfulWrites++;
                    Volatile.Write(ref stats.FirstWriteDone, 1);
                }
                catch (IOException exception)
                {
                    writerFailures.Enqueue(exception);
                }
            }
        }
        finally
        {
            cancellation.Cancel();
            await readerTask;
        }

        _output.WriteLine(
            $"C1 stats: writes={successfulWrites}/{WriterIterations} (attempts={attempts}, writer sharing violations={writerFailures.Count}), " +
            $"reader ok={stats.OkReads}, torn={stats.TornReads}, rawOk={stats.RawOkReads}, tornRaw={stats.TornRawReads}, " +
            $"contentInvalid={stats.ContentInvalidReads}, " +
            $"transient IoMappedToInvalidFormat={stats.TransientIoReads}, missingBeforeFirstWrite={stats.MissingBeforeFirstWrite}, " +
            $"nameWindowMissAfterFirstWrite={stats.NameWindowMissesAfterFirstWrite}, reads={stats.TotalReads}");

        Assert.True(successfulWrites >= WriterIterations, $"writer completed only {successfulWrites}/{WriterIterations} writes ({attempts} attempts).");
        Assert.All(writerFailures, static exception => Assert.IsAssignableFrom<IOException>(exception));
        Assert.True(stats.OkReads > 0, "reader must have observed at least one successful read.");
        Assert.True(
            stats.TornReads == 0,
            $"reader observed {stats.TornReads} torn read(s): {string.Join(" | ", stats.TornExamples)}");
        Assert.True(
            stats.TornRawReads == 0,
            $"raw reader observed {stats.TornRawReads} torn/truncated read(s): {string.Join(" | ", stats.TornExamples)}");
        Assert.True(stats.RawOkReads > 0, "raw reader must have observed at least one successful read.");
        Assert.True(
            stats.ContentInvalidReads == 0,
            $"reader observed {stats.ContentInvalidReads} InvalidFormat read(s) whose file content was actually unparsable: " +
            string.Join(" | ", stats.ContentInvalidExamples));
        // 如实记录（Windows 实测）：File.Replace 换名瞬间目标名短暂不存在，并发读者会收到瞬态 MissingFile
        // （本机 2.4 万次读中约 1.6 万次），这不是存档丢失——写者结束后文件必须仍然存在且可解析（下方收尾断言）。
        // 若运行时把存档写入放到后台线程，存档列表在写入瞬间可能闪现"空槽"，需在待补充池跟进。
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));

        // 收尾：最终文件必是两者之一且可解析。
        Assert.True(reader.TryLoad(1, out var finalEnvelope, out var finalReason), finalReason.ToString());
        Assert.Contains(PersistenceTestSupport.SerializeSave(finalEnvelope!.SaveGame), new[] { jsonA, jsonB });
    }

    [Fact]
    public async Task C2_TwoConcurrentWritersSameSlot_NeverCrashWithUnexpectedException_FinalFileParses()
    {
        var failures = new ConcurrentQueue<Exception>();
        var successes = 0;

        async Task WriteAsync(Func<SaveGame> createSave)
        {
            var store = CreateStore(createSave);
            var done = 0;
            var attempts = 0;
            while (done < ConcurrentWriterIterations && attempts < ConcurrentWriterIterations * 40)
            {
                attempts++;
                try
                {
                    store.SaveCurrentSession(2);
                    done++;
                    Interlocked.Increment(ref successes);
                }
                catch (IOException exception)
                {
                    failures.Enqueue(exception);
                }
            }

            await Task.CompletedTask;
        }

        await Task.WhenAll(Task.Run(() => WriteAsync(() => _saveA)), Task.Run(() => WriteAsync(() => _saveB)));

        _output.WriteLine($"C2 stats: successes={successes}, ioFailures={failures.Count}");
        Assert.True(successes >= ConcurrentWriterIterations * 2, $"only {successes} writes succeeded.");
        Assert.All(failures, static exception => Assert.IsAssignableFrom<IOException>(exception));

        var reader = CreateStore(() => _saveA);
        Assert.True(reader.HasSave(2));
        Assert.True(reader.TryLoad(2, out var envelope, out var failureReason), failureReason.ToString());
        var finalJson = PersistenceTestSupport.SerializeSave(envelope!.SaveGame);
        Assert.True(
            finalJson == PersistenceTestSupport.SerializeSave(_saveA) || finalJson == PersistenceTestSupport.SerializeSave(_saveB),
            "final file must be exactly one of the two saves.");
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Fact]
    public void C3_LeftoverTempFile_DoesNotAffectHasSaveOrTryLoad()
    {
        var store = CreateStore(() => _saveA);
        store.SaveCurrentSession(1);
        var residue = Path.Combine(_root, "saves", "save-slot-1.json.tmp-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(residue, "{\"Version\":2,\"SaveGame\":{\"Ver");

        Assert.True(store.HasSave(1));
        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
        Assert.True(store.GetSlotSummary(1).CanLoad);
        Assert.Single(store.GetSlotSummaries().Where(static summary => summary.HasSave));

        // 下一次成功写入不依赖残留清理；残留本身也不会被当作存档读出。
        store.SaveCurrentSession(1);
        Assert.True(File.Exists(residue));
        Assert.True(store.TryLoad(1, out var again, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(again!.SaveGame));
    }

    [Fact]
    public void C3_LeftoverTempFileOnly_HasSaveIsFalseAndTryLoadReportsMissingFile()
    {
        Directory.CreateDirectory(Path.Combine(_root, "saves"));
        File.WriteAllText(Path.Combine(_root, "saves", "save-slot-3.json.tmp-" + Guid.NewGuid().ToString("N")), "{\"Version\":2,\"SaveGame\":{\"Ver");
        var store = CreateStore(() => _saveA);

        Assert.False(store.HasSave(3));
        Assert.False(store.TryLoad(3, out var envelope, out var failureReason));
        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        Assert.False(store.GetSlotSummary(3).HasSave);
    }

    [Fact]
    public void C4_CrashAfterTempWriteBeforeRename_ReportsMissingFile()
    {
        // 模拟：AtomicFileWriter 已把完整内容写进临时文件并 flush，但在 File.Move 换名前进程崩溃。
        Directory.CreateDirectory(Path.Combine(_root, "saves"));
        var completeJson = JsonSerializer.Serialize(
            new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _saveA, DateTimeOffset.UtcNow),
            GameJson.Default);
        File.WriteAllText(Path.Combine(_root, "saves", "save-slot-4.json.tmp-" + Guid.NewGuid().ToString("N")), completeJson);
        File.WriteAllText(Path.Combine(_root, "saves", "autosave.json.tmp-" + Guid.NewGuid().ToString("N")), completeJson);
        var store = CreateStore(() => _saveA);

        Assert.False(store.HasSave(4));
        Assert.False(store.TryLoad(4, out var envelope, out var failureReason));
        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        Assert.False(store.TryLoadAutoSave(out var autoEnvelope, out var autoReason));
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, autoReason);
        var summary = store.GetSlotSummary(4);
        Assert.False(summary.HasSave);
        Assert.False(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.None, summary.FailureReason);

        // 崩溃后首次正常写入恢复可用（临时残留不阻塞首写 Move）。
        store.SaveCurrentSession(4);
        Assert.True(store.TryLoad(4, out var recovered, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(recovered!.SaveGame));
    }

    private static void ReadUntilCancelled(LocalSaveStore reader, ReaderStats stats, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            stats.TotalReads++;
            // 通道 1：经 store 读取。成功时内容必须恰好是 A 或 B；失败时按原因分类。
            if (reader.TryLoad(1, out var envelope, out var reason))
            {
                var json = PersistenceTestSupport.SerializeSave(envelope!.SaveGame);
                if (json == stats.JsonA || json == stats.JsonB)
                {
                    stats.OkReads++;
                }
                else
                {
                    stats.TornReads++;
                    stats.RecordExample(stats.TornExamples, $"store returned unexpected content length={json.Length}");
                }
            }
            else
            {
                stats.ClassifyFailure(reason);
            }

            // 通道 2：绕过 store 直接读盘。store 的 catch-all 会把"读到半截内容抛 JsonException"与
            // "共享冲突 IOException"都映射成 InvalidFormat，无法区分；直接读盘能抓到真正的撕裂/截断内容
            // （非原子 File.WriteAllText 写法下这里会报红，反向验证 R4 即靠此通道）。
            stats.PeekRaw();
        }
    }

    /// <summary>
    /// 读者统计：<see cref="TornReads"/> 是 store 返回了既非 A 也非 B 的内容；
    /// <see cref="TornRawReads"/> 是直接读盘拿到不可解析/空内容（真正的撕裂或截断）；
    /// <see cref="ContentInvalidReads"/> 是 TryLoad 报 InvalidFormat 且随后直接读盘确认内容不可解析（真正损坏）；
    /// <see cref="TransientIoReads"/> 是 TryLoad 报 InvalidFormat 但直接读盘得到 IOException 或内容完好
    /// （换名瞬间的共享冲突，被 LocalSaveStore 的 catch-all 映射成 InvalidFormat——已作为发现单独汇报，不计入撕裂）；
    /// <see cref="NameWindowMissesAfterFirstWrite"/> 是首写之后 TryLoad 报 MissingFile（换名瞬间目标名不存在的窗口）。
    /// </summary>
    private sealed class ReaderStats(string jsonA, string jsonB, string slotPath)
    {
        public int FirstWriteDone;

        public int OkReads;

        public int TornReads;

        public int TornRawReads;

        public int RawOkReads;

        public int ContentInvalidReads;

        public int TransientIoReads;

        public int MissingBeforeFirstWrite;

        public int NameWindowMissesAfterFirstWrite;

        public int TotalReads;

        public ConcurrentQueue<string> TornExamples { get; } = new();

        public ConcurrentQueue<string> ContentInvalidExamples { get; } = new();

        public string JsonA { get; } = jsonA;

        public string JsonB { get; } = jsonB;

        public void ClassifyFailure(LocalSaveReadFailureReason reason)
        {
            if (reason == LocalSaveReadFailureReason.MissingFile)
            {
                if (Volatile.Read(ref FirstWriteDone) == 1)
                {
                    NameWindowMissesAfterFirstWrite++;
                }
                else
                {
                    MissingBeforeFirstWrite++;
                }

                return;
            }

            // 非 MissingFile 的失败（期望只有 InvalidFormat）：直接读盘复核。
            // 换名瞬间的共享冲突会在这里再次表现为 IOException（瞬态，内容未被读到）；
            // 若能读到字节，则字节必须能被完整解析——否则才是真正的损坏/撕裂。
            string raw;
            try
            {
                raw = File.ReadAllText(slotPath);
            }
            catch (IOException)
            {
                TransientIoReads++;
                return;
            }

            if (IsParsableObject(raw))
            {
                // 可解析：读句柄层面的瞬态失败，内容完好。
                TransientIoReads++;
                return;
            }

            ContentInvalidReads++;
            RecordExample(ContentInvalidExamples, raw.Length > 120 ? raw[..120] : raw);
        }

        public void PeekRaw()
        {
            string raw;
            try
            {
                raw = File.ReadAllText(slotPath);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                // 首写前文件尚不存在；换名窗口由通道 1 的 MissingFile 计数覆盖。
                return;
            }
            catch (IOException)
            {
                TransientIoReads++;
                return;
            }

            if (raw.Length == 0)
            {
                // 读到 0 字节：目标被截断（非原子写法打开即截断）——撕裂。
                TornRawReads++;
                RecordExample(TornExamples, "raw read returned 0 bytes");
                return;
            }

            if (IsParsableObject(raw))
            {
                RawOkReads++;
                return;
            }

            TornRawReads++;
            RecordExample(TornExamples, $"raw length={raw.Length} tail={raw[^Math.Min(60, raw.Length)..]}");
        }

        private static bool IsParsableObject(string raw)
        {
            try
            {
                using var document = JsonDocument.Parse(raw);
                return document.RootElement.ValueKind == JsonValueKind.Object;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        public void RecordExample(ConcurrentQueue<string> target, string example)
        {
            if (target.Count < 3)
            {
                target.Enqueue(example);
            }
        }
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
