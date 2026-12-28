using Game.Foundation.Abstractions;

namespace Game.Core.Duel;

public enum CardDuelPhase
{
    PlayerTurn,
    Resolved,
}

public enum CardDuelOutcome
{
    Win,
    Lose,
    Push,
}

/// <summary>
/// 卡局内的事件轨迹（规则事实记录，供表现层回放与诊断；不是事实事件总线的一部分）。
/// </summary>
public sealed record CardDuelEvent(int Sequence, string Kind, string Detail)
{
    public const string PlayerDrawn = "player_drawn";
    public const string DealerDrawn = "dealer_drawn";
    public const string PlayerBust = "player_bust";
    public const string DealerBust = "dealer_bust";
    public const string Resolved = "resolved";
}

public sealed record CardDuelResult(
    CardDuelOutcome Outcome,
    int PlayerPoints,
    int DealerPoints,
    IReadOnlyList<CardDuelEvent> Events);

/// <summary>卡牌对决命令（宿主 → 活动）。</summary>
public sealed record CardDuelCommand(string Kind) : IGameplayCommand
{
    public const string Draw = "draw";
    public const string Stand = "stand";
}

/// <summary>
/// 卡牌对决状态：deck/双方手牌/相位/结果与事件轨迹。
/// 规则计算在 <see cref="CardDuelRules"/>；状态只承载事实。
/// </summary>
public sealed class CardDuelState
{
    private readonly List<int> _deck;
    private readonly List<int> _playerHand;
    private readonly List<int> _dealerHand;
    private readonly List<CardDuelEvent> _events;
    private int _eventSequence;

    public CardDuelState(IEnumerable<int> deck)
    {
        _deck = deck.ToList();
        _playerHand = [];
        _dealerHand = [];
        _events = [];
        Phase = CardDuelPhase.PlayerTurn;
    }

    public IReadOnlyList<int> Deck => _deck;

    public IReadOnlyList<int> PlayerHand => _playerHand;

    public IReadOnlyList<int> DealerHand => _dealerHand;

    public CardDuelPhase Phase { get; internal set; }

    public CardDuelOutcome? Outcome { get; internal set; }

    public IReadOnlyList<CardDuelEvent> Events => _events;

    internal int DrawFromDeck()
    {
        if (_deck.Count == 0)
        {
            throw new InvalidOperationException("[card_duel_deck_empty] The duel deck is exhausted.");
        }

        var card = _deck[0];
        _deck.RemoveAt(0);
        return card;
    }

    /// <summary>玩家抽牌（入手 + 事件）。</summary>
    internal void DrawToPlayer()
    {
        var card = DrawFromDeck();
        _playerHand.Add(card);
        AddEvent(CardDuelEvent.PlayerDrawn, $"card {card}");
    }

    /// <summary>庄家抽牌（入手 + 事件）。</summary>
    internal void DrawToDealer()
    {
        var card = DrawFromDeck();
        _dealerHand.Add(card);
        AddEvent(CardDuelEvent.DealerDrawn, $"card {card}");
    }

    internal void AddEvent(string kind, string detail)
    {
        _eventSequence++;
        _events.Add(new CardDuelEvent(_eventSequence, kind, detail));
    }

    internal void Resolve(CardDuelOutcome outcome)
    {
        Phase = CardDuelPhase.Resolved;
        Outcome = outcome;
        AddEvent(CardDuelEvent.Resolved, outcome.ToString());
    }

    /// <summary>恢复路径：直接还原手牌（不产生事件）。</summary>
    internal void RestorePlayerCard(int card) => _playerHand.Add(card);

    internal void RestoreDealerCard(int card) => _dealerHand.Add(card);

    internal void RestoreEvent(CardDuelEvent @event)
    {
        _eventSequence = Math.Max(_eventSequence, @event.Sequence);
        _events.Add(@event);
    }

    internal void RestoreOutcome(CardDuelPhase phase, CardDuelOutcome? outcome)
    {
        Phase = phase;
        Outcome = outcome;
    }
}

/// <summary>卡牌对决规则：点数、爆牌、庄家策略与胜负判定（独立于生命周期骨架）。</summary>
public static class CardDuelRules
{
    public const int TargetPoints = 21;
    public const int DealerStandPoints = 17;
    public const int FaceCardValue = 10;
    public const int DeckSuits = 4;
    public const int MaxCardValue = 13;

    /// <summary>牌点：1-13 面值，超过 10 的花牌记 10（A 按 1 计，最小规则，无软硬牌）。</summary>
    public static int CardValue(int card) => Math.Min(card, FaceCardValue);

    public static int Points(IEnumerable<int> hand) => hand.Sum(CardValue);

    public static bool IsBust(IEnumerable<int> hand) => Points(hand) > TargetPoints;

    public static bool DealerShouldDraw(IEnumerable<int> hand) => Points(hand) < DealerStandPoints;

    public static CardDuelOutcome Resolve(IReadOnlyList<int> playerHand, IReadOnlyList<int> dealerHand)
    {
        var playerBust = IsBust(playerHand);
        var dealerBust = IsBust(dealerHand);
        if (playerBust)
        {
            return CardDuelOutcome.Lose;
        }

        if (dealerBust)
        {
            return CardDuelOutcome.Win;
        }

        var playerPoints = Points(playerHand);
        var dealerPoints = Points(dealerHand);
        return (playerPoints, dealerPoints) switch
        {
            _ when playerPoints > dealerPoints => CardDuelOutcome.Win,
            _ when playerPoints < dealerPoints => CardDuelOutcome.Lose,
            _ => CardDuelOutcome.Push,
        };
    }

    /// <summary>生成一副 4 花色 × 1-13 的牌并用注入随机源洗牌（确定性可复现）。</summary>
    public static IReadOnlyList<int> CreateShuffledDeck(IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var deck = new List<int>(DeckSuits * MaxCardValue);
        for (var suit = 0; suit < DeckSuits; suit++)
        {
            for (var value = 1; value <= MaxCardValue; value++)
            {
                deck.Add(value);
            }
        }

        return Shuffle(deck, random);
    }

    /// <summary>对内容定义的牌组构成洗牌（每个值一份，第二游戏包内容驱动）。</summary>
    public static IReadOnlyList<int> CreateShuffledDeckFromCards(
        IReadOnlyList<int> cardValues,
        IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(cardValues);
        ArgumentNullException.ThrowIfNull(random);
        return Shuffle(cardValues.ToList(), random);
    }

    private static IReadOnlyList<int> Shuffle(List<int> deck, IRandomService random)
    {
        for (var index = deck.Count - 1; index > 0; index--)
        {
            var swap = random.Next(0, index + 1);
            (deck[index], deck[swap]) = (deck[swap], deck[index]);
        }

        return deck;
    }
}
