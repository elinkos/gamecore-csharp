using Game.Core.Bond;
using Game.Core.Model;

namespace Game.Application;

/// <summary>
/// 羁绊/好感度服务。
/// 对应设计文档 04_社交系统/NPC好感度系统.md。
/// </summary>
public sealed class BondService
{
    private readonly GameSession _session;

    public BondService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private BondState State => _session.State.Bonds;

    /// <summary>
    /// 增加对某角色的好感度。
    /// </summary>
    public void Favor(string targetId, int amount, string? reason = null)
    {
        State.AddFavorability(targetId, amount);
        var level = State.GetLevel(targetId);

        if (!string.IsNullOrEmpty(reason))
        {
            _session.Events.Publish(new ToastRequestedEvent(
                $"💝 {GetTargetName(targetId)} 好感度 +{amount}（{reason}）"));
        }

        if (level >= BondLevel.CloseFriend)
        {
            _session.Events.Publish(new ToastRequestedEvent(
                $"❤️ 与 {GetTargetName(targetId)} 的羁绊达到「{GetLevelName(level)}」！"));
        }
    }

    /// <summary>
    /// 获取对目标的好感等级。
    /// </summary>
    public BondLevel GetBondLevel(string targetId) => State.GetLevel(targetId);

    private string GetTargetName(string targetId)
    {
        try { return _session.ContentRepository.GetCharacter(targetId).Name; }
        catch { return targetId; }
    }

    private static string GetLevelName(BondLevel level) => level switch
    {
        BondLevel.Stranger => "陌生人",
        BondLevel.Acquainted => "相识",
        BondLevel.Friend => "朋友",
        BondLevel.CloseFriend => "挚友",
        BondLevel.Confidant => "知己",
        BondLevel.SoulMate => "生死之交",
        _ => level.ToString(),
    };
}
