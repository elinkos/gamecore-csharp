using System.Diagnostics;
using System.Text.Json;
using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

/// <summary>I 组：Unicode 与规模（P1/P2）——特殊字符队长名往返、特殊字符根目录、性能冒烟。</summary>
public sealed class LocalPersistenceUnicodeAndScaleTests : IDisposable
{
    /// <summary>中文 + emoji（代理对）+ 数学字母代理对 + 引号 + 反斜杠 + 换行 + 制表。</summary>
    public const string HostileLeaderName = "李逍遥 😀 𝔘𝔫𝔦\"引号\"\\反斜杠\n换行\t制表&apos; &nbsp; </script>";

    private readonly string _root = PersistenceTestSupport.CreateTempRoot();

    [Fact]
    public void I1_LeaderNameWithUnicodeEmojiSurrogatesAndEscapes_RoundTripsUnchanged()
    {
        var session = PersistenceTestSupport.CreateSession(321, 5);
        var hero = session.State.Party.GetMember("hero");
        hero.Name = HostileLeaderName;
        var save = session.SaveGameService.CreateSave();
        Assert.Equal(HostileLeaderName, save.Characters.First().Name);
        var store = new LocalSaveStore(new FileSystemUserDirectory(_root), () => save, NullDiagnosticLogger.Instance);

        store.SaveCurrentSession(1);

        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());
        Assert.Equal(PersistenceTestSupport.SerializeSave(save), PersistenceTestSupport.SerializeSave(envelope!.SaveGame));
        Assert.Equal(HostileLeaderName, envelope.SaveGame.Characters.First().Name);
        Assert.Equal(HostileLeaderName, store.GetSlotSummary(1).LeaderName);
        store.SaveCurrentSessionToAutoSave();
        Assert.Equal(HostileLeaderName, store.GetAutoSaveSummary().LeaderName);
        Assert.True(store.TryLoadAutoSave(out var autoEnvelope, out _));
        Assert.Equal(HostileLeaderName, autoEnvelope!.SaveGame.Characters.First().Name);
        Assert.Equal(321, envelope.SaveGame.Currency.Silver);
    }

    [Fact]
    public void I2_RootDirectoryWithUnicodeSpaceHashAndAmpersand_AllStoresWork()
    {
        var hostileRoot = Path.Combine(_root, "照夜天涯 用户目录 #1 & co");
        var directory = new FileSystemUserDirectory(hostileRoot);
        var session = PersistenceTestSupport.CreateSession(777, 8);
        var save = session.SaveGameService.CreateSave();
        var profile = session.ProfileService.CreateProfileRecord();

        new LocalSaveStore(directory, () => save, NullDiagnosticLogger.Instance).SaveCurrentSession(2);
        new LocalSaveStore(directory, () => save, NullDiagnosticLogger.Instance).SaveCurrentSessionToAutoSave();
        new LocalProfileStore(directory, () => profile, NullDiagnosticLogger.Instance).SaveCurrentProfile();
        var settings = new UserSettingsRecord(UserSettingsRecord.CurrentVersion, false, false, true, true, 3, false, false);
        new LocalUserSettingsStore(directory, NullDiagnosticLogger.Instance).Save(settings);
        var onlineSettings = new OnlineSettingsRecord(OnlineSettingsRecord.CurrentVersion, true, "https://api.example.com/x/", 1_000, false, null);
        new LocalOnlineSettingsStore(directory).Save(onlineSettings);
        var identity = new LocalOnlineIdentityStore(directory).LoadOrCreate(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

        Assert.Equal(
            new[] { "autosave.json", "profile.json", "save-slot-2.json" },
            Directory.GetFiles(Path.Combine(hostileRoot, "saves")).Select(Path.GetFileName).OrderBy(static name => name, StringComparer.Ordinal).ToList());
        Assert.Equal(
            new[] { "online-identity.json", "online-settings.json", "settings.json" },
            Directory.GetFiles(hostileRoot).Select(Path.GetFileName).OrderBy(static name => name, StringComparer.Ordinal).ToList());

        var restartedSave = new LocalSaveStore(directory, () => save, NullDiagnosticLogger.Instance);
        Assert.True(restartedSave.TryLoad(2, out var slotEnvelope, out _));
        Assert.Equal(PersistenceTestSupport.SerializeSave(save), PersistenceTestSupport.SerializeSave(slotEnvelope!.SaveGame));
        Assert.True(restartedSave.TryLoadAutoSave(out _, out _));
        var restartedProfile = new LocalProfileStore(directory, () => profile, NullDiagnosticLogger.Instance);
        Assert.True(restartedProfile.TryLoad(out var loadedProfile));
        Assert.Equal(JsonSerializer.Serialize(profile, GameJson.Default), JsonSerializer.Serialize(loadedProfile, GameJson.Default));
        Assert.True(new LocalUserSettingsStore(directory, NullDiagnosticLogger.Instance).TryLoad(out var loadedSettings));
        Assert.Equal(settings, loadedSettings);
        Assert.True(new LocalOnlineSettingsStore(directory).TryLoad(out var loadedOnline));
        Assert.Equal("https://api.example.com/x", loadedOnline!.BaseUrl);
        Assert.True(new LocalOnlineIdentityStore(directory).TryLoad(out var loadedIdentity));
        Assert.Equal(identity.GuestId, loadedIdentity!.GuestId);
    }

    [Fact]
    public void I3_TypicalSaveAndLoad_UnderHalfSecond()
    {
        // 性能冒烟：只防数量级退化（阈值宽松 500ms）。先预热一轮排除 JIT/首 IO 影响。
        var store = new LocalSaveStore(new FileSystemUserDirectory(_root), PersistenceTestSupport.CreateTypicalSave, NullDiagnosticLogger.Instance);
        store.SaveCurrentSession(1);
        Assert.True(store.TryLoad(1, out _, out _));

        var stopwatch = Stopwatch.StartNew();
        store.SaveCurrentSession(1);
        Assert.True(store.TryLoad(1, out _, out _));
        stopwatch.Stop();

        Assert.True(
            stopwatch.ElapsedMilliseconds < 500,
            $"save + load took {stopwatch.ElapsedMilliseconds}ms (budget 500ms).");
        var save = PersistenceTestSupport.CreateTypicalSave();
        Assert.True(save.Characters.Count > 0 && save.Party.MemberIds.Count > 0, "typical save must not be empty.");
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
