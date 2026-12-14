using System.Text.Json.Serialization;
using Game.Core.Model;
using Game.Core.Battle;

namespace Game.Core.Definitions;

public sealed record BattleDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public required string MapId { get; set; }

    public string? Music { get; set; }

    public BattleFieldDefinition Field { get; set; } = new();

    public BattleCompletionDefinition Completion { get; set; } = new();

    public IReadOnlyList<string> RequiredCharacterIds { get; set; } = [];

    public IReadOnlyList<BattleParticipantDefinition> Participants { get; set; } = [];

    public IReadOnlyList<BattleRandomParticipantDefinition> RandomParticipants { get; set; } = [];

    public IReadOnlyList<BattleReactionDefinition> Reactions { get; set; } = [];

    public IReadOnlyList<BattleChainRuleDefinition> Chains { get; set; } = [];
}

public sealed record BattleReactionDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = "";

    public string Timing { get; set; } = BattleReactionTimings.AfterDamageTaken;

    public int Priority { get; set; }

    public int Chance { get; set; } = 100;

    public int MaxTriggersPerBattle { get; set; } = 1;

    public int? RequiredTeam { get; set; }

    public int? MaxDistance { get; set; }

    public bool ClearSelectionOnTrigger { get; set; } = true;

    public IReadOnlyList<BattleEffectDefinition> Effects { get; set; } = [];
}

public static class BattleReactionTimings
{
    public const string AfterDamageTaken = "after_damage_taken";

    public static string Normalize(string? timing) =>
        string.IsNullOrWhiteSpace(timing)
            ? string.Empty
            : timing.Trim().ToLowerInvariant();

    public static bool IsKnown(string? timing) =>
        Normalize(timing) is AfterDamageTaken;
}

public sealed record BattleChainRuleDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = "";

    public string Kind { get; set; } = BattleChainKinds.Custom;

    public string Timing { get; set; } = BattleChainTimings.AfterSkillHit;

    public int Priority { get; set; }

    public int Chance { get; set; } = 100;

    public int MaxTriggersPerBattle { get; set; } = 1;

    public int MaxTriggersPerAction { get; set; } = 1;

    public int MaxDepth { get; set; } = 4;

    public int? RequiredSourceTeam { get; set; }

    public int? RequiredTargetTeam { get; set; }

    public int? MaxDistance { get; set; }

    public BattleChainActorSelectorDefinition Actor { get; set; } = new SourceBattleChainActorSelectorDefinition();

    public BattleChainTargetSelectorDefinition Target { get; set; } = new TriggerTargetBattleChainTargetSelectorDefinition();

    public BattleChainSkillHitDefinition? SkillHit { get; set; }

    public IReadOnlyList<BattleEffectDefinition> Effects { get; set; } = [];

    public IReadOnlyList<BattleChainConditionDefinition> Conditions { get; set; } = [];
}

public static class BattleChainKinds
{
    public const string Custom = "custom";
    public const string FollowUp = "follow_up";
    public const string Combo = "combo";
    public const string CoAttack = "co_attack";
    public const string Assist = "assist";

    public static string Normalize(string? kind) =>
        string.IsNullOrWhiteSpace(kind)
            ? Custom
            : kind.Trim().ToLowerInvariant();

    public static bool IsKnown(string? kind) =>
        Normalize(kind) is Custom or FollowUp or Combo or CoAttack or Assist;
}

public static class BattleChainTimings
{
    public const string AfterSkillHit = "after_skill_hit";
    public const string AfterSkillCast = "after_skill_cast";
    public const string AfterDamageTaken = "after_damage_taken";

    public static string Normalize(string? timing) =>
        string.IsNullOrWhiteSpace(timing)
            ? string.Empty
            : timing.Trim().ToLowerInvariant();

    public static bool IsKnown(string? timing) =>
        Normalize(timing) is AfterSkillHit or AfterSkillCast or AfterDamageTaken;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SourceBattleChainActorSelectorDefinition), "source")]
[JsonDerivedType(typeof(TargetBattleChainActorSelectorDefinition), "target")]
[JsonDerivedType(typeof(NearbyAlliesOfSourceBattleChainActorSelectorDefinition), "nearby_allies_of_source")]
[JsonDerivedType(typeof(NearbyAlliesOfTargetBattleChainActorSelectorDefinition), "nearby_allies_of_target")]
[JsonDerivedType(typeof(CharacterBattleChainActorSelectorDefinition), "character")]
public abstract record BattleChainActorSelectorDefinition;

public sealed record SourceBattleChainActorSelectorDefinition : BattleChainActorSelectorDefinition;

public sealed record TargetBattleChainActorSelectorDefinition : BattleChainActorSelectorDefinition;

public sealed record NearbyAlliesOfSourceBattleChainActorSelectorDefinition(
    int Radius,
    bool IncludeSource = false) : BattleChainActorSelectorDefinition;

public sealed record NearbyAlliesOfTargetBattleChainActorSelectorDefinition(
    int Radius,
    bool IncludeTarget = false) : BattleChainActorSelectorDefinition;

public sealed record CharacterBattleChainActorSelectorDefinition(
    IReadOnlyList<string> CharacterIds,
    int? Team = null,
    int? RadiusFromSource = null,
    int? RadiusFromTarget = null) : BattleChainActorSelectorDefinition;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TriggerSourceBattleChainTargetSelectorDefinition), "trigger_source")]
[JsonDerivedType(typeof(TriggerTargetBattleChainTargetSelectorDefinition), "trigger_target")]
[JsonDerivedType(typeof(TriggerTargetsBattleChainTargetSelectorDefinition), "trigger_targets")]
[JsonDerivedType(typeof(ActorBattleChainTargetSelectorDefinition), "actor")]
[JsonDerivedType(typeof(AllEnemiesOfActorBattleChainTargetSelectorDefinition), "all_enemies_of_actor")]
[JsonDerivedType(typeof(NearbyEnemiesOfActorBattleChainTargetSelectorDefinition), "nearby_enemies_of_actor")]
public abstract record BattleChainTargetSelectorDefinition;

public sealed record TriggerSourceBattleChainTargetSelectorDefinition : BattleChainTargetSelectorDefinition;

public sealed record TriggerTargetBattleChainTargetSelectorDefinition : BattleChainTargetSelectorDefinition;

public sealed record TriggerTargetsBattleChainTargetSelectorDefinition : BattleChainTargetSelectorDefinition;

public sealed record ActorBattleChainTargetSelectorDefinition : BattleChainTargetSelectorDefinition;

public sealed record AllEnemiesOfActorBattleChainTargetSelectorDefinition : BattleChainTargetSelectorDefinition;

public sealed record NearbyEnemiesOfActorBattleChainTargetSelectorDefinition(
    int Radius) : BattleChainTargetSelectorDefinition;

public sealed record BattleChainSkillHitDefinition
{
    public string? SkillId { get; set; }

    public int HitCount { get; set; } = 1;

    public double DamageMultiplier { get; set; } = 1d;

    public bool ApplyBuffs { get; set; }

    public bool GainRage { get; set; }

    public bool TriggerNestedChains { get; set; } = true;

    public bool RequireSkillAvailable { get; set; }

    public bool ConsumeResources { get; set; }

    public bool ApplyCooldown { get; set; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(DamagePositiveBattleChainConditionDefinition), "damage_positive")]
[JsonDerivedType(typeof(SkillIdBattleChainConditionDefinition), "skill_id")]
[JsonDerivedType(typeof(ActorHpRatioBattleChainConditionDefinition), "actor_hp_ratio")]
[JsonDerivedType(typeof(ActorEffectiveTalentBattleChainConditionDefinition), "actor_effective_talent")]
[JsonDerivedType(typeof(ActorSelectableSkillBattleChainConditionDefinition), "actor_selectable_skill")]
public abstract record BattleChainConditionDefinition;

public sealed record DamagePositiveBattleChainConditionDefinition : BattleChainConditionDefinition;

public sealed record SkillIdBattleChainConditionDefinition(
    IReadOnlyList<string> SkillIds) : BattleChainConditionDefinition;

public sealed record ActorHpRatioBattleChainConditionDefinition(
    double? MinInclusive = null,
    double? MinExclusive = null,
    double? MaxInclusive = null,
    double? MaxExclusive = null) : BattleChainConditionDefinition;

public sealed record ActorEffectiveTalentBattleChainConditionDefinition(
    IReadOnlyList<string> TalentIds) : BattleChainConditionDefinition;

public sealed record ActorSelectableSkillBattleChainConditionDefinition(
    IReadOnlyList<string> SkillIds) : BattleChainConditionDefinition;

public sealed record BattleFieldDefinition
{
    public const int DefaultWidth = 11;
    public const int DefaultHeight = 4;

    public int Width { get; set; } = DefaultWidth;

    public int Height { get; set; } = DefaultHeight;

    public string Topology { get; set; } = BattleGridTopologyIds.HexPointy;

    public IReadOnlyList<GridPosition> Blocked { get; set; } = [];

    public BattleMovementRuleDefinition Movement { get; set; } = new();

    public IReadOnlyList<BattleFieldCellDefinition> Cells { get; set; } = [];

    public IReadOnlyList<BattleFieldObjectDefinition> Objects { get; set; } = [];

    public IReadOnlyList<BattleFieldTriggerDefinition> Triggers { get; set; } = [];
}

public sealed record BattleMovementRuleDefinition
{
    public int DefaultMoveCost { get; set; } = 1;

    public int EnemyZoneOfControlExtraCost { get; set; } = 1;
}

public sealed record BattleFieldCellDefinition
{
    public required GridPosition Position { get; set; }

    public bool? Walkable { get; set; }

    public int? MoveCost { get; set; }

    public IReadOnlyList<string> Tags { get; set; } = [];
}

public sealed record BattleFieldObjectDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = "";

    public required GridPosition Position { get; set; }

    public bool BlocksMovement { get; set; } = true;

    public bool Interactable { get; set; }

    public int InteractionRange { get; set; } = 1;

    public bool ConsumeMainAction { get; set; } = true;

    public bool SingleUse { get; set; } = true;

    public IReadOnlyList<string> Tags { get; set; } = [];

    public IReadOnlyList<BattleEffectDefinition> Effects { get; set; } = [];
}

public sealed record BattleFieldTriggerDefinition
{
    public required string Id { get; set; }

    public string Name { get; set; } = "";

    public string Timing { get; set; } = BattleFieldTriggerTimings.OnEnter;

    public GridPosition? Position { get; set; }

    public int Radius { get; set; }

    public int? Team { get; set; }

    public bool SingleUse { get; set; }

    public IReadOnlyList<string> Tags { get; set; } = [];

    public IReadOnlyList<BattleEffectDefinition> Effects { get; set; } = [];
}

public static class BattleFieldTriggerTimings
{
    public const string OnEnter = "on_enter";
    public const string ActionStart = "action_start";
    public const string ActionEnd = "action_end";

    public static string Normalize(string? timing) =>
        string.IsNullOrWhiteSpace(timing)
            ? string.Empty
            : timing.Trim().ToLowerInvariant();

    public static bool IsKnown(string? timing) =>
        Normalize(timing) is OnEnter or ActionStart or ActionEnd;
}

public sealed record BattleCompletionDefinition
{
    public IReadOnlyList<BattleCompletionConditionDefinition> WinConditions { get; set; } =
    [
        new BattleCompletionConditionDefinition
        {
            Kind = BattleCompletionConditionKinds.AllEnemiesDefeated,
        },
    ];

    public IReadOnlyList<BattleCompletionConditionDefinition> LoseConditions { get; set; } =
    [
        new BattleCompletionConditionDefinition
        {
            Kind = BattleCompletionConditionKinds.PlayerTeamDefeated,
        },
    ];

    public int? MaxActionCount { get; set; }

    public string TimeoutOutcome { get; set; } = BattleResultProjectionOutcomes.Timeout;
}

public sealed record BattleCompletionConditionDefinition
{
    public string Kind { get; set; } = BattleCompletionConditionKinds.TeamDefeated;

    public int? Team { get; set; }

    public string? CharacterId { get; set; }

    public string? UnitId { get; set; }

    public GridPosition? Position { get; set; }

    public int? Radius { get; set; }

    public int? ActionCount { get; set; }
}

public static class BattleCompletionConditionKinds
{
    public const string AllEnemiesDefeated = "all_enemies_defeated";
    public const string PlayerTeamDefeated = "player_team_defeated";
    public const string TeamDefeated = "team_defeated";
    public const string TeamAlive = "team_alive";
    public const string CharacterDefeated = "character_defeated";
    public const string CharacterAlive = "character_alive";
    public const string UnitDefeated = "unit_defeated";
    public const string UnitAlive = "unit_alive";
    public const string CharacterReachedPosition = "character_reached_position";
    public const string UnitReachedPosition = "unit_reached_position";
    public const string TeamAnyReachedPosition = "team_any_reached_position";
    public const string TeamAllReachedPosition = "team_all_reached_position";
    public const string ActionCountReached = "action_count_reached";

    public static string Normalize(string? kind) =>
        string.IsNullOrWhiteSpace(kind)
            ? ""
            : kind.Trim().ToLowerInvariant();

    public static bool IsKnown(string? kind) =>
        Normalize(kind) is
            AllEnemiesDefeated or
            PlayerTeamDefeated or
            TeamDefeated or
            TeamAlive or
            CharacterDefeated or
            CharacterAlive or
            UnitDefeated or
            UnitAlive or
            CharacterReachedPosition or
            UnitReachedPosition or
            TeamAnyReachedPosition or
            TeamAllReachedPosition or
            ActionCountReached;
}

public sealed record BattleParticipantDefinition
{
    public string? UnitId { get; set; }

    public required GridPosition Position { get; set; }

    public int Team { get; set; }

    public int Facing { get; set; }

    public string? AiProfileId { get; set; }

    public string? CharacterId { get; set; }

    public int? PartyIndex { get; set; }
}

public sealed record BattleRandomParticipantDefinition
{
    public string? UnitId { get; set; }

    public required GridPosition Position { get; set; }

    public int Team { get; set; } = 2;

    public int Facing { get; set; }

    public string? Name { get; set; }

    public int Tier { get; set; }

    public string? Model { get; set; }

    public string? AiProfileId { get; set; }

    public bool Boss { get; set; }
}
