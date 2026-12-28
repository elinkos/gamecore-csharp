using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>G 组：<see cref="LocalOnlineIdentityStore"/>（P0，身份稳定性）——新建落盘、跨实例恢复同一 GuestId、非法/版本/损坏回落新建、Touch 时间、空参数。</summary>
public sealed class LocalOnlineIdentityStoreTests : IDisposable
{
    private static readonly DateTimeOffset FirstLaunch = new(2026, 12, 1, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SecondLaunch = new(2026, 12, 2, 1, 0, 0, TimeSpan.Zero);

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly CapturingLogger _logger = new();

    private string DefaultPath => Path.Combine(_root, "online-identity.json");

    private LocalOnlineIdentityStore CreateStore(string? logicalPath = null) =>
        new(new FileSystemUserDirectory(_root), _logger, logicalPath);

    private void WriteRaw(string content) => File.WriteAllText(DefaultPath, content);

    [Fact]
    public void G1_MissingFile_LoadOrCreateCreatesIdentityAndPersistsIt()
    {
        var store = CreateStore();

        var identity = store.LoadOrCreate(FirstLaunch);

        Assert.True(OnlineIdentityState.IsValidGuestId(identity.GuestId));
        Assert.StartsWith(OnlineIdentityState.GuestIdPrefix, identity.GuestId, StringComparison.Ordinal);
        Assert.Equal(FirstLaunch, identity.CreatedAtUtc);
        Assert.Equal(FirstLaunch, identity.LastSeenAtUtc);
        Assert.True(File.Exists(DefaultPath));
        Assert.True(store.TryLoad(out var persisted));
        Assert.Equal(OnlineIdentityRecord.CurrentVersion, persisted!.Version);
        Assert.Equal(identity.GuestId, persisted.GuestId);
        Assert.Equal(FirstLaunch, persisted.CreatedAtUtc);
        Assert.Equal(FirstLaunch, persisted.LastSeenAtUtc);
        Assert.Equal(JsonSerializer.Serialize(OnlineIdentityRecord.Create(identity), GameJson.Default), File.ReadAllText(DefaultPath));
    }

    [Fact]
    public void G2_SecondInstanceLoadOrCreate_RestoresSameGuestIdAndKeepsCreatedAt()
    {
        var first = CreateStore().LoadOrCreate(FirstLaunch);
        // 模拟重启：全新 store 实例、全新目录对象。
        var restarted = new LocalOnlineIdentityStore(new FileSystemUserDirectory(_root), NullDiagnosticLogger.Instance);

        var second = restarted.LoadOrCreate(SecondLaunch);

        Assert.Equal(first.GuestId, second.GuestId);
        Assert.Equal(first.CreatedAtUtc, second.CreatedAtUtc);
        Assert.Equal(SecondLaunch, second.LastSeenAtUtc);
        Assert.True(restarted.TryLoad(out var persisted));
        Assert.Equal(first.GuestId, persisted!.GuestId);
        Assert.Equal(SecondLaunch, persisted.LastSeenAtUtc);
    }

    [Theory]
    [InlineData("not-a-guest-id")]
    [InlineData("guest_short")]
    [InlineData("guest_123456789")]
    [InlineData("guest_" + "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("guest_validlengthbutinvalid!chars1234567890")]
    [InlineData("")]
    public void G3_InvalidGuestIdInFile_LoadOrCreateReplacesWithNewIdentityAndOverwrites(string guestId)
    {
        WriteRaw(JsonSerializer.Serialize(new OnlineIdentityRecord(OnlineIdentityRecord.CurrentVersion, guestId, FirstLaunch, FirstLaunch), GameJson.Default));
        var store = CreateStore();

        var identity = store.LoadOrCreate(SecondLaunch);

        Assert.NotEqual(guestId, identity.GuestId);
        Assert.True(OnlineIdentityState.IsValidGuestId(identity.GuestId));
        Assert.Equal(SecondLaunch, identity.CreatedAtUtc);
        Assert.True(store.TryLoad(out var persisted));
        Assert.Equal(identity.GuestId, persisted!.GuestId);
    }

    [Theory]
    [InlineData("guest_1234567890", true)]            // 16 字符：最小合法长度
    [InlineData("guest_" + "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", true)]   // 80 字符：最大合法长度
    [InlineData("guest_12345678", false)]            // 14 字符：过短
    [InlineData("guest_" + "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]  // 81 字符：过长
    [InlineData("Guest_1234567890", false)]           // 前缀大小写敏感
    public void G3b_GuestIdLengthAndPrefixBoundaries_AreEnforcedOnLoad(string guestId, bool expectedValid)
    {
        WriteRaw(JsonSerializer.Serialize(new OnlineIdentityRecord(OnlineIdentityRecord.CurrentVersion, guestId, FirstLaunch, FirstLaunch), GameJson.Default));
        var store = CreateStore();

        Assert.Equal(expectedValid, OnlineIdentityState.IsValidGuestId(guestId));
        Assert.Equal(expectedValid, store.TryLoad(out var identity));
        if (expectedValid)
        {
            Assert.NotNull(identity);
            Assert.Equal(guestId, identity.GuestId);
        }
        else
        {
            Assert.Null(identity);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(OnlineIdentityRecord.CurrentVersion + 1)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void G4_VersionMismatch_TryLoadFalse_LoadOrCreateCreatesNew(int version)
    {
        WriteRaw(JsonSerializer.Serialize(new OnlineIdentityRecord(version, "guest_0123456789abcdef0123456789abcdef", FirstLaunch, FirstLaunch), GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(out var identity));
        Assert.Null(identity);

        var created = store.LoadOrCreate(SecondLaunch);
        Assert.NotEqual("guest_0123456789abcdef0123456789abcdef", created.GuestId);
        Assert.Equal(SecondLaunch, created.CreatedAtUtc);
        Assert.True(store.TryLoad(out var persisted));
        Assert.Equal(OnlineIdentityRecord.CurrentVersion, persisted!.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{\"Version\":1,\"GuestId\":\"guest_0123456789abcdef0123456789abcdef\",\"CreatedAtUtc\":\"oops\"}")]
    [InlineData("{\"Version\":\"1\",\"GuestId\":\"guest_0123456789abcdef0123456789abcdef\"}")]
    public void G5_CorruptedFile_LoadOrCreateCreatesNewIdentity(string content)
    {
        WriteRaw(content);
        var store = CreateStore();

        Assert.False(store.TryLoad(out var identity));
        Assert.Null(identity);

        var created = store.LoadOrCreate(SecondLaunch);
        Assert.True(OnlineIdentityState.IsValidGuestId(created.GuestId));
        Assert.Equal(SecondLaunch, created.CreatedAtUtc);
        Assert.True(store.TryLoad(out var persisted));
        Assert.Equal(created.GuestId, persisted!.GuestId);
    }

    [Fact]
    public void G6_Touch_UsesProvidedNowUtcForLastSeen()
    {
        var store = CreateStore();
        var created = store.LoadOrCreate(FirstLaunch);
        var later = FirstLaunch.AddHours(3).AddMinutes(30);

        var restored = store.LoadOrCreate(later);

        Assert.Equal(created.GuestId, restored.GuestId);
        Assert.Equal(FirstLaunch, restored.CreatedAtUtc);
        Assert.Equal(later, restored.LastSeenAtUtc);
        restored.Touch(later.AddMinutes(1));
        Assert.Equal(later.AddMinutes(1), restored.LastSeenAtUtc);
    }

    [Fact]
    public void G6_RestoreWithDefaultTimestamps_SubstitutesNowUtc()
    {
        var store = CreateStore();
        Assert.False(store.TryLoad(out _));
        store.Save(new OnlineIdentityRecord(OnlineIdentityRecord.CurrentVersion, "guest_0123456789abcdef0123456789abcdef", default, default));

        var identity = store.LoadOrCreate(SecondLaunch);

        Assert.Equal("guest_0123456789abcdef0123456789abcdef", identity.GuestId);
        Assert.Equal(SecondLaunch, identity.CreatedAtUtc);
        Assert.Equal(SecondLaunch, identity.LastSeenAtUtc);
    }

    [Fact]
    public void G7_SaveNull_ThrowsArgumentNullException()
    {
        var store = CreateStore();

        Assert.Throws<ArgumentNullException>(() => store.Save(null!));
        Assert.False(File.Exists(DefaultPath));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Fact]
    public void G8_CustomLogicalPath_AndLogsNeverContainGuestId()
    {
        var store = CreateStore(logicalPath: "  identity/guest.json  ");

        var path = store.Save(OnlineIdentityRecord.Create(store.LoadOrCreate(FirstLaunch)));

        Assert.Equal(Path.Combine(_root, "identity", "guest.json"), path);
        Assert.True(store.TryLoad(out _));
        Assert.Contains(_logger.Messages, static message => message.StartsWith("Saved online identity", StringComparison.Ordinal));
        Assert.DoesNotContain(_logger.Messages, static message => message.Contains("guest_", StringComparison.Ordinal));
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
