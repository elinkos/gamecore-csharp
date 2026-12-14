using Game.Core.Duel;

namespace Game.Core.Persistence;

public sealed record CardDuelEventRecord(int Sequence, string Kind, string Detail);

/// <summary>卡牌对决活动的持久化快照（进行中局面；roadmap §8.5 save policy=CanSaveSnapshot）。</summary>
public sealed record CardDuelStateRecord(
    IReadOnlyList<int> Deck,
    IReadOnlyList<int> PlayerHand,
    IReadOnlyList<int> DealerHand,
    CardDuelPhase Phase,
    CardDuelOutcome? Outcome,
    IReadOnlyList<CardDuelEventRecord> Events);
