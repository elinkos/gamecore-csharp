using Game.Core.Affix;

namespace Game.Core.Battle;

public sealed record BattleEvent(
    BattleEventKind Kind,
    string UnitId,
    HookTiming? Timing = null,
    IReadOnlyList<string>? HookLabels = null,
    string? Detail = null,
    BattleSpeechCue? Speech = null,
    BattleSkillCastInfo? SkillCast = null,
    BattleDamageEvent? Damage = null,
    BattleRestRecovery? Rest = null,
    BattleResourceChange? Resource = null);

public sealed record BattleSpeechCue(string Text);

public sealed record BattleDamageEvent(
    int Amount,
    bool IsCritical = false,
    string? SourceUnitId = null);

public sealed record BattleResourceChange(
    string Resource,
    int Delta,
    int Current,
    string? SourceUnitId = null);

public static class BattleResourceKinds
{
    public const string Hp = "hp";
    public const string Mp = "mp";
    public const string Rage = "rage";
}

public enum BattleEventKind
{
    ActionStarted,
    Moved,
    MovementRolledBack,
    SkillCast,
    Damaged,
    ItemUsed,
    Rested,
    Waited,
    Guarded,
    ReactionSelected,
    ReactionTriggered,
    ChainTriggered,
    Retreated,
    BattleObjectInteracted,
    BattleFieldTriggered,
    ActionEnded,
    BuffApplied,
    BuffRemoved,
    HooksTriggered,
    Healed,
    MpDamaged,
    RageChanged,
    SpeechRequested,
    BattleEnded,
    ResourceChanged,
    UnitDefeated,
    UnitKilled,
}
