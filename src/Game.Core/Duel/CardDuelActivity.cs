using Game.Foundation.Abstractions;
using Game.Foundation.Engine;

namespace Game.Core.Duel;

/// <summary>
/// 卡牌对决活动：第二种玩法的生命周期垂直切片（roadmap Step 8）。
/// 拥有自己的 state（<see cref="CardDuelState"/>）、command（<see cref="CardDuelCommand"/>）、
/// rule（<see cref="CardDuelRules"/>）、event（<see cref="CardDuelEvent"/>）与 result
/// （<see cref="CardDuelResult"/>），通过 Step 7 的生命周期 contract 接入统一宿主流程；
/// 不向 <see cref="Game.Core.Battle.BattleState"/> 添加任何字段。
/// 进行中的卡局可以保存（SavePolicy=CanSaveSnapshot，与战斗的 CannotSave 形成对照）。
/// 解析完成后只调用 <see cref="GameplayActivity.CompleteAfterDispatch"/>，由基类单点提交 Completed。
/// </summary>
public sealed class CardDuelActivity : GameplayActivity, IGameplayResultProjection<CardDuelResult?>
{
    /// <summary>牌库不足以完成当前命令时的结构化拒绝码（不修改局面）。</summary>
    public const string RejectionDeckExhausted = "card_duel_deck_exhausted";

    private readonly IRandomService _random;
    private readonly IReadOnlyList<int>? _deckCards;
    private CardDuelState? _state;
    private CardDuelResult? _result;

    /// <summary>
    /// 新开局（洗牌发牌）。deckCards=null 使用第一游戏 52 张标准牌组；
    /// 非 null 时必须至少 4 张且牌面在 1..13，空/不足牌组不再回退到标准牌组。
    /// </summary>
    public CardDuelActivity(
        IRandomService? random = null,
        string? activityId = null,
        IReadOnlyList<int>? deckCards = null)
        : base(activityId ?? $"card_duel:{Guid.NewGuid():N}", GameplayActivitySavePolicy.CanSaveSnapshot)
    {
        if (deckCards is not null)
        {
            if (deckCards.Count < 4)
            {
                throw new ArgumentException(
                    "[card_duel_deck_too_small] A card duel deck must contain at least 4 cards.",
                    nameof(deckCards));
            }

            for (var index = 0; index < deckCards.Count; index++)
            {
                var card = deckCards[index];
                if (card < 1 || card > CardDuelRules.MaxCardValue)
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(deckCards),
                        card,
                        $"Card duel deck card at index {index} must be between 1 and " +
                        $"{CardDuelRules.MaxCardValue}.");
                }
            }
        }

        _random = random ?? SystemRandomService.Instance;
        _deckCards = deckCards;
    }

    private CardDuelActivity(CardDuelState snapshot, string? activityId)
        : base(activityId ?? $"card_duel:{Guid.NewGuid():N}", GameplayActivitySavePolicy.CanSaveSnapshot)
    {
        _random = SystemRandomService.Instance; // 恢复局不洗牌；随机源仅占位。
        _state = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    }

    /// <summary>从已保存的局面恢复（不重新洗牌）。</summary>
    public static CardDuelActivity Resume(CardDuelState snapshot, string? activityId = null) =>
        new(snapshot, activityId);

    public CardDuelState? State => _state;

    public CardDuelResult? ProjectResult() => _result;

    protected override void OnStarted()
    {
        if (_state is not null)
        {
            return; // 恢复路径：不重新洗牌。
        }

        var state = _deckCards is null
            ? new CardDuelState(CardDuelRules.CreateShuffledDeck(_random))
            : new CardDuelState(CardDuelRules.CreateShuffledDeckFromCards(_deckCards, _random));
        DealOpeningHands(state);
        _state = state;
    }

    /// <summary>
    /// 完成投影：正常命令解析与“恢复的 Resolved 快照显式 Complete”共用同一入口，
    /// 保证结果只在此处生成，不在 DispatchCore 内重复提交生命周期。
    /// </summary>
    protected override void OnCompleted()
    {
        var state = _state ?? throw new InvalidOperationException("Card duel activity has no state.");
        if (state.Phase != CardDuelPhase.Resolved)
        {
            throw new InvalidOperationException(
                "[card_duel_not_resolved] Card duel cannot complete before the duel state is resolved.");
        }

        _result = new CardDuelResult(
            state.Outcome ?? CardDuelOutcome.Lose,
            CardDuelRules.Points(state.PlayerHand),
            CardDuelRules.Points(state.DealerHand),
            state.Events);
    }

    protected override GameplayCommandResult DispatchCore(IGameplayCommand command)
    {
        var state = _state ?? throw new InvalidOperationException("Card duel activity has no state.");
        if (state.Phase == CardDuelPhase.Resolved)
        {
            // 玩法已解析但生命周期仍标记 Running（异常中断局面）：仅结构化拒绝，
            // 不在这里推进生命周期；恢复路径由 CardDuelService.RestoreDuel 显式 Complete。
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionNotAcceptingCommands,
                Token);
        }

        if (command is not CardDuelCommand cardCommand)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionUnknownCommand,
                Token);
        }

        switch (cardCommand.Kind)
        {
            case CardDuelCommand.Draw:
                if (state.Deck.Count == 0)
                {
                    return DeckExhaustedResult();
                }

                PlayerDraws(state);
                break;
            case CardDuelCommand.Stand:
                if (!CanCompleteDealerDraws(state))
                {
                    return DeckExhaustedResult();
                }

                PlayerStands(state);
                break;
            default:
                return new GameplayCommandResult(
                    false,
                    GameplayCommandResult.RejectionUnknownCommand,
                    Token);
        }

        if (state.Phase == CardDuelPhase.Resolved)
        {
            // 模块只声明“处理完该命令后应完成”，由基类 Dispatch 单点提交 Complete。
            CompleteAfterDispatch();
        }

        return new GameplayCommandResult(true, null, Token);
    }

    /// <summary>
    /// 只在确定牌库足以让庄家按规则抽到停牌时执行 stand；
    /// 否则结构化拒绝，避免 draw 到一半抛异常留下部分更新。
    /// </summary>
    private static bool CanCompleteDealerDraws(CardDuelState state)
    {
        var points = CardDuelRules.Points(state.DealerHand);
        var needed = 0;
        while (points < CardDuelRules.DealerStandPoints)
        {
            if (needed >= state.Deck.Count)
            {
                return false;
            }

            points += CardDuelRules.CardValue(state.Deck[needed]);
            needed++;
        }

        return true;
    }

    private GameplayCommandResult DeckExhaustedResult() =>
        new(false, RejectionDeckExhausted, Token);

    private static void DealOpeningHands(CardDuelState state)
    {
        for (var round = 0; round < 2; round++)
        {
            state.DrawToPlayer();
            state.DrawToDealer();
        }
    }

    private void PlayerDraws(CardDuelState state)
    {
        state.DrawToPlayer();
        if (CardDuelRules.IsBust(state.PlayerHand))
        {
            state.AddEvent(CardDuelEvent.PlayerBust, CardDuelRules.Points(state.PlayerHand).ToString());
            state.Resolve(CardDuelOutcome.Lose);
        }
    }

    private void PlayerStands(CardDuelState state)
    {
        while (CardDuelRules.DealerShouldDraw(state.DealerHand))
        {
            state.DrawToDealer();
            if (CardDuelRules.IsBust(state.DealerHand))
            {
                state.AddEvent(CardDuelEvent.DealerBust, CardDuelRules.Points(state.DealerHand).ToString());
            }
        }

        state.Resolve(CardDuelRules.Resolve(state.PlayerHand, state.DealerHand));
    }
}
