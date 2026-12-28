using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 第二种玩法垂直切片验收（roadmap Step 8）：
/// CardDuel 拥有独立 state/command/rule/event/result，经 Step 7 生命周期 contract
/// 接入统一宿主流程（start/dispatch/save/restore/complete/cancel）；
/// 不向 BattleState 添加任何字段；SavePolicy=CanSaveSnapshot 与战斗形成对照。
/// </summary>
public sealed class CardDuelActivityTests
{
    private static CardDuelActivity NewActivity(int seed) =>
        new(new DeterministicRandomService(seed), activityId: "duel_test");

    [Fact]
    public void Rules_PointBustDealerStrategyAndResolve()
    {
        var faceCards = new[] { 11, 12, 13 };
        Assert.All(faceCards, card => Assert.Equal(10, CardDuelRules.CardValue(card)));
        Assert.Equal(21, CardDuelRules.Points(new[] { 10, 10, 1 })); // 10 + 10 + A(1)
        Assert.Equal(20, CardDuelRules.Points(new[] { 10, 11 })); // 10 + J(10)
        Assert.True(CardDuelRules.IsBust(new[] { 10, 10, 5 }));
        Assert.False(CardDuelRules.IsBust(new[] { 10, 10 }));
        Assert.True(CardDuelRules.DealerShouldDraw(new[] { 5, 10 }));  // 15 < 17
        Assert.False(CardDuelRules.DealerShouldDraw(new[] { 10, 10 })); // 20 >= 17
        Assert.Equal(CardDuelOutcome.Win, CardDuelRules.Resolve(new[] { 10, 9 }, new[] { 10, 8 }));
        Assert.Equal(CardDuelOutcome.Lose, CardDuelRules.Resolve(new[] { 10, 8 }, new[] { 10, 9 }));
        Assert.Equal(CardDuelOutcome.Push, CardDuelRules.Resolve(new[] { 10, 9 }, new[] { 10, 9 }));
        Assert.Equal(CardDuelOutcome.Lose, CardDuelRules.Resolve(new[] { 10, 10, 5 }, new[] { 10, 5 }));
        Assert.Equal(CardDuelOutcome.Win, CardDuelRules.Resolve(new[] { 10, 5 }, new[] { 10, 10, 5 }));
    }

    [Fact]
    public void Start_DealsOpeningHands_DeterministicallyForFixedSeed()
    {
        var first = NewActivity(seed: 11);
        first.Start();
        var second = NewActivity(seed: 11);
        second.Start();

        // 固定种子 → 发牌完全一致（随机行为可复现）。
        Assert.Equal(first.State!.PlayerHand, second.State!.PlayerHand);
        Assert.Equal(first.State.DealerHand, second.State.DealerHand);
        Assert.Equal(2, first.State.PlayerHand.Count);
        Assert.Equal(2, first.State.DealerHand.Count);
        Assert.Equal(48, first.State.Deck.Count);
        Assert.Equal(GameplayActivityPhase.Running, first.Phase);
        Assert.Equal(GameplayActivitySavePolicy.CanSaveSnapshot, first.Query().SavePolicy);
    }

    [Fact]
    public void Draw_UntilBust_ResolvesLoseAndCompletesLifecycle()
    {
        // 连续抽牌必然在 21 点内爆牌（52 张牌、每手最多 21 张）。
        var activity = NewActivity(seed: 3);
        activity.Start();
        var draws = 0;
        while (activity.Phase == GameplayActivityPhase.Running && draws < 21)
        {
            activity.Dispatch(new CardDuelCommand(CardDuelCommand.Draw));
            draws++;
        }

        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        Assert.Equal(CardDuelPhase.Resolved, activity.State!.Phase);
        Assert.Equal(CardDuelOutcome.Lose, activity.State.Outcome);
        var result = activity.ProjectResult();
        Assert.NotNull(result);
        Assert.Equal(CardDuelOutcome.Lose, result!.Outcome);
        Assert.True(CardDuelRules.IsBust(activity.State.PlayerHand));
        Assert.Contains(activity.State.Events, @event => @event.Kind == CardDuelEvent.PlayerBust);
    }

    [Fact]
    public void Stand_ResolvedByDealerRule_AndLifecycleCloses()
    {
        var activity = NewActivity(seed: 7);
        activity.Start();

        var stand = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));

        Assert.True(stand.Accepted);
        // 完成由基类 Dispatch 在 DispatchCore 返回后单点提交，结果令牌反映 Completed。
        Assert.Equal(GameplayActivityPhase.Completed, stand.Token.Phase);
        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        Assert.Equal(CardDuelPhase.Resolved, activity.State!.Phase);
        Assert.False(CardDuelRules.DealerShouldDraw(activity.State.DealerHand));
        Assert.NotNull(activity.State.Outcome);
        var result = activity.ProjectResult()!;
        Assert.Equal(activity.State.Outcome, result.Outcome);
        Assert.Equal(CardDuelRules.Points(activity.State.PlayerHand), result.PlayerPoints);
        Assert.Equal(CardDuelRules.Points(activity.State.DealerHand), result.DealerPoints);
        Assert.Contains(activity.State.Events, @event => @event.Kind == CardDuelEvent.Resolved);
        var late = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Draw));
        Assert.False(late.Accepted);
    }

    [Fact]
    public void Lifecycle_UnknownCommandAndStaleToken_AreStructuredRejections()
    {
        var activity = NewActivity(seed: 13);
        activity.Start();
        var staleToken = activity.Token;

        activity.Pause();
        var stale = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Draw), staleToken);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);

        activity.Resume();
        var unknown = activity.Dispatch(new CardDuelCommand("cheat"));
        Assert.False(unknown.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionUnknownCommand, unknown.RejectionCode);
    }

    [Fact]
    public void SavePolicy_CanSaveSnapshot()
    {
        Assert.Equal(GameplayActivitySavePolicy.CanSaveSnapshot, NewActivity(seed: 5).Query().SavePolicy);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void ExplicitDeck_WithFewerThanFourCards_IsRejectedInsteadOfFallingBack(int cardCount)
    {
        Assert.Throws<ArgumentException>(() => new CardDuelActivity(
            new DeterministicRandomService(seed: 5),
            activityId: "duel_short_deck",
            deckCards: Enumerable.Repeat(2, cardCount).ToList()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(14)]
    public void ExplicitDeck_WithCardOutsideOneToThirteen_IsRejected(int invalidCard)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CardDuelActivity(
            new DeterministicRandomService(seed: 5),
            activityId: "duel_invalid_card",
            deckCards: [1, 2, 3, invalidCard]));
    }

    [Fact]
    public void ExplicitDeck_NullKeepsStandardFiftyTwoCardDeck()
    {
        var activity = NewActivity(seed: 11);
        activity.Start();

        Assert.Equal(48, activity.State!.Deck.Count);
    }

    [Fact]
    public void FourCardDeck_ExhaustedByOpeningHand_RejectsCommandsWithoutPartialState()
    {
        var activity = new CardDuelActivity(
            new DeterministicRandomService(seed: 3),
            activityId: "duel_four_card_deck",
            deckCards: [2, 2, 2, 2]);
        activity.Start();

        var state = activity.State!;
        var deckBefore = state.Deck.ToArray();
        var dealerHandBefore = state.DealerHand.ToArray();
        var eventsBefore = state.Events.ToArray();

        var stand = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));
        Assert.False(stand.Accepted);
        Assert.Equal(CardDuelActivity.RejectionDeckExhausted, stand.RejectionCode);
        Assert.Equal(deckBefore, state.Deck);
        Assert.Equal(dealerHandBefore, state.DealerHand);
        Assert.Equal(eventsBefore, state.Events);
        Assert.Equal(CardDuelPhase.PlayerTurn, state.Phase);
        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);

        var draw = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Draw));
        Assert.False(draw.Accepted);
        Assert.Equal(CardDuelActivity.RejectionDeckExhausted, draw.RejectionCode);
        Assert.Equal(deckBefore, state.Deck);
        Assert.Equal(dealerHandBefore, state.DealerHand);
        Assert.Equal(eventsBefore, state.Events);
        Assert.Equal(CardDuelPhase.PlayerTurn, state.Phase);
    }

    [Fact]
    public void HostFlow_StartSaveRestoreResume_CompletesFullPipeline()
    {
        var repository = TestContentFactory.CreateRepository();
        var sourceSession = new GameSession(
            new GameState(),
            repository,
            randomService: new DeterministicRandomService(21));

        // 1. 启动（统一宿主流程入口）。
        var activity = sourceSession.CardDuelService.StartDuel("duel_host_run");
        Assert.NotNull(sourceSession.State.CardDuel);
        var playerHandBefore = sourceSession.State.CardDuel!.PlayerHand.ToArray();

        // 2. 保存（快照经 owner 进入 RunFeatureStates）。
        var saveGame = sourceSession.SaveGameService.CreateSave();
        Assert.NotNull(saveGame.RunFeatureStates!.CardDuel);

        // 3. 恢复（新会话读档后重建未完成卡局并继续）。
        var targetSession = new GameSession(
            new GameState(),
            repository,
            randomService: new DeterministicRandomService(21));
        targetSession.SaveGameService.LoadSave(saveGame);
        Assert.NotNull(targetSession.State.CardDuel);
        Assert.Null(targetSession.CardDuelService.Active);
        var restored = targetSession.CardDuelService.RestoreDuel();
        Assert.NotNull(restored);
        Assert.Equal(GameplayActivityPhase.Running, restored!.Phase);
        Assert.Equal(playerHandBefore, restored.State!.PlayerHand);
        Assert.Equal(sourceSession.State.CardDuel!.Deck, restored.State.Deck);
        Assert.Equal(
            sourceSession.State.CardDuel.Events.Select(@event => @event.Sequence),
            restored.State.Events.Select(@event => @event.Sequence));

        // 4. 结束（stand 解析 → 生命周期完成 → 快照清除）。
        targetSession.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));
        Assert.Equal(GameplayActivityPhase.Completed, restored.Phase);
        Assert.NotNull(restored.ProjectResult());
        Assert.Null(targetSession.State.CardDuel);
    }
}
