namespace Game.Core.Persistence;

public sealed record BattleHistoryRecord(
    IReadOnlyList<BattleHistoryEntryRecord> Entries,
    long NextEntryNumber,
    long NextRunNumber);

public sealed record BattleHistoryEntryRecord(
    long EntryNumber,
    string RunId,
    ClockRecord Timestamp,
    string Kind,
    string Source,
    string Outcome,
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds,
    string? EncounterId,
    BattleHistorySettlementRecord? Settlement,
    BattleHistoryProjectionRecord? Projection,
    BattleHistorySessionSummaryRecord? Session = null);

public sealed record BattleHistorySessionSummaryRecord(
    int GridWidth,
    int GridHeight,
    string Topology,
    long Tick,
    long ActionCount,
    int EventCount,
    IReadOnlyList<BattleHistoryUnitSnapshotRecord> InitialUnits,
    IReadOnlyList<BattleHistoryUnitSnapshotRecord> FinalUnits,
    IReadOnlyList<BattleHistoryEventCountRecord> EventCounts,
    IReadOnlyList<BattleHistoryEventTraceRecord> EventTrace,
    IReadOnlyList<BattleHistoryCommandTraceRecord>? CommandTrace = null,
    int RandomSeed = 0);

public sealed record BattleHistoryCommandTraceRecord(
    long Index,
    long Tick,
    long ActionSerial,
    string Kind,
    string UnitId,
    int? SourceX,
    int? SourceY,
    int? TargetX,
    int? TargetY,
    string? TargetUnitId,
    string? SkillId,
    string? ResolvedSkillId,
    string? ItemId,
    IReadOnlyList<BattleHistoryCommandPathStepRecord> Path,
    int EventStartIndex,
    int EventCount,
    string? ReactionId = null,
    string? BattleObjectId = null);

public sealed record BattleHistoryCommandPathStepRecord(int X, int Y);

public sealed record BattleHistoryUnitSnapshotRecord(
    string UnitId,
    string CharacterId,
    string Name,
    int Team,
    int X,
    int Y,
    string Facing,
    int MaxHp,
    int Hp,
    int MaxMp,
    int Mp,
    int Rage,
    bool IsAlive,
    double ActionGauge,
    IReadOnlyList<string> BuffIds,
    bool IsGuarding = false,
    bool HasRetreated = false,
    string? SelectedReactionId = null);

public sealed record BattleHistoryEventCountRecord(
    string Kind,
    int Count);

public sealed record BattleHistoryEventTraceRecord(
    int Index,
    string Kind,
    string UnitId,
    string? Detail,
    string? Timing,
    string? SkillId,
    string? SkillName,
    int? Damage,
    bool IsCritical,
    int? RestoredHp,
    int? RestoredMp);

public sealed record BattleHistorySettlementRecord(
    int ExperiencePerMember,
    int Silver,
    int Gold,
    IReadOnlyList<BattleHistoryRewardDropRecord> Drops);

public sealed record BattleHistoryRewardDropRecord(
    string Kind,
    string ContentId,
    int Quantity,
    IReadOnlyList<BattleHistoryEquipmentAffixRollRecord> Rolls);

public sealed record BattleHistoryEquipmentAffixRollRecord(
    string Key,
    string Kind);

public sealed record BattleHistoryProjectionRecord(
    bool HasProjection,
    string? FlowType,
    string? FlowTargetId,
    string? JournalLog,
    int EffectCount);
