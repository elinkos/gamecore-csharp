using System.Text.Json;
using Game.Application;
using Game.Core.Activity;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Xunit;

using Game.Foundation.Persistence;
using Game.Foundation.Serialization;

namespace Game.Tests;

/// <summary>
/// 存档 feature owner 与迁移链验收（roadmap Step 6）：
/// 不同 GameId 不能互载；迁移成功/失败/缺失内容均有结构化结果；
/// ActivityState 作为 owner 化垂直切片完成存档 round-trip。
/// </summary>
public sealed class SaveGameMigrationTests
{
    [Fact]
    public void SaveGame_CarriesGameIdOnCreate()
    {
        var saveGame = SaveGame.Create(new GameState());

        Assert.Equal(ContentPackageIdentity.Current.GameId, saveGame.GameId);
        Assert.Equal(SaveGame.CurrentVersion, saveGame.Version);
    }

    [Fact]
    public void RestoreState_RejectsSaveFromDifferentGame()
    {
        var saveGame = SaveGame.Create(new GameState()) with { GameId = "some_other_game" };

        var error = Assert.Throws<SaveMigrationException>(
            () => saveGame.RestoreState(TestContentFactory.CreateRepository()));

        Assert.Equal(SaveDiagnosticCodes.GameIdMismatch, error.Code);
        Assert.Contains("some_other_game", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoreState_RejectsSaveWithoutGameId()
    {
        // 旧序列化档没有 GameId 字段（反序列化后为 null）——开发期直接拒绝。
        var saveGame = SaveGame.Create(new GameState()) with { GameId = null };

        var error = Assert.Throws<SaveMigrationException>(
            () => saveGame.RestoreState(TestContentFactory.CreateRepository()));

        Assert.Equal(SaveDiagnosticCodes.GameIdMismatch, error.Code);
        Assert.Contains("<missing>", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoreState_AcceptsSaveFromCurrentGame()
    {
        var saveGame = SaveGame.Create(new GameState());

        var state = saveGame.RestoreState(TestContentFactory.CreateRepository());

        Assert.NotNull(state);
    }

    [Fact]
    public void MigrationChain_TryUpgrade_ReturnsSuccessForCurrentVersion()
    {
        var saveGame = SaveGame.Create(new GameState());

        var result = SaveMigrationChain.DevelopmentDefault.TryUpgrade(saveGame);

        Assert.Equal(SaveMigrationStatus.Success, result.Status);
        Assert.Equal(SaveGame.CurrentVersion, result.ToVersion);
        Assert.Equal("ok", result.Message);
    }

    [Fact]
    public void MigrationChain_TryUpgrade_ReturnsStructuredFailureForLegacyVersion()
    {
        var saveGame = SaveGame.Create(new GameState()) with { Version = SaveGame.CurrentVersion - 1 };

        var result = SaveMigrationChain.DevelopmentDefault.TryUpgrade(saveGame);

        Assert.Equal(SaveMigrationStatus.UnsupportedVersion, result.Status);
        Assert.Equal(SaveGame.CurrentVersion - 1, result.FromVersion);
        Assert.Equal(SaveGame.CurrentVersion, result.ToVersion);
        Assert.Contains("not supported during development", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MigrationChain_RunsRegisteredStepsInOrder()
    {
        // 接口就绪性：注册自定义步骤后，旧版本档沿链升级并可测试。
        var identityStep = new ReplaceGameIdMigration(fromVersion: SaveGame.CurrentVersion - 1);
        var chain = new SaveMigrationChain([identityStep]);
        var saveGame = SaveGame.Create(new GameState()) with
        {
            Version = SaveGame.CurrentVersion - 1,
            GameId = null,
        };

        var upgraded = chain.Upgrade(saveGame);

        Assert.Equal(SaveGame.CurrentVersion, upgraded.Version);
        Assert.Equal(ContentPackageIdentity.Current.GameId, upgraded.GameId);
        var result = chain.TryUpgrade(upgraded);
        Assert.Equal(SaveMigrationStatus.Success, result.Status);
    }

    [Fact]
    public void ActivityStateOwner_RestoreWithMissingRecord_ReturnsStructuredDefault()
    {
        var owner = new ActivityStateOwner();

        var restored = owner.Restore(null);

        Assert.NotNull(restored);
        Assert.Equal(0, restored.DailyActivityPoints);
        Assert.Empty(restored.Records);
    }

    [Fact]
    public void ActivityStateOwner_RoundTripsThroughSaveJson()
    {
        var owner = new ActivityStateOwner();
        var state = new ActivityState();
        state.Records["daily_spar"] = new ActivityRecord("daily_spar")
        {
            CompletionCount = 3,
            HasClaimed = true,
        };
        state.DailyActivityPoints = 40;
        state.ConsecutiveSignInDays = 5;

        var record = owner.Save(state);
        var roundTripped = JsonSerializer.Deserialize<ActivityStateRecord>(
            JsonSerializer.Serialize(record, GameJson.Default), GameJson.Default);
        var restored = owner.Restore(roundTripped);

        Assert.Equal(state.DailyActivityPoints, restored.DailyActivityPoints);
        Assert.Equal(state.ConsecutiveSignInDays, restored.ConsecutiveSignInDays);
        var recordEntry = Assert.Single(restored.Records);
        Assert.Equal("daily_spar", recordEntry.Key);
        Assert.Equal("daily_spar", recordEntry.Value.ActivityId);
        Assert.Equal(3, recordEntry.Value.CompletionCount);
        Assert.True(recordEntry.Value.HasClaimed);
    }

    [Fact]
    public void SaveGameService_RoundTripsActivityStateThroughFullPipeline()
    {
        var repository = TestContentFactory.CreateRepository();
        var sourceSession = new GameSession(new GameState(), repository);
        sourceSession.State.Activities.Records["daily_spar"] = new ActivityRecord("daily_spar")
        {
            CompletionCount = 2,
        };
        sourceSession.State.Activities.DailyActivityPoints = 25;
        sourceSession.State.Activities.LastDailyReset = DateTime.UtcNow.Date;
        sourceSession.State.Activities.LastWeeklyReset = DateTime.UtcNow.Date;

        var saveGame = sourceSession.SaveGameService.CreateSave();
        var targetSession = new GameSession(new GameState(), repository);
        targetSession.SaveGameService.LoadSave(saveGame);

        var restored = targetSession.State.Activities;
        Assert.Equal(25, restored.DailyActivityPoints);
        Assert.True(restored.Records.ContainsKey("daily_spar"));
        Assert.Equal(2, restored.Records["daily_spar"].CompletionCount);
        Assert.Equal(ContentPackageIdentity.Current.GameId, saveGame.GameId);
    }

    /// <summary>演示迁移步骤：为旧档补写当前 GameId（示例真实迁移逻辑）。</summary>
    private sealed class ReplaceGameIdMigration(int fromVersion) : ISaveMigration
    {
        public int FromVersion => fromVersion;

        public int ToVersion => fromVersion + 1;

        public SaveGame Apply(SaveGame saveGame) =>
            saveGame with
            {
                Version = ToVersion,
                GameId = ContentPackageIdentity.Current.GameId,
            };
    }
}
