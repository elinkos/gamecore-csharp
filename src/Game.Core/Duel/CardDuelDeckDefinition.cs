namespace Game.Core.Duel;

/// <summary>卡牌对决的牌组构成内容（第二游戏包的内容驱动牌组；roadmap Step 11）。</summary>
public sealed record CardDuelDeckDefinition(IReadOnlyList<int> Cards);
