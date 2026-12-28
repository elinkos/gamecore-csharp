using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// H 组：时区与时间（P1）。造法：手工把合法信封 JSON（含指定偏移的 SavedAtUtc）写进槽文件，再经 TryLoad 读出。
/// 偏移与 UTC 时刻都必须原样保持——存档 UI 显示本地时间时不能因落盘而漂移。
/// </summary>
public sealed class LocalSaveTimeZoneTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly SaveGame _save = PersistenceTestSupport.CreateTypicalSave();

    private string SlotPath => Path.Combine(_root, "saves", "save-slot-1.json");

    private LocalSaveStore CreateStore() =>
        new(new FileSystemUserDirectory(_root), () => _save, NullDiagnosticLogger.Instance);

    private void WriteEnvelopeWithSavedAt(string savedAtUtcLiteral)
    {
        var node = JsonNode.Parse(JsonSerializer.Serialize(
            new LocalSaveEnvelope(LocalSaveEnvelope.CurrentVersion, _save, DateTimeOffset.UtcNow),
            GameJson.Default))!;
        node["SavedAtUtc"] = savedAtUtcLiteral;
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        File.WriteAllText(SlotPath, node.ToJsonString());
    }

    [Theory]
    [InlineData("2026-06-01T12:00:00+08:00", 8 * 60)]
    [InlineData("2026-06-01T07:00:00-05:00", -5 * 60)]
    [InlineData("2026-06-01T17:45:00+05:45", 5 * 60 + 45)]
    [InlineData("2026-06-01T04:00:00Z", 0)]
    [InlineData("2026-06-01T04:00:00+00:00", 0)]
    public void H1_SavedAtUtc_RoundTripsUtcInstantAndOffset(string literal, int offsetMinutes)
    {
        var expected = DateTimeOffset.Parse(literal, CultureInfo.InvariantCulture);
        WriteEnvelopeWithSavedAt(literal);
        var store = CreateStore();

        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());

        Assert.NotNull(envelope);
        Assert.Equal(expected, envelope.SavedAtUtc);
        Assert.Equal(expected.UtcDateTime, envelope.SavedAtUtc.UtcDateTime);
        Assert.Equal(TimeSpan.FromMinutes(offsetMinutes), envelope.SavedAtUtc.Offset);
        Assert.Equal(expected.Offset, envelope.SavedAtUtc.Offset);
        Assert.Equal(expected.LocalDateTime, envelope.SavedAtUtc.LocalDateTime);
        Assert.Equal(expected, store.GetSlotSummary(1).SavedAtUtc);
    }

    [Theory]
    [InlineData("2026-03-08T07:00:00Z")]         // 美东 2026 春令时切换瞬间：02:00 EST -> 03:00 EDT
    [InlineData("2026-03-08T01:59:59-05:00")]    // 切换前一秒
    [InlineData("2026-03-08T03:00:00-04:00")]    // 切换后一秒
    [InlineData("2026-11-01T01:30:00-04:00")]    // 秋令时重叠段（第一次 01:30，EDT）
    [InlineData("2026-11-01T01:30:00-05:00")]    // 秋令时重叠段（第二次 01:30，EST）
    public void H2_DaylightSavingTransitionInstants_RoundTripUnchanged(string literal)
    {
        var expected = DateTimeOffset.Parse(literal, CultureInfo.InvariantCulture);
        WriteEnvelopeWithSavedAt(literal);
        var store = CreateStore();

        Assert.True(store.TryLoad(1, out var envelope, out _));

        Assert.Equal(expected, envelope!.SavedAtUtc);
        Assert.Equal(expected.Offset, envelope.SavedAtUtc.Offset);
        Assert.Equal(expected.UtcDateTime, envelope.SavedAtUtc.UtcDateTime);

        // 读出值再次序列化后，文件字面量表示的仍是同一时刻、同一偏移（无漂移）。
        var reserialized = JsonSerializer.Serialize(envelope with { SaveGame = _save }, GameJson.Default);
        using var document = JsonDocument.Parse(reserialized);
        var again = DateTimeOffset.Parse(document.RootElement.GetProperty("SavedAtUtc").GetString()!, CultureInfo.InvariantCulture);
        Assert.Equal(expected, again);
        Assert.Equal(expected.Offset, again.Offset);
    }

    [Fact]
    public void H3_StoreWrittenSavedAtUtc_IsAlwaysUtcOffsetZero()
    {
        var store = CreateStore();

        store.SaveCurrentSession(1);

        Assert.True(store.TryLoad(1, out var envelope, out _));
        Assert.Equal(TimeSpan.Zero, envelope!.SavedAtUtc.Offset);
        using var document = JsonDocument.Parse(File.ReadAllText(SlotPath));
        var literal = document.RootElement.GetProperty("SavedAtUtc").GetString()!;
        Assert.True(
            literal.EndsWith("Z", StringComparison.Ordinal) || literal.EndsWith("+00:00", StringComparison.Ordinal),
            $"SavedAtUtc literal '{literal}' must carry a zero offset.");
        Assert.Equal(TimeSpan.Zero, DateTimeOffset.Parse(literal, CultureInfo.InvariantCulture).Offset);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
