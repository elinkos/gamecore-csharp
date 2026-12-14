using System.Text.Json.Serialization;

namespace Game.Core.Mount;

/// <summary>
/// 坐骑品质。
/// </summary>
public enum MountQuality
{
    Common,    // 普通
    Uncommon,  // 优良
    Rare,      // 非凡
    Epic,      // 史诗
    Legendary, // 传说
    Mythic,    // 神话
    Divine,    // 仙兽
}

/// <summary>
/// 坐骑种类。
/// </summary>
public enum MountKind
{
    Horse,    // 马类
    Tiger,    // 虎类
    Wolf,     // 狼类
    Bird,     // 飞禽
    Dragon,   // 龙类
    Beast,    // 灵兽
}

/// <summary>
/// 坐骑定义。
/// </summary>
public sealed record MountDefinition(
    string Id,
    string Name,
    string Description,
    MountKind Kind,
    MountQuality Quality,
    double SpeedBonus,       // 速度加成 (0.0-2.0)
    int Stamina,             // 耐力上限
    IReadOnlyList<string>? Skills = null);

/// <summary>
/// 坐骑实例（运行时）。
/// </summary>
public sealed class MountInstance
{
    public string InstanceId { get; }
    public MountDefinition Definition { get; }

    [JsonInclude]
    public int Level { get; private set; } = 1;

    [JsonInclude]
    public int Experience { get; private set; }

    [JsonInclude]
    public int Loyalty { get; private set; } = 50;   // 忠诚度 0-100

    [JsonInclude]
    public int StaminaCurrent { get; private set; }   // 当前耐力

    [JsonInclude]
    public string? OwnerId { get; private set; }

    [JsonInclude]
    public bool IsActive { get; private set; }

    [JsonConstructor]
    public MountInstance(string instanceId, MountDefinition definition)
    {
        InstanceId = instanceId;
        Definition = definition;
        StaminaCurrent = definition.Stamina;
    }

    public void BindTo(string characterId) => OwnerId = characterId;
    public void SetActive(bool active) => IsActive = active;

    public void AddExperience(int amount)
    {
        Experience += amount;
        while (Experience >= Level * 100)
        {
            Experience -= Level * 100;
            Level++;
        }
    }

    public void AddLoyalty(int amount) =>
        Loyalty = Math.Clamp(Loyalty + amount, 0, 100);

    public void ConsumeStamina(int amount) =>
        StaminaCurrent = Math.Max(0, StaminaCurrent - amount);

    public void RestStamina(int amount) =>
        StaminaCurrent = Math.Min(Definition.Stamina, StaminaCurrent + amount);

    public static MountInstance Restore(
        string instanceId,
        MountDefinition definition,
        int level,
        int experience,
        int loyalty,
        int staminaCurrent,
        string? ownerId,
        bool isActive) =>
        new(instanceId, definition)
        {
            Level = level,
            Experience = experience,
            Loyalty = loyalty,
            StaminaCurrent = staminaCurrent,
            OwnerId = ownerId,
            IsActive = isActive,
        };
}

/// <summary>
/// 坐骑仓库（持久化）。
/// </summary>
public sealed class MountStable
{
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, MountInstance> Mounts { get; } = new();

    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, string> ActiveMountIds { get; } = new(); // charId → mountId

    public int StableLevel { get; set; } = 1;

    public int MaxMounts => StableLevel switch
    {
        1 => 3, 2 => 5, 3 => 8, 4 => 12, 5 => 20, _ => 3
    };

    public void AddMount(MountInstance mount) => Mounts[mount.InstanceId] = mount;

    public bool MountCharacter(string mountId, string characterId)
    {
        if (!Mounts.ContainsKey(mountId)) return false;
        ActiveMountIds[characterId] = mountId;
        return true;
    }

    public void Dismount(string characterId) =>
        ActiveMountIds.Remove(characterId);
}
