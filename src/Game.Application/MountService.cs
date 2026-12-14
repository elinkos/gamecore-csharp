using Game.Core.Mount;

namespace Game.Application;

/// <summary>
/// 坐骑服务。
/// 对应设计文档 08_生活技能/坐骑系统.md。
/// </summary>
public sealed class MountService
{
    private readonly GameSession _session;

    public MountService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private MountStable Stable => _session.State.Mounts;

    /// <summary>获得坐骑。</summary>
    public MountInstance AcquireMount(MountDefinition def)
    {
        var id = $"mount_{Guid.NewGuid():N}";
        var mount = new MountInstance(id, def);
        Stable.AddMount(mount);
        _session.Events.Publish(new ToastRequestedEvent($"获得坐骑：{def.Name}"));
        return mount;
    }

    /// <summary>骑乘（mountId must be owned, characterId gets it equipped）。</summary>
    public bool Ride(string mountId, string characterId)
    {
        var riding = Stable.MountCharacter(mountId, characterId);
        if (riding)
        {
        }

        return riding;
    }

    /// <summary>下马。</summary>
    public void Dismount(string characterId)
    {
        Stable.Dismount(characterId);
    }

    /// <summary>喂食加经验+忠诚。</summary>
    public void Feed(string mountId, int exp, int loyalty)
    {
        if (!Stable.Mounts.TryGetValue(mountId, out var mount)) return;
        mount.AddExperience(exp);
        mount.AddLoyalty(loyalty);
    }

    /// <summary>速度加成（有骑乘时）。</summary>
    public double GetSpeedBonus(string characterId)
    {
        if (!Stable.ActiveMountIds.TryGetValue(characterId, out var mountId)
            || !Stable.Mounts.TryGetValue(mountId, out var mount))
            return 0.0;
        return mount.Definition.SpeedBonus * (1.0 + (mount.Level - 1) * 0.02);
    }

    /// <summary>马厩升级。</summary>
    public bool UpgradeStable()
    {
        if (Stable.StableLevel >= 5) return false;
        Stable.StableLevel++;
        _session.Events.Publish(new ToastRequestedEvent($"马厩升级到 {Stable.StableLevel} 级"));
        return true;
    }
}
