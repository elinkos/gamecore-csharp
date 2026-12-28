using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>E 组：<see cref="LocalUserSettingsStore"/>（P1）——往返、缺失、版本边界、损坏、空参数、自定义路径。</summary>
public sealed class LocalUserSettingsStoreTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();

    private static UserSettingsRecord NonDefaultSettings { get; } = new(
        UserSettingsRecord.CurrentVersion,
        ShowBattleHp: false,
        AutoSave: false,
        AutoBattle: true,
        BattleSpeedUp: true,
        BattleSpeedMultiplier: 4,
        MusicEnabled: false,
        SfxEnabled: false);

    private LocalUserSettingsStore CreateStore(string? logicalPath = null) =>
        new(new FileSystemUserDirectory(_root), NullDiagnosticLogger.Instance, logicalPath);

    private string DefaultPath => Path.Combine(_root, "settings.json");

    private void WriteRaw(string content) => File.WriteAllText(DefaultPath, content);

    [Fact]
    public void E1_RoundTrip_PreservesEveryField()
    {
        var store = CreateStore();

        var path = store.Save(NonDefaultSettings);

        Assert.Equal(DefaultPath, path);
        Assert.True(store.TryLoad(out var loaded));
        Assert.NotNull(loaded);
        Assert.Equal(NonDefaultSettings, loaded);
        Assert.Equal(JsonSerializer.Serialize(NonDefaultSettings, GameJson.Default), JsonSerializer.Serialize(loaded, GameJson.Default));
        Assert.Equal(NonDefaultSettings, store.LoadOrDefault());
    }

    [Fact]
    public void E2_MissingFile_TryLoadFalse_LoadOrDefaultGivesDefault()
    {
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(UserSettingsRecord.Default, store.LoadOrDefault());
        Assert.Equal(UserSettingsRecord.CurrentVersion, store.LoadOrDefault().Version);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void E3_VersionMismatch_ReturnsFalse(int version)
    {
        WriteRaw(JsonSerializer.Serialize(NonDefaultSettings with { Version = version }, GameJson.Default));
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(UserSettingsRecord.Default, store.LoadOrDefault());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    [InlineData("{\"Version\":\"two\"}")]
    public void E4_CorruptedSettings_ReturnsFalse(string content)
    {
        WriteRaw(content);
        var store = CreateStore();

        Assert.False(store.TryLoad(out var settings));
        Assert.Null(settings);
        Assert.Equal(UserSettingsRecord.Default, store.LoadOrDefault());
    }

    [Fact]
    public void E5_SaveNull_ThrowsArgumentNullException()
    {
        var store = CreateStore();

        Assert.Throws<ArgumentNullException>(() => store.Save(null!));
        Assert.False(File.Exists(DefaultPath));
        Assert.Empty(PersistenceTestSupport.FindTempResidue(_root));
    }

    [Theory]
    [InlineData("  options/user-settings.json  ", "options/user-settings.json")]
    [InlineData(null, "settings.json")]
    [InlineData("", "settings.json")]
    [InlineData("   ", "settings.json")]
    public void E6_LogicalPath_CustomUsed_BlankFallsBackToDefault(string? logicalPath, string expectedRelative)
    {
        var store = CreateStore(logicalPath);

        var path = store.Save(NonDefaultSettings);

        Assert.Equal(Path.Combine(_root, expectedRelative.Replace('/', Path.DirectorySeparatorChar)), path);
        Assert.True(store.TryLoad(out var loaded));
        Assert.Equal(NonDefaultSettings, loaded);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
