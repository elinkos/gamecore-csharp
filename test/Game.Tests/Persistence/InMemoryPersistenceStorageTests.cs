using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Infrastructure.Online;
using Game.Infrastructure.Persistence;

using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.Persistence;

public sealed class InMemoryPersistenceStorageTests
{
    [Fact]
    public void AllLocalStores_OperateWithoutDiskIo_ViaInMemoryPersistenceStorage()
    {
        var storage = new InMemoryPersistenceStorage();
        var session = PersistenceTestSupport.CreateSession(500, 3);
        session.State.Extensions.SetRaw("custom.relics", "{\"unlocked\":[\"jade_seal\"]}");
        var fixedNow = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        var saveStore = LocalSaveStore.FromStorage(
            storage,
            () => session.SaveGameService.CreateSave(),
            NullDiagnosticLogger.Instance,
            new FixedTestClock(fixedNow));
        var profileStore = LocalProfileStore.FromStorage(
            storage,
            () => session.ProfileService.CreateProfileRecord());
        var settingsStore = LocalUserSettingsStore.FromStorage(storage);
        var onlineSettingsStore = LocalOnlineSettingsStore.FromStorage(storage);
        var onlineIdentityStore = LocalOnlineIdentityStore.FromStorage(storage);

        saveStore.SaveCurrentSession(1);
        saveStore.SaveCurrentSessionToAutoSave();
        profileStore.SaveCurrentProfile();
        settingsStore.Save(new UserSettingsRecord(UserSettingsRecord.CurrentVersion, false, true, true, true, 3, false, true));
        onlineSettingsStore.Save(new OnlineSettingsRecord(OnlineSettingsRecord.CurrentVersion, true, "https://example.test/", 2000, true));
        var identity = onlineIdentityStore.LoadOrCreate(fixedNow);

        Assert.True(saveStore.HasSave(1));
        Assert.True(saveStore.TryLoad(1, out var envelope, out var reason));
        Assert.Equal(LocalSaveReadFailureReason.None, reason);
        Assert.Equal("{\"unlocked\":[\"jade_seal\"]}", envelope!.SaveGame.ExtensionStates!.Entries["custom.relics"]);
        Assert.Equal(2, saveStore.GetSlotSummaries()[0].PartyMemberCount);
        Assert.True(saveStore.DeleteSave(1));
        Assert.False(saveStore.HasSave(1));

        Assert.True(profileStore.HasProfile());
        Assert.True(profileStore.TryLoad(out _));
        Assert.True(settingsStore.TryLoad(out var loadedSettings));
        Assert.Equal(3, loadedSettings!.BattleSpeedMultiplier);
        Assert.True(onlineSettingsStore.TryLoad(out var loadedOnline));
        Assert.Equal("https://example.test", loadedOnline!.BaseUrl);
        Assert.True(onlineIdentityStore.TryLoad(out var loadedIdentity));
        Assert.Equal(identity.GuestId, loadedIdentity!.GuestId);
    }

    [Theory]
    [InlineData("../escape.json")]
    [InlineData("/absolute/save.json")]
    [InlineData("C:drive-relative.json")]
    [InlineData(".")]
    [InlineData("   ")]
    public void InMemoryPersistenceStorage_RejectsEscapingAndInvalidLogicalPaths(string logicalPath)
    {
        var storage = new InMemoryPersistenceStorage();
        Assert.Throws<ArgumentException>(() => storage.DescribeLocation(logicalPath));
    }

    [Fact]
    public void HttpOnlineServiceOptions_Normalize_PreservesAndTrimsCustomHeaderNames()
    {
        var options = new HttpOnlineServiceOptions(
            Enabled: true,
            BaseUrl: "https://api.example.test/",
            TimeoutMilliseconds: 3000,
            FallbackOffline: true,
            BattleReportSigningSecret: " secret ")
        {
            GuestIdHeader = "  X-Custom-Guest ",
            BattleReportSignatureHeader = " X-Custom-Sig ",
            BattleReportSignatureTimestampHeader = " ",
        }.Normalize();

        Assert.Equal("X-Custom-Guest", options.GuestIdHeader);
        Assert.Equal("X-Custom-Sig", options.BattleReportSignatureHeader);
        Assert.Equal(HttpOnlineServiceOptions.DefaultBattleReportSignatureTimestampHeader, options.BattleReportSignatureTimestampHeader);
    }

    private sealed class FixedTestClock(DateTimeOffset utcNow) : Game.Foundation.Abstractions.IClock
    {
        public DateTimeOffset UtcNow { get; } = utcNow;
    }
}
