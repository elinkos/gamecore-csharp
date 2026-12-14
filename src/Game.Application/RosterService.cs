using Game.Core.Roster;

namespace Game.Application;

/// <summary>
/// 编队与养成服务。
/// 对应设计文档 03_战斗系统/编队与养成系统.md。
/// </summary>
public sealed class RosterService
{
    private readonly GameSession _session;
    public RosterService(GameSession session) => _session = session;

    private RosterState State => _session.State.Roster;

    /// <summary>招募/捕捉伙伴。</summary>
    public CompanionInstance AddCompanion(CompanionTemplate template)
    {
        var id = $"comp_{Guid.NewGuid():N}";
        var comp = new CompanionInstance(id, template);
        State.AddCompanion(comp);
        _session.Events.Publish(new ToastRequestedEvent($"👤 新伙伴加入：{template.Name}"));
        return comp;
    }

    /// <summary>切换阵册预设 (0-2)。</summary>
    public void SwitchPreset(int index)
    {
        State.SwitchPreset(index);
    }

    /// <summary>将伙伴加入当前阵册。</summary>
    public bool AddToFormation(string instanceId)
    {
        if (!State.Companions.ContainsKey(instanceId)) return false;
        var formation = State.ActiveFormation;
        if (formation.Count >= 12) return false;
        formation.Add(instanceId);
        return true;
    }

    /// <summary>从阵册移除。</summary>
    public bool RemoveFromFormation(string instanceId)
    {
        var removed = State.ActiveFormation.Remove(instanceId);
        if (removed)
        {
        }

        return removed;
    }

    /// <summary>升资。</summary>
    public bool UpgradeQuality(string instanceId)
    {
        if (!State.Companions.TryGetValue(instanceId, out var c)) return false;
        var ok = c.UpgradeQuality();
        if (ok)
        {
            _session.Events.Publish(new ToastRequestedEvent($"✨ {c.Template.Name} 资质提升！"));
        }
        return ok;
    }

    /// <summary>记录图鉴。</summary>
    public void UnlockBestiary(string templateId)
    {
        State.UnlockBestiary(templateId);
    }
}
