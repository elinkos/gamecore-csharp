using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// B 组：<see cref="LocalSaveStore"/> 功能矩阵（P0）——往返、槽边界、缺失/损坏/版本不匹配、
/// 摘要、覆盖写、编码与目录副作用、工厂失败、跨实例共享、时间戳、目标被占用。
/// 全部在隔离临时根目录内操作真实文件。
/// </summary>
public sealed class LocalSaveStoreTests : IDisposable
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly SaveGame _saveA = PersistenceTestSupport.CreateTypicalSave();
    private readonly SaveGame _saveB = PersistenceTestSupport.CreateDifferentSave();

    private LocalSaveStore CreateStore(Func<SaveGame>? createSave = null, IDiagnosticLogger? logger = null) =>
        new(
            new FileSystemUserDirectory(_root),
            createSave ?? (() => _saveA),
            logger ?? NullDiagnosticLogger.Instance);

    private string SlotPath(int slotIndex) =>
        Path.Combine(_root, "saves", $"save-slot-{slotIndex}.json");

    private string AutoSavePath => Path.Combine(_root, "saves", "autosave.json");

    private void WriteRawSlot(int slotIndex, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath(slotIndex))!);
        File.WriteAllText(SlotPath(slotIndex), content);
    }

    private string SerializeEnvelope(LocalSaveEnvelope envelope) =>
        JsonSerializer.Serialize(envelope, GameJson.Default);

    [Fact]
    public void B1_SlotsOneToFour_RoundTripAllFields()
    {
        var saves = new Dictionary<int, SaveGame>
        {
            [1] = _saveA,
            [2] = _saveB,
            [3] = PersistenceTestSupport.CreateSession(7, 9).SaveGameService.CreateSave(),
            [4] = PersistenceTestSupport.CreateSession(55_555, 100, withCompanion: false).SaveGameService.CreateSave(),
        };
        Assert.Equal(4, saves.Count);

        foreach (var (slot, saveGame) in saves)
        {
            var store = CreateStore(() => saveGame);
            var path = store.SaveCurrentSession(slot);
            Assert.Equal(SlotPath(slot), path);

            Assert.True(store.TryLoad(slot, out var envelope, out var failureReason), $"slot {slot}: {failureReason}");
            Assert.NotNull(envelope);
            Assert.Equal(LocalSaveReadFailureReason.None, failureReason);
            Assert.Equal(LocalSaveEnvelope.CurrentVersion, envelope.Version);
            Assert.Equal(PersistenceTestSupport.SerializeSave(saveGame), PersistenceTestSupport.SerializeSave(envelope.SaveGame));
            Assert.Equal(saveGame.Currency.Silver, envelope.SaveGame.Currency.Silver);
            Assert.Equal(saveGame.Adventure.Round, envelope.SaveGame.Adventure.Round);
            Assert.Equal(saveGame.Party.MemberIds.Count, envelope.SaveGame.Party.MemberIds.Count);
            Assert.Equal(saveGame.Version, envelope.SaveGame.Version);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void B2_SlotBoundary_ValidSlots_AcceptedByAllMethods(int slotIndex)
    {
        var store = CreateStore();

        store.SaveCurrentSession(slotIndex);
        Assert.True(store.HasSave(slotIndex));
        Assert.True(store.TryLoad(slotIndex, out _, out var failureReason));
        Assert.Equal(LocalSaveReadFailureReason.None, failureReason);
        Assert.True(store.GetSlotSummary(slotIndex).HasSave);
        Assert.True(store.DeleteSave(slotIndex));
        Assert.False(store.HasSave(slotIndex));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void B2_SlotBoundary_InvalidSlots_RejectedByAllFiveMethods(int slotIndex)
    {
        var store = CreateStore();
        store.SaveCurrentSession(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => store.SaveCurrentSession(slotIndex));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.TryLoad(slotIndex, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.DeleteSave(slotIndex));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.HasSave(slotIndex));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.GetSlotSummary(slotIndex));
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "saves")));
    }

    [Fact]
    public void B3_MissingFile_ReturnsFalseWithMissingFileReason()
    {
        var store = CreateStore();

        Assert.False(store.TryLoad(2, out var envelope, out var failureReason));

        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        Assert.False(store.HasSave(2));
        Assert.False(store.TryLoadAutoSave(out var autoEnvelope, out var autoReason));
        Assert.Null(autoEnvelope);
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, autoReason);
    }

    [Fact]
    public void B4_TruncatedJson_ReturnsInvalidFormat()
    {
        var json = SerializeEnvelope(new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _saveA, FixedNow));
        WriteRawSlot(1, json[..(json.Length / 2)]);
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n")]
    public void B5_EmptyFile_ReturnsInvalidFormat(string content)
    {
        WriteRawSlot(1, content);
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Theory]
    [InlineData("this is not json at all")]
    [InlineData("{")]
    [InlineData("{\"Version\": 2, \"SaveGame\": {")]
    public void B6_PlainText_ReturnsInvalidFormat(string content)
    {
        WriteRawSlot(1, content);
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Fact]
    public void B7_NullLiteral_ReturnsInvalidFormat()
    {
        WriteRawSlot(1, "null");
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Fact]
    public void B8_JsonArray_ReturnsInvalidFormat()
    {
        WriteRawSlot(1, "[" + SerializeEnvelope(new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _saveA, FixedNow)) + "]");
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Theory]
    [InlineData("envelope-version")]
    [InlineData("save-version")]
    [InlineData("round")]
    [InlineData("silver")]
    public void B9_FieldTypeMismatch_ReturnsInvalidFormat(string target)
    {
        var node = JsonNode.Parse(SerializeEnvelope(new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _saveA, FixedNow)))!;
        switch (target)
        {
            case "envelope-version":
                node["Version"] = "two";
                break;
            case "save-version":
                node["SaveGame"]!["Version"] = "many";
                break;
            case "round":
                node["SaveGame"]!["Adventure"]!["Round"] = "three";
                break;
            case "silver":
                node["SaveGame"]!["Currency"]!["Silver"] = "a lot";
                break;
            default:
                throw new InvalidOperationException("Unknown target.");
        }

        WriteRawSlot(1, node.ToJsonString());
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.InvalidFormat);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void B10_EnvelopeVersionZeroOrNegative_ReturnsEnvelopeVersionMismatch(int envelopeVersion)
    {
        WriteRawSlot(1, SerializeEnvelope(new LocalSaveEnvelope(envelopeVersion, _saveA, FixedNow)));
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.EnvelopeVersionMismatch);
    }

    [Theory]
    [InlineData(LocalSaveEnvelope.CurrentVersion + 1)]
    [InlineData(int.MaxValue)]
    public void B11_EnvelopeVersionAboveCurrent_ReturnsEnvelopeVersionMismatch(int envelopeVersion)
    {
        WriteRawSlot(1, SerializeEnvelope(new LocalSaveEnvelope(envelopeVersion, _saveA, FixedNow)));
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.EnvelopeVersionMismatch);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(SaveGame.MinimumMigratableVersion - 1)]
    [InlineData(SaveGame.CurrentVersion + 1)]
    [InlineData(int.MaxValue)]
    public void B12_SaveVersionOutsideMigratableRange_ReturnsSaveVersionMismatch(int saveVersion)
    {
        WriteRawSlot(1, SerializeEnvelope(new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _saveA with { Version = saveVersion }, FixedNow)));
        var store = CreateStore();

        AssertReadFails(store, 1, LocalSaveReadFailureReason.SaveVersionMismatch);
    }

    [Fact]
    public void B13_SaveVersionAtMinimumMigratable_LoadsAtCurrentVersion_WhenNoMigrationStepRegistered()
    {
        // 如实记录：SaveGame.MinimumMigratableVersion == CurrentVersion，且开发期迁移链为空
        // （SaveMigrationChain.DevelopmentDefault），因此"低于当前版本但可迁移"的存档目前不存在。
        // 这里锁定下界点（MinimumMigratableVersion）可加载且负载版本为 CurrentVersion；
        // 一旦注册了迁移步骤，应把该步骤的 FromVersion 加进本用例的版本列表。
        Assert.Empty(SaveMigrationChain.DevelopmentDefault.Steps);
        Assert.Equal(SaveGame.CurrentVersion, SaveGame.MinimumMigratableVersion);

        WriteRawSlot(1, SerializeEnvelope(new LocalSaveEnvelope(
            LocalSaveEnvelope.CurrentVersion,
            _saveA with { Version = SaveGame.MinimumMigratableVersion },
            FixedNow)));
        var store = CreateStore();

        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());

        Assert.NotNull(envelope);
        Assert.Equal(SaveGame.CurrentVersion, envelope.SaveGame.Version);
        Assert.Equal(_saveA.Currency.Silver, envelope.SaveGame.Currency.Silver);
    }

    [Fact]
    public void B14_AutoSaveAndSlots_AreIndependent()
    {
        var store = CreateStore(() => _saveA);
        var autoStore = CreateStore(() => _saveB);

        store.SaveCurrentSession(1);
        store.SaveCurrentSession(3);
        autoStore.SaveCurrentSessionToAutoSave();

        Assert.True(store.TryLoad(1, out var slotEnvelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(slotEnvelope!.SaveGame));
        Assert.True(store.TryLoadAutoSave(out var autoEnvelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveB), PersistenceTestSupport.SerializeSave(autoEnvelope!.SaveGame));

        var autoSummary = store.GetAutoSaveSummary();
        Assert.Equal(LocalSaveStore.AutoSaveSlotIndex, autoSummary.SlotIndex);
        Assert.Equal(0, autoSummary.SlotIndex);
        Assert.Equal("自动存档", autoSummary.Title);
        Assert.True(autoSummary.HasSave);
        Assert.True(autoSummary.CanLoad);
        Assert.Equal(_saveB.Adventure.Round, autoSummary.Round);

        var summaries = store.GetSlotSummaries();
        Assert.Equal(4, summaries.Count);
        Assert.Equal(LocalSaveStore.SlotCount, summaries.Count);
        Assert.Equal(new[] { 1, 2, 3, 4 }, summaries.Select(static summary => summary.SlotIndex).ToList());
        Assert.True(summaries[0].HasSave);
        Assert.False(summaries[1].HasSave);
        Assert.True(summaries[2].HasSave);
        Assert.False(summaries[3].HasSave);
        Assert.All(summaries, static summary => Assert.Null(summary.Title));

        // 删除槽不影响自动存档，反之自动存档也不是任何槽。
        Assert.True(store.DeleteSave(1));
        Assert.True(store.TryLoadAutoSave(out _, out _));
        Assert.False(store.HasSave(1));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "saves"), "save-slot-1*"));
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "saves"), "autosave*"));
    }

    [Fact]
    public void B15_SummaryFields_ReflectSaveContent()
    {
        var store = CreateStore(() => _saveA);
        store.SaveCurrentSession(1);

        var summary = store.GetSlotSummary(1);

        Assert.Equal(1, summary.SlotIndex);
        Assert.True(summary.HasSave);
        Assert.True(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.None, summary.FailureReason);
        Assert.Equal(PersistenceTestSupport.HeroName, summary.LeaderName);
        Assert.Equal(PersistenceTestSupport.HeroPortrait, summary.LeaderPortrait);
        Assert.Equal(2, summary.PartyMemberCount);
        Assert.Equal(3, summary.Round);
        Assert.Equal(GameDifficulty.Hard, summary.Difficulty);
        Assert.Equal("sample_map", summary.CurrentMapId);
        Assert.NotNull(summary.SavedAtUtc);
        Assert.NotNull(summary.Clock);
    }

    [Fact]
    public void B15_EmptySlotSummary_HasNoSaveAndCannotLoad()
    {
        var store = CreateStore();

        var summary = store.GetSlotSummary(4);

        Assert.False(summary.HasSave);
        Assert.False(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.None, summary.FailureReason);
        Assert.Null(summary.LeaderName);
        Assert.Null(summary.SavedAtUtc);
    }

    [Fact]
    public void B15_CorruptedSlotSummary_HasSaveWithFailureReasonAndCannotLoad()
    {
        WriteRawSlot(2, "{ not valid");
        var store = CreateStore();

        var summary = store.GetSlotSummary(2);

        Assert.True(summary.HasSave);
        Assert.False(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, summary.FailureReason);
        Assert.NotEqual(LocalSaveReadFailureReason.None, summary.FailureReason);
        Assert.Null(summary.LeaderName);
    }

    [Fact]
    public void B16_OverwriteSlot_SecondSaveFullyReplacesFirst()
    {
        var saveGame = _saveA;
        var store = CreateStore(() => saveGame);
        store.SaveCurrentSession(1);
        saveGame = _saveB;

        store.SaveCurrentSession(1);

        Assert.True(store.TryLoad(1, out var envelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveB), PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
        Assert.NotEqual(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(envelope.SaveGame));
        Assert.Equal(_saveB.Adventure.Round, envelope.SaveGame.Adventure.Round);
        Assert.Single(Directory.GetFiles(Path.Combine(_root, "saves")));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Fact]
    public void B17_WriteProducesUtf8WithoutBom_CreatesDirectoryOnFirstWrite_UsesExpectedFileNames()
    {
        var savesDirectory = Path.Combine(_root, "saves");
        Assert.False(Directory.Exists(savesDirectory));
        var store = CreateStore();

        var slotPath = store.SaveCurrentSession(2);
        var autoSavePath = store.SaveCurrentSessionToAutoSave();

        Assert.True(Directory.Exists(savesDirectory));
        Assert.Equal(SlotPath(2), slotPath);
        Assert.Equal(AutoSavePath, autoSavePath);
        Assert.Equal(
            new[] { AutoSavePath, SlotPath(2) },
            Directory.GetFiles(savesDirectory).OrderBy(static path => path, StringComparer.Ordinal).ToList());

        foreach (var path in new[] { slotPath, autoSavePath })
        {
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, $"{path} must not start with a BOM.");
            Assert.Equal('{', (char)bytes[0]);
            Assert.Contains("李逍遥", File.ReadAllText(path), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void B18_CreateSaveThrows_KeepsOldContentAndLeavesNoTempResidue()
    {
        var store = CreateStore(() => _saveA);
        store.SaveCurrentSession(1);
        var originalBytes = File.ReadAllBytes(SlotPath(1));
        var throwingStore = CreateStore(() => throw new InvalidOperationException("session not ready"));

        var error = Assert.Throws<InvalidOperationException>(() => throwingStore.SaveCurrentSession(1));

        Assert.Equal("session not ready", error.Message);
        Assert.Equal(originalBytes, File.ReadAllBytes(SlotPath(1)));
        Assert.True(store.TryLoad(1, out var envelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveA), PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Fact]
    public void B18_CreateSaveThrowsOnFreshSlot_CreatesNeitherFileNorDirectory()
    {
        var throwingStore = CreateStore(() => throw new InvalidOperationException("boom"));

        Assert.Throws<InvalidOperationException>(() => throwingStore.SaveCurrentSession(3));

        Assert.False(Directory.Exists(Path.Combine(_root, "saves")));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Fact]
    public void B19_TwoStoreInstancesSharingDirectory_ReadWhatTheOtherWrote()
    {
        // 模拟重启：写入方与读取方是不同 store 实例、不同 FileSystemUserDirectory 实例、不同 SaveGame 对象。
        var writer = new LocalSaveStore(new FileSystemUserDirectory(_root), () => _saveB, NullDiagnosticLogger.Instance);
        writer.SaveCurrentSession(4);
        writer.SaveCurrentSessionToAutoSave();
        var restartedReader = new LocalSaveStore(new FileSystemUserDirectory(_root), () => _saveA, NullDiagnosticLogger.Instance);

        Assert.True(restartedReader.HasSave(4));
        Assert.True(restartedReader.TryLoad(4, out var slotEnvelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveB), PersistenceTestSupport.SerializeSave(slotEnvelope!.SaveGame));
        Assert.True(restartedReader.TryLoadAutoSave(out var autoEnvelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveB), PersistenceTestSupport.SerializeSave(autoEnvelope!.SaveGame));
        Assert.Equal(PersistenceTestSupport.HeroName, restartedReader.GetSlotSummary(4).LeaderName);
    }

    [Fact]
    public void B20_SavedAtUtc_IsCloseToCurrentUtcTime()
    {
        var store = CreateStore();
        var before = DateTimeOffset.UtcNow;

        store.SaveCurrentSession(1);

        var after = DateTimeOffset.UtcNow;
        Assert.True(store.TryLoad(1, out var envelope, out _));
        var savedAt = envelope!.SavedAtUtc;
        Assert.True(savedAt >= before.AddSeconds(-1) && savedAt <= after.AddSeconds(1), $"SavedAtUtc {savedAt} not within [{before}, {after}].");
        Assert.Equal(TimeSpan.Zero, savedAt.Offset);
        Assert.Equal(savedAt, store.GetSlotSummary(1).SavedAtUtc);
    }

    [Fact]
    public void B21_TargetFileLockedExclusively_SaveThrowsIOExceptionAndKeepsOldContent()
    {
        var store = CreateStore(() => _saveB);
        store.SaveCurrentSession(1);
        var originalBytes = File.ReadAllBytes(SlotPath(1));

        using (File.Open(SlotPath(1), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => store.SaveCurrentSession(1));
        }

        Assert.Equal(originalBytes, File.ReadAllBytes(SlotPath(1)));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
        // 锁释放后再次保存恢复正常。
        store.SaveCurrentSession(1);
        Assert.True(store.TryLoad(1, out var envelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(_saveB), PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
    }

    [Fact]
    public void B21_AutoSaveTargetLocked_ThrowsIOExceptionAndKeepsOldContent()
    {
        var store = CreateStore(() => _saveB);
        store.SaveCurrentSessionToAutoSave();
        var originalBytes = File.ReadAllBytes(AutoSavePath);

        using (File.Open(AutoSavePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => store.SaveCurrentSessionToAutoSave());
        }

        Assert.Equal(originalBytes, File.ReadAllBytes(AutoSavePath));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    private static void AssertReadFails(LocalSaveStore store, int slotIndex, LocalSaveReadFailureReason expectedReason)
    {
        Assert.False(store.TryLoad(slotIndex, out var envelope, out var failureReason));
        Assert.Null(envelope);
        Assert.Equal(expectedReason, failureReason);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
