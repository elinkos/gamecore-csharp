using Game.Core.Faction;

namespace Game.Application;

/// <summary>
/// 势力/战争系统服务。
/// 对应设计文档 09_世界设定/势力与战争系统.md。
/// </summary>
public sealed class FactionService
{
    private readonly GameSession _session;
    public FactionService(GameSession session) => _session = session;

    private FactionState State => _session.State.Factions;

    /// <summary>增加声望。</summary>
    public void AddReputation(string factionId, int amount)
    {
        State.AddReputation(factionId, amount);
    }

    /// <summary>获取声望。</summary>
    public int GetReputation(string factionId) =>
        State.GetReputation(factionId);

    /// <summary>设定两势力关系。</summary>
    public void SetRelation(string from, string to, FactionRelation relation)
    {
        State.SetRelation(from, to, relation);
    }

    /// <summary>查询关系。</summary>
    public FactionRelation GetRelation(string from, string to) =>
        State.GetRelation(from, to);

    /// <summary>声明战争（发起者 vs 防御者）。</summary>
    public FactionWar DeclareWar(string attackerId, string defenderId,
        int attackerPower, int defenderPower)
    {
        var war = new FactionWar(
            $"war_{Guid.NewGuid():N}",
            attackerId, defenderId,
            attackerPower, defenderPower,
            WarState.Active);

        State.ActiveWars.Add(war);
        SetRelation(attackerId, defenderId, FactionRelation.Hostile);
        _session.Events.Publish(new ToastRequestedEvent(
            $"⚔️ {attackerId} 对 {defenderId} 宣战！"));
        return war;
    }
}
