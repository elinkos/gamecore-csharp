namespace Game.Core.Cultivation;

/// <summary>
/// 角色心魔状态。
/// 心魔由杀戮/修炼魔功/突破失败等积累，
/// 影响突破成功率，过高触发走火入魔甚至完全入魔。
/// </summary>
public sealed record CharacterHeartDemonState
{
    /// <summary>
    /// 心魔值，范围 0–100。
    /// </summary>
    public int Value { get; init; }

    /// <summary>
    /// 是否处于完全入魔状态（角色失控，化为NPC敌人）。
    /// </summary>
    public bool IsDemonized { get; init; }

    public CharacterHeartDemonState() { }

    public CharacterHeartDemonState(int value, bool isDemonized = false)
    {
        Value = Math.Clamp(value, 0, 100);
        IsDemonized = isDemonized;
    }
}
