using Game.Core.Artifact;

namespace Game.Application;

/// <summary>
/// 法宝服务。
/// 对应设计文档 04_装备法宝/法宝系统.md。
/// </summary>
public sealed class ArtifactService
{
    private readonly GameSession _session;

    public ArtifactService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private ArtifactInventory Inventory => _session.State.Artifacts;

    /// <summary>
    /// 获取法宝，并绑定到角色。
    /// </summary>
    public ArtifactInstance AcquireArtifact(ArtifactDefinition definition, string bindToCharacterId)
    {
        var id = $"artifact_{Guid.NewGuid():N}";
        var instance = new ArtifactInstance(id, definition);
        instance.BindTo(bindToCharacterId);
        Inventory.AddArtifact(instance);

        _session.Events.Publish(new ToastRequestedEvent(
            $"✨ 获得法宝：{definition.Name}！"));

        return instance;
    }

    /// <summary>
    /// 装备法宝到角色。
    /// </summary>
    public bool EquipArtifact(string artifactId, string characterId)
    {
        var equipped = Inventory.EquipTo(artifactId, characterId);
        if (equipped)
        {
        }

        return equipped;
    }

    /// <summary>
    /// 卸下角色法宝。
    /// </summary>
    public void UnequipArtifact(string characterId)
    {
        Inventory.Unequip(characterId);
    }

    /// <summary>
    /// 提升法宝契合度。
    /// </summary>
    public void IncreaseSynergy(string artifactId, double amount)
    {
        if (Inventory.Artifacts.TryGetValue(artifactId, out var artifact))
        {
            artifact.AddSynergy(amount);
        }
    }
}
