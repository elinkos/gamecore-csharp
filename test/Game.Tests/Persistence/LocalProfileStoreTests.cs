using System.Text.Json;
using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>D 组：<see cref="LocalProfileStore"/>（P1）——往返、缺失、版本边界、损坏、自定义路径、空路径回落、空工厂。</summary>
public sealed class LocalProfileStoreTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();
    private readonly GameProfileRecord _record;

    public LocalProfileStoreTests()
    {
        var session = PersistenceTestSupport.CreateSession(10, 1);
        session.Profile.UnlockAchievement("first_blood");
        session.Profile.AddDeaths(2);
        session.Profile.AddKills(9);
        session.Profile.Titles.UnlockTitle("jianghu_master");
        session.Profile.Titles.EquipTitle("jianghu_master");
        _record = session.ProfileService.CreateProfileRecord();
    }

    private LocalProfileStore CreateStore(Func<GameProfileRecord>? create = null, string? logicalPath = null) =>
        new(new FileSystemUserDirectory(_root), create ?? (() => _record), NullDiagnosticLogger.Instance, logicalPath);

    private string DefaultPath => Path.Combine(_root, "saves", "profile.json");

    private void WriteRaw(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DefaultPath)!);
        File.WriteAllText(DefaultPath, content);
    }

    [Fact]
    public void D1_RoundTrip_PreservesEveryField()
    {
        var store = CreateStore();

        var path = store.SaveCurrentProfile();

        Assert.Equal(DefaultPath, path);
        Assert.True(store.HasProfile());
        Assert.True(store.TryLoad(out var loaded));
        Assert.NotNull(loaded);
        Assert.Equal(JsonSerializer.Serialize(_record, GameJson.Default), JsonSerializer.Serialize(loaded, GameJson.Default));
        Assert.Equal(GameProfileRecord.CurrentVersion, loaded.Version);
        Assert.Equal(_record.UnlockedAchievementIds, loaded.UnlockedAchievementIds);
        Assert.Equal(2, loaded.DeathCount);
        Assert.Equal(9, loaded.KillCount);
        Assert.Equal("jianghu_master", loaded.EquippedTitleId);
    }

    [Fact]
    public void D2_MissingFile_TryLoadFalse_LoadOrEmptyGivesEmptyProfile()
    {
        var store = CreateStore();

        Assert.False(store.HasProfile());
        Assert.False(store.TryLoad(out var profile));
        Assert.Null(profile);

        var empty = store.LoadOrEmpty();

        Assert.Equal(GameProfileRecord.CurrentVersion, empty.Version);
        Assert.Empty(empty.UnlockedAchievementIds ?? []);
        Assert.Equal(0, empty.DeathCount);
        Assert.Equal(0, empty.KillCount);
        Assert.NotNull(empty.Restore());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void D3_ProfileVersionBelowSupportedRange_ReturnsFalse(int version)
    {
        WriteRaw(JsonSerializer.Serialize(_record with { Version = version }, GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(out var profile));

        Assert.Null(profile);
        Assert.Equal(GameProfileRecord.CurrentVersion, store.LoadOrEmpty().Version);
        Assert.Empty(store.LoadOrEmpty().UnlockedAchievementIds ?? []);
    }

    [Theory]
    [InlineData(GameProfileRecord.CurrentVersion + 1)]
    [InlineData(int.MaxValue)]
    public void D4_ProfileVersionAboveCurrent_ReturnsFalse(int version)
    {
        WriteRaw(JsonSerializer.Serialize(_record with { Version = version }, GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(out var profile));
        Assert.Null(profile);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(GameProfileRecord.CurrentVersion)]
    public void D4_ProfileVersionAtSupportedBounds_Loads(int version)
    {
        // 存储接受 2..CurrentVersion（版本判定在 LocalProfileStore.TryLoad）。
        WriteRaw(JsonSerializer.Serialize(_record with { Version = version }, GameJson.Default));
        var store = CreateStore();

        Assert.True(store.TryLoad(out var profile));

        Assert.NotNull(profile);
        Assert.Equal(version, profile.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"Version\":\"five\"}")]
    public void D5_CorruptedProfile_ReturnsFalse(string content)
    {
        WriteRaw(content);
        var store = CreateStore();

        Assert.True(store.HasProfile());
        Assert.False(store.TryLoad(out var profile));
        Assert.Null(profile);
        Assert.Equal(GameProfileRecord.CurrentVersion, store.LoadOrEmpty().Version);
    }

    [Fact]
    public void D6_CustomLogicalPath_IsUsedInsteadOfDefault()
    {
        var store = CreateStore(logicalPath: "  profiles/alt-profile.json  ");
        Directory.CreateDirectory(Path.Combine(_root, "saves"));
        File.WriteAllText(DefaultPath, "garbage");

        var path = store.SaveCurrentProfile();

        Assert.Equal(Path.Combine(_root, "profiles", "alt-profile.json"), path);
        Assert.True(File.Exists(path));
        Assert.Equal("garbage", File.ReadAllText(DefaultPath));
        Assert.True(store.TryLoad(out _));
        Assert.Equal(GameProfileRecord.CurrentVersion, store.LoadOrEmpty().Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \t")]
    public void D7_BlankLogicalPath_FallsBackToDefaultPath(string? logicalPath)
    {
        var store = CreateStore(logicalPath: logicalPath);

        var path = store.SaveCurrentProfile();

        Assert.Equal(DefaultPath, path);
        Assert.Equal(LocalProfileStore.DefaultProfilePath, "saves/profile.json");
    }

    [Fact]
    public void D8_NullCreateProfileRecord_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new LocalProfileStore(
            new FileSystemUserDirectory(_root),
            null!,
            NullDiagnosticLogger.Instance));
    }

    [Fact]
    public void D8_NullUserDirectory_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new LocalProfileStore(
            null!,
            () => _record,
            NullDiagnosticLogger.Instance));
    }

    [Fact]
    public async Task D9_ConcurrentAtomicWritesAndReads_NeverFailTransiently()
    {
        var writer = CreateStore();
        writer.SaveCurrentProfile();

        using var cts = new CancellationTokenSource();
        var readFailures = 0;
        var reads = 0;
        var readerTask = Task.Run(() =>
        {
            var reader = CreateStore();
            while (!cts.IsCancellationRequested)
            {
                Interlocked.Increment(ref reads);
                if (!reader.TryLoad(out var loaded) || loaded is null)
                {
                    Interlocked.Increment(ref readFailures);
                }
            }
        });

        try
        {
            for (var index = 0; index < 80; index++)
            {
                writer.SaveCurrentProfile();
            }
        }
        finally
        {
            cts.Cancel();
        }

        await readerTask;

        Assert.True(reads > 0);
        Assert.Equal(0, readFailures);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
