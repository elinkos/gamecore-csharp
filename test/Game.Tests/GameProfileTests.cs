using System.Text.Json;
using System.Reflection;
using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class GameProfileTests
{
    [Fact]
    public void GameProfileRecord_RoundTripsAchievementsAndStats()
    {
        var profile = new GameProfile();
        profile.UnlockAchievement("first_blood");
        profile.UnlockAchievement("jianghu_veteran");
        profile.AddDeaths(2);
        profile.AddKills(5);
        profile.Titles.UnlockTitle("jianghu_master");
        profile.Titles.EquipTitle("jianghu_master");
        profile.Titles.TotalAchievementPoints = 120;

        var record = GameProfileRecord.Create(profile);
        var json = JsonSerializer.Serialize(record, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<GameProfileRecord>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        Assert.Equal(GameProfileRecord.CurrentVersion, record.Version);
        Assert.Contains("\"UnlockedAchievementIds\"", json, StringComparison.Ordinal);
        Assert.Contains("\"DeathCount\":2", json, StringComparison.Ordinal);
        Assert.Contains("\"KillCount\":5", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"Profile\":{", json, StringComparison.Ordinal);

        var restored = roundTripped!.Restore();
        Assert.True(restored.IsAchievementUnlocked("first_blood"));
        Assert.True(restored.IsAchievementUnlocked("jianghu_veteran"));
        Assert.Equal(2, restored.DeathCount);
        Assert.Equal(5, restored.KillCount);
        Assert.Contains("jianghu_master", restored.Titles.UnlockedTitleIds);
        Assert.Equal("jianghu_master", restored.Titles.EquippedTitleId);
        Assert.Equal(120, restored.Titles.TotalAchievementPoints);
    }

    [Fact]
    public void ProfileService_UnlockAchievementAndAccumulateStats_PublishesEvents()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var publishedEvents = CollectPublishedEvents(session);

        var firstUnlock = session.ProfileService.UnlockAchievement("first_blood");
        var secondUnlock = session.ProfileService.UnlockAchievement("first_blood");
        session.ProfileService.AddDeaths(2);
        session.ProfileService.AddKills(3);

        Assert.True(firstUnlock);
        Assert.False(secondUnlock);
        Assert.True(session.Profile.IsAchievementUnlocked("first_blood"));
        Assert.Equal(2, session.Profile.DeathCount);
        Assert.Equal(3, session.Profile.KillCount);
        Assert.Single(publishedEvents.OfType<AchievementUnlockedEvent>());
        Assert.Equal(3, publishedEvents.OfType<ProfileChangedEvent>().Count());
    }

    [Fact]
    public void ProfileService_LoadProfile_ReplacesProfileAndPublishesLoadedEvent()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var publishedEvents = CollectPublishedEvents(session);
        var sourceProfile = new GameProfile();
        sourceProfile.UnlockAchievement("jianghu_veteran");
        sourceProfile.AddDeaths(4);
        sourceProfile.AddKills(9);
        var record = GameProfileRecord.Create(sourceProfile);

        session.ProfileService.LoadProfile(record);

        Assert.True(session.Profile.IsAchievementUnlocked("jianghu_veteran"));
        Assert.Equal(4, session.Profile.DeathCount);
        Assert.Equal(9, session.Profile.KillCount);
        Assert.Single(publishedEvents.OfType<ProfileLoadedEvent>());
        Assert.Empty(publishedEvents.OfType<ProfileChangedEvent>());
    }

    [Fact]
    public void ProfileOwnershipAudit_ClassifiesEveryPublicProfileMember()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());

        var report = session.ProfileOwnershipAuditService.BuildReport();

        var profileMembers = typeof(GameProfile)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Select(static property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var auditedMembers = report.Entries
            .Select(static entry => entry.MemberName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(profileMembers, auditedMembers);
        Assert.Equal(4, report.EntryCount);
        Assert.Equal(4, report.GlobalMetaCount);
        Assert.Equal(0, report.SaveSlotRunStateCount);
        Assert.Equal(0, report.MoveToGameStateCount);
        Assert.Equal(0, report.RemoveShadowStateCount);
        Assert.Contains(report.Entries, entry =>
            entry.MemberName == nameof(GameProfile.UnlockedAchievementIds) &&
            entry.TargetOwner == ProfileStateOwnershipTargets.GlobalMeta &&
            entry.RecommendedAction == ProfileStateOwnershipActions.KeepInProfile);
    }

    [Fact]
    public void ProfileOwnershipAudit_HasNoRunStateOrShadowMembers()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());

        var report = session.ProfileOwnershipAuditService.BuildReport();

        Assert.Equal(0, report.SaveSlotRunStateCount);
        Assert.Equal(0, report.MoveToGameStateCount);
        Assert.Equal(0, report.RemoveShadowStateCount);
    }

    [Fact]
    public void FrameworkReadiness_ProfileOwnershipAuditHasNoMigrationWarning()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());

        var report = session.GameFrameworkReadinessService.Scan();

        Assert.Contains(report.Checks, check =>
            check.Id == "profile.ownership_audit" &&
            check.Passed);
        Assert.DoesNotContain(report.Issues, issue =>
            issue.Code == "profile_state_ownership_migration_pending");
    }

    private static List<object> CollectPublishedEvents(GameSession session)
    {
        var publishedEvents = new List<object>();
        session.Events.SubscribeAll(publishedEvents.Add);
        return publishedEvents;
    }
}
