using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

namespace Game.Tests.Persistence;

/// <summary>
/// F 组：<see cref="LocalOnlineSettingsStore"/> 与 <see cref="OnlineSettingsRecord.Normalize"/>（P0，联网配置）。
/// 超时七点边界、BaseUrl 归一化、secret 归一化、AutoSubmit 默认、往返、缺失/版本/损坏、日志脱敏。
/// </summary>
public sealed class LocalOnlineSettingsStoreTests : IDisposable
{
    private const string Secret = "s3cr3t-signing-key-DO-NOT-LOG";
    private const string QueryToken = "query-token-DO-NOT-LOG";
    private const string DefaultBaseUrl = "http://127.0.0.1:8080";

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();

    private static OnlineSettingsRecord Record(
        int timeoutMilliseconds = 3000,
        string baseUrl = "http://127.0.0.1:8080",
        string? secret = "",
        bool? autoSubmit = null) =>
        new(
            OnlineSettingsRecord.CurrentVersion,
            Enabled: true,
            BaseUrl: baseUrl,
            TimeoutMilliseconds: timeoutMilliseconds,
            FallbackOffline: false,
            BattleReportSigningSecret: secret ?? "",
            AutoSubmitBattleReports: autoSubmit);

    private LocalOnlineSettingsStore CreateStore(IDiagnosticLogger? logger = null, string? logicalPath = null) =>
        new(new FileSystemUserDirectory(_root), logger, logicalPath);

    private string DefaultPath => Path.Combine(_root, "online-settings.json");

    private void WriteRaw(string content) => File.WriteAllText(DefaultPath, content);

    [Theory]
    [InlineData(499, 500)]
    [InlineData(500, 500)]
    [InlineData(501, 501)]
    [InlineData(29_999, 29_999)]
    [InlineData(30_000, 30_000)]
    [InlineData(30_001, 30_000)]
    [InlineData(int.MinValue, 500)]
    [InlineData(int.MaxValue, 30_000)]
    [InlineData(0, 500)]
    [InlineData(-1, 500)]
    public void F1_TimeoutBoundary_ClampedToInclusiveRange(int input, int expected)
    {
        Assert.Equal(expected, Record(timeoutMilliseconds: input).Normalize().TimeoutMilliseconds);
    }

    [Theory]
    [InlineData("http://api.example.com", "http://api.example.com")]
    [InlineData("http://api.example.com/", "http://api.example.com")]
    [InlineData("http://api.example.com///", "http://api.example.com")]
    [InlineData("  http://api.example.com/  ", "http://api.example.com")]
    [InlineData("\thttp://api.example.com/v1/\r\n", "http://api.example.com/v1")]
    [InlineData("", DefaultBaseUrl)]
    [InlineData("   ", DefaultBaseUrl)]
    [InlineData(null, DefaultBaseUrl)]
    public void F2_BaseUrl_TrimsWhitespaceAndTrailingSlashes_BlankFallsBackToDefault(string? input, string expected)
    {
        Assert.Equal(expected, Record(baseUrl: input!).Normalize().BaseUrl);
        Assert.Equal(DefaultBaseUrl, OnlineSettingsRecord.Default.BaseUrl);
    }

    [Theory]
    [InlineData("  abc123  ", "abc123")]
    [InlineData("\tabc123\r\n", "abc123")]
    [InlineData("abc123", "abc123")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void F3_Secret_IsTrimmed_NullBecomesEmpty(string? input, string expected)
    {
        var normalized = Record(secret: input).Normalize();

        Assert.Equal(expected, normalized.BattleReportSigningSecret);
        Assert.NotNull(normalized.BattleReportSigningSecret);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void F4_AutoSubmitBattleReports_NullDefaultsToTrue_FalseIsPreserved(bool? input, bool expected)
    {
        var store = CreateStore();
        var normalized = Record(autoSubmit: input).Normalize();

        Assert.Equal(expected, normalized.IsAutoSubmitBattleReportsEnabled);
        Assert.Equal(expected, normalized.AutoSubmitBattleReports);

        store.Save(Record(secret: "k", autoSubmit: input));
        Assert.True(store.TryLoad(out var loaded));
        Assert.Equal(expected, loaded!.IsAutoSubmitBattleReportsEnabled);
        Assert.Equal(expected, loaded.AutoSubmitBattleReports);
        using var document = JsonDocument.Parse(File.ReadAllText(DefaultPath));
        Assert.Equal(expected, document.RootElement.GetProperty("AutoSubmitBattleReports").GetBoolean());
    }

    [Fact]
    public void F5_RoundTrip_PersistsNormalizedValues()
    {
        var store = CreateStore();
        var dirty = Record(
            timeoutMilliseconds: 10_000_000,
            baseUrl: "  https://api.example.com/api///  ",
            secret: "  top-secret  ",
            autoSubmit: false);

        var path = store.Save(dirty);

        Assert.Equal(DefaultPath, path);
        Assert.True(store.TryLoad(out var loaded));
        Assert.NotNull(loaded);
        Assert.Equal(OnlineSettingsRecord.CurrentVersion, loaded.Version);
        Assert.Equal(30_000, loaded.TimeoutMilliseconds);
        Assert.Equal("https://api.example.com/api", loaded.BaseUrl);
        Assert.Equal("top-secret", loaded.BattleReportSigningSecret);
        Assert.False(loaded.IsAutoSubmitBattleReportsEnabled);
        Assert.True(loaded.Enabled);
        Assert.False(loaded.FallbackOffline);
        Assert.Equal(dirty.Normalize(), loaded);
        Assert.Equal(loaded, store.LoadOrDefault());
    }

    [Fact]
    public void F5_LoadNormalizesUnclampedFileContent()
    {
        // 文件被外部改写为越界值（版本仍合法）：读出时必须再次归一化。
        WriteRaw(JsonSerializer.Serialize(Record(timeoutMilliseconds: 5, baseUrl: "http://x//"), GameJson.Default));
        var store = CreateStore();

        Assert.True(store.TryLoad(out var loaded));

        Assert.NotNull(loaded);
        Assert.Equal(500, loaded.TimeoutMilliseconds);
        Assert.Equal("http://x", loaded.BaseUrl);
    }

    [Fact]
    public void F6_MissingFile_TryLoadFalse_LoadOrDefaultGivesDefault()
    {
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(OnlineSettingsRecord.Default, store.LoadOrDefault());
        Assert.Equal(OnlineSettingsRecord.CurrentVersion, store.LoadOrDefault().Version);
        Assert.Equal(string.Empty, store.LoadOrDefault().BattleReportSigningSecret);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(OnlineSettingsRecord.CurrentVersion + 1)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void F7_VersionMismatch_ReturnsFalse(int version)
    {
        WriteRaw(JsonSerializer.Serialize(Record() with { Version = version }, GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(OnlineSettingsRecord.Default, store.LoadOrDefault());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{\"Version\":1,\"TimeoutMilliseconds\":\"fast\"}")]
    [InlineData("{\"Version\":\"1\",\"BaseUrl\":\"http://x\"}")]
    public void F8_CorruptedSettings_ReturnsFalse(string content)
    {
        WriteRaw(content);
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(OnlineSettingsRecord.Default, store.LoadOrDefault());
    }

    [Fact]
    public void F9_LogsNeverContainSecretOrBaseUrlQuery()
    {
        var logger = new CapturingLogger();
        var store = CreateStore(logger);
        var settings = Record(
            baseUrl: $"https://api.example.com/v1?api_key={QueryToken}&mode=live#frag",
            secret: Secret,
            autoSubmit: false);
        store.Save(settings);

        // 成功读取 + 损坏读取 + 版本不匹配读取三条日志路径全部走一遍。
        Assert.True(store.TryLoad(out _));
        WriteRaw("{\"BattleReportSigningSecret\":\"" + Secret + "\", broken");
        Assert.False(store.TryLoad(out _));
        WriteRaw(JsonSerializer.Serialize(settings with { Version = 99 }, GameJson.Default));
        Assert.False(store.TryLoad(out _));

        var messages = logger.Messages;
        Assert.True(messages.Count >= 4, $"expected logs from save/load paths but got {messages.Count}.");
        Assert.DoesNotContain(messages, static message => message.Contains(Secret, StringComparison.Ordinal));
        Assert.DoesNotContain(messages, static message => message.Contains(QueryToken, StringComparison.Ordinal));
        Assert.DoesNotContain(messages, static message => message.Contains("api_key=", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, static message => message.Contains("mode=live", StringComparison.Ordinal));
        Assert.DoesNotContain(messages, static message => message.Contains("BattleReportSigningSecret", StringComparison.Ordinal));
    }

    [Fact]
    public void F9_DefaultLogger_DoesNotThrowWhenLoggerIsOmitted()
    {
        var store = new LocalOnlineSettingsStore(new FileSystemUserDirectory(_root), logicalPath: "cfg/online.json");

        Assert.Equal(Path.Combine(_root, "cfg", "online.json"), store.Save(Record()));
        Assert.True(store.TryLoad(out var loaded));
        Assert.Equal(Record().Normalize(), loaded);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
