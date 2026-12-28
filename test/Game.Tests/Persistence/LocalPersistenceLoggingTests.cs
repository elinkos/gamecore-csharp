using System.Text.Json;
using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>J 组：日志行为（P2，只锁关键路径）——损坏文件记 Warning、成功保存记 Info。</summary>
public sealed class LocalPersistenceLoggingTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly CapturingLogger _logger = new();
    private readonly SaveGame _save = PersistenceTestSupport.CreateTypicalSave();

    private string SlotPath => Path.Combine(_root, "saves", "save-slot-1.json");

    private LocalSaveStore CreateStore() =>
        new(new FileSystemUserDirectory(_root), () => _save, _logger);

    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("")]
    public void J1_CorruptedSaveFile_TryLoadLogsWarningWithPath(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        File.WriteAllText(SlotPath, content);
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out _, out var failureReason));
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, failureReason);

        var warning = Assert.Single(_logger.Entries.Where(static entry => entry.Level == DiagnosticLogLevel.Warning));
        Assert.Contains(SlotPath, warning.Message, StringComparison.Ordinal);
        Assert.Equal(0, _logger.CountAt(DiagnosticLogLevel.Error));
    }

    [Theory]
    [InlineData(0, LocalSaveReadFailureReason.EnvelopeVersionMismatch)]
    [InlineData(SaveGame.CurrentVersion - 1, LocalSaveReadFailureReason.SaveVersionMismatch)]
    public void J1_VersionMismatch_TryLoadLogsWarning(int version, LocalSaveReadFailureReason expectedReason)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        var envelope = version == 0
            ? new LocalSaveEnvelope(0, _save, DateTimeOffset.UtcNow)
            : new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _save with { Version = version }, DateTimeOffset.UtcNow);
        File.WriteAllText(SlotPath, JsonSerializer.Serialize(envelope, GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out _, out var failureReason));
        Assert.Equal(expectedReason, failureReason);
        Assert.Contains(_logger.Entries, static entry => entry.Level == DiagnosticLogLevel.Warning);
        Assert.Equal(0, _logger.CountAt(DiagnosticLogLevel.Error));
    }

    [Fact]
    public void J1_MissingFile_TryLoadDoesNotLogWarning()
    {
        var store = CreateStore();

        Assert.False(store.TryLoad(1, out _, out var failureReason));
        Assert.Equal(LocalSaveReadFailureReason.MissingFile, failureReason);
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public void J2_SuccessfulSaveAndLoad_LogsInfoWithPath()
    {
        var store = CreateStore();

        var path = store.SaveCurrentSession(1);
        Assert.True(store.TryLoad(1, out _, out _));
        store.SaveCurrentSessionToAutoSave();
        Assert.True(store.TryLoadAutoSave(out _, out _));
        Assert.True(store.DeleteSave(1));

        var infos = _logger.Entries.Where(static entry => entry.Level == DiagnosticLogLevel.Info).Select(static entry => entry.Message).ToList();
        Assert.Contains(infos, message => message.Contains("Saved slot 1", StringComparison.Ordinal) && message.Contains(path, StringComparison.Ordinal));
        Assert.Contains(infos, message => message.Contains("Loaded slot 1", StringComparison.Ordinal) && message.Contains(path, StringComparison.Ordinal));
        Assert.Contains(infos, message => message.Contains("Saved autosave", StringComparison.Ordinal));
        Assert.Contains(infos, message => message.Contains("Loaded autosave", StringComparison.Ordinal));
        Assert.Contains(infos, message => message.Contains("Deleted slot 1", StringComparison.Ordinal));
        Assert.Equal(0, _logger.CountAt(DiagnosticLogLevel.Warning));
    }

    [Fact]
    public void J2_UpgradeOfOlderEnvelopeVersion_LogsInfoOnlyWhenPayloadVersionChanges()
    {
        // 信封 v1 + 存档已是当前版本：允许加载、不记 Warning、不记"Upgraded"日志。
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        File.WriteAllText(SlotPath, JsonSerializer.Serialize(new LocalSaveEnvelope(1, _save, DateTimeOffset.UtcNow), GameJson.Default));
        var store = CreateStore();

        Assert.True(store.TryLoad(1, out var envelope, out _));

        Assert.Equal(1, envelope!.Version);
        Assert.Equal(0, _logger.CountAt(DiagnosticLogLevel.Warning));
        Assert.DoesNotContain(_logger.Messages, static message => message.Contains("Upgraded", StringComparison.Ordinal));
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
