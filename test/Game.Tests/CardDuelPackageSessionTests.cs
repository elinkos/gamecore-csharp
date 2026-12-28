using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests;

/// <summary>
/// cardduel 作为真实会话的验收（roadmap Step 11 收口）：
/// 会话级 GameId 贯穿 SaveGameService；读档后旧 active 活动被清理，
/// 必须显式 RestoreDuel 才能继续，且恢复后的新 generation 拒绝旧令牌。
/// </summary>
public sealed class CardDuelPackageSessionTests
{
    private sealed class ThrowingRandomService : IRandomService
    {
        public double NextDouble() => throw new InvalidOperationException("random boom");

        public int Next(int minInclusive, int maxExclusive) =>
            throw new InvalidOperationException("random boom");
    }

    private static GameSession CreateCardDuelSession(int seed)
    {
        var identity = new ContentPackageIdentity(
            GameId: "cardduel",
            PackageVersion: "1.0.0",
            ContentSchemaVersion: 1,
            Dependencies: []);
        return new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(),
            contentPackageIdentity: identity,
            randomService: new DeterministicRandomService(seed));
    }

    [Fact]
    public void RealSessionSave_UsesCardDuelGameId_AndRestoresDeckHandPhase()
    {
        var source = CreateCardDuelSession(seed: 41);
        var started = source.CardDuelService.StartDuelWithDeck(
            Enumerable.Repeat(2, 20).ToList(),
            "cardduel_session_run");
        var expectedDeck = started.State!.Deck.ToArray();
        var expectedPlayerHand = started.State.PlayerHand.ToArray();
        var expectedDealerHand = started.State.DealerHand.ToArray();
        var expectedPhase = started.State.Phase;

        var saveGame = source.SaveGameService.CreateSave();
        Assert.Equal("cardduel", saveGame.GameId);

        var target = CreateCardDuelSession(seed: 99);
        target.SaveGameService.LoadSave(saveGame);

        Assert.NotNull(target.State.CardDuel);
        Assert.Equal(expectedDeck, target.State.CardDuel!.Deck);
        Assert.Equal(expectedPlayerHand, target.State.CardDuel.PlayerHand);
        Assert.Equal(expectedDealerHand, target.State.CardDuel.DealerHand);
        Assert.Equal(expectedPhase, target.State.CardDuel.Phase);

        var restored = target.CardDuelService.RestoreDuel();
        Assert.NotNull(restored);
        Assert.Equal(GameplayActivityPhase.Running, restored!.Phase);
        Assert.Equal(expectedPlayerHand, restored.State!.PlayerHand);
    }

    [Fact]
    public void LoadSave_WhileActive_ClearsActiveAndBlocksDispatchUntilRestore()
    {
        var session = CreateCardDuelSession(seed: 17);
        var active = session.CardDuelService.StartDuelWithDeck(
            Enumerable.Repeat(2, 20).ToList(),
            "cardduel_before_load");
        var staleToken = active.Token;
        var saveGame = session.SaveGameService.CreateSave();

        session.SaveGameService.LoadSave(saveGame);

        Assert.Null(session.CardDuelService.Active);
        var loadedSnapshot = session.State.CardDuel;
        Assert.NotNull(loadedSnapshot);

        var dispatchError = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Draw)));
        Assert.Contains("card_duel_restore_required", dispatchError.Message, StringComparison.Ordinal);

        var startError = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.StartDuel());
        Assert.Contains("card_duel_restore_required", startError.Message, StringComparison.Ordinal);

        // 守卫不得修改待恢复快照。
        Assert.Same(loadedSnapshot, session.State.CardDuel);

        var restored = session.CardDuelService.RestoreDuel();
        Assert.NotNull(restored);
        Assert.NotEqual(staleToken.ActivityId, restored!.Token.ActivityId);

        var stale = restored.Dispatch(new CardDuelCommand(CardDuelCommand.Draw), staleToken);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);

        session.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));
        Assert.Equal(GameplayActivityPhase.Completed, restored.Phase);
        Assert.Null(session.State.CardDuel);
    }

    [Fact]
    public void RestoreDuel_ResolvedSnapshot_ExplicitlyCompletesAndClearsSnapshot()
    {
        var session = CreateCardDuelSession(seed: 7);
        var source = new CardDuelActivity(
            new DeterministicRandomService(7),
            "cardduel_resolved_source",
            deckCards: Enumerable.Repeat(2, 20).ToList());
        source.Start();
        var stand = source.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));
        Assert.True(stand.Accepted);
        Assert.Equal(GameplayActivityPhase.Completed, source.Phase);
        Assert.NotNull(source.State);
        Assert.Equal(CardDuelPhase.Resolved, source.State!.Phase);
        var resolvedState = source.State;

        // 模拟历史/异常中断留下的 Resolved 快照：生命周期尚未收口，但玩法已经解析。
        session.State.SetCardDuel(resolvedState);
        session.CardDuelService.OnStateReplaced();

        var restored = session.CardDuelService.RestoreDuel();

        Assert.NotNull(restored);
        Assert.Equal(GameplayActivityPhase.Completed, restored!.Phase);
        Assert.Same(resolvedState, restored.State);
        var result = Assert.IsType<CardDuelResult>(restored.ProjectResult());
        Assert.Equal(resolvedState.Outcome, result.Outcome);
        Assert.Null(session.State.CardDuel);
    }

    [Fact]
    public void StartDuelWithActivity_WhenStartHookFails_TransitionsFailedAndClearsSnapshot()
    {
        var session = CreateCardDuelSession(seed: 23);
        var activity = new CardDuelActivity(
            new ThrowingRandomService(),
            "cardduel_start_failure",
            deckCards: Enumerable.Repeat(2, 16).ToList());

        var error = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.StartDuelWithActivity(activity));

        Assert.Equal("random boom", error.Message);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.False(activity.IsSaveable);
        Assert.Equal(nameof(GameplayActivity.Start), activity.Failure!.Operation);
        Assert.Null(session.State.CardDuel);
        Assert.Same(activity, session.CardDuelService.Active);
    }

    [Fact]
    public void StartDuelWithActivity_WhenStartFails_ClearsPendingSnapshot()
    {
        var session = CreateCardDuelSession(seed: 19);
        var alreadyRunning = new CardDuelActivity(
            new DeterministicRandomService(19),
            "cardduel_already_running",
            deckCards: Enumerable.Repeat(2, 20).ToList());
        alreadyRunning.Start();
        session.State.SetCardDuel(alreadyRunning.State);
        Assert.NotNull(session.State.CardDuel);

        var error = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.StartDuelWithActivity(alreadyRunning));

        Assert.Contains("gameplay_activity_invalid_transition", error.Message, StringComparison.Ordinal);
        Assert.Null(session.State.CardDuel);
        Assert.Null(session.CardDuelService.Active);
    }

    [Fact]
    public void RestoreDuel_WhenAlreadyRunning_RejectsSecondRestoreWithoutOverlay()
    {
        var session = CreateCardDuelSession(seed: 5);
        session.CardDuelService.StartDuelWithDeck(
            Enumerable.Repeat(2, 20).ToList(),
            "cardduel_generation_run");
        var saveGame = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(saveGame);

        var first = session.CardDuelService.RestoreDuel()!;
        var handBefore = first.State!.PlayerHand.ToArray();

        var error = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.RestoreDuel());

        Assert.Contains("card_duel_restore_while_active", error.Message, StringComparison.Ordinal);
        Assert.Same(first, session.CardDuelService.Active);
        Assert.Same(first.State, session.State.CardDuel);
        Assert.Equal(handBefore, first.State.PlayerHand);
        Assert.Equal(GameplayActivityPhase.Running, first.Phase);
    }

    [Fact]
    public void RestoreDuel_WhenNoSnapshotButActiveRunning_DoesNotDropActiveDuel()
    {
        var session = CreateCardDuelSession(seed: 6);
        var active = session.CardDuelService.StartDuel();
        session.State.SetCardDuel(null);

        var error = Assert.Throws<InvalidOperationException>(
            () => session.CardDuelService.RestoreDuel());

        Assert.Contains("card_duel_restore_while_active", error.Message, StringComparison.Ordinal);
        Assert.Same(active, session.CardDuelService.Active);
        Assert.Equal(GameplayActivityPhase.Running, active.Phase);
    }

    [Fact]
    public void SequentialDefaultDuels_RejectPreviousToken()
    {
        var session = CreateCardDuelSession(seed: 29);
        var first = session.CardDuelService.StartDuel();
        var firstToken = first.Token;
        session.CardDuelService.CancelDuel();
        var second = session.CardDuelService.StartDuel();

        Assert.NotEqual(first.ActivityId, second.ActivityId);
        Assert.NotEqual(firstToken, second.Token);

        var stale = session.CardDuelService.Dispatch(
            new CardDuelCommand(CardDuelCommand.Draw),
            firstToken);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
    }

    [Fact]
    public void RestoredToken_IsStaleAcrossDifferentSessionsLoadingTheSameSave()
    {
        var source = CreateCardDuelSession(seed: 31);
        source.CardDuelService.StartDuelWithDeck(
            Enumerable.Repeat(2, 20).ToList(),
            "cardduel_cross_session_run");
        var saveGame = source.SaveGameService.CreateSave();

        var firstSession = CreateCardDuelSession(seed: 31);
        firstSession.SaveGameService.LoadSave(saveGame);
        var firstRestored = firstSession.CardDuelService.RestoreDuel()!;

        var secondSession = CreateCardDuelSession(seed: 31);
        secondSession.SaveGameService.LoadSave(saveGame);
        var secondRestored = secondSession.CardDuelService.RestoreDuel()!;

        Assert.NotEqual(firstRestored.Token.ActivityId, secondRestored.Token.ActivityId);

        var stale = secondRestored.Dispatch(
            new CardDuelCommand(CardDuelCommand.Draw),
            firstRestored.Token);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
    }
}
