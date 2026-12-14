using Game.Core.Persistence;

namespace Game.Core.Model;

public static class BattleHistoryEntryKinds
{
    public const string Completion = "completion";
    public const string EncounterProjection = "encounter_projection";
}

public static class BattleHistorySources
{
    public const string Ordinary = "ordinary";
    public const string Generated = "generated";
    public const string Arena = "arena";
    public const string Zhenlongqiju = "zhenlongqiju";
    public const string Encounter = "encounter";
    public const string Story = "story";
}

public static class BattleHistoryRewardDropKinds
{
    public const string Stack = "stack";
    public const string Equipment = "equipment";
}

public sealed class BattleHistoryState
{
    private readonly List<BattleHistoryEntry> _entries = [];
    private long _nextEntryNumber = 1;
    private long _nextRunNumber = 1;

    public IReadOnlyList<BattleHistoryEntry> Entries => _entries;

    public static BattleHistoryState Restore(BattleHistoryRecord? record)
    {
        var state = new BattleHistoryState();
        if (record is null)
        {
            return state;
        }

        foreach (var entry in record.Entries)
        {
            state._entries.Add(BattleHistoryEntry.Restore(entry));
        }

        var nextFromEntries = state._entries.Count == 0
            ? 1
            : state._entries.Max(static entry => entry.EntryNumber) + 1;
        state._nextEntryNumber = Math.Max(record.NextEntryNumber, nextFromEntries);
        var nextRunFromEntries = state._entries
            .Select(static entry => TryParseRunNumber(entry.RunId, out var runNumber) ? runNumber + 1 : 1)
            .DefaultIfEmpty(1)
            .Max();
        state._nextRunNumber = Math.Max(record.NextRunNumber, nextRunFromEntries);
        return state;
    }

    public string CreateRunId() => $"battle_run_{_nextRunNumber++:D8}";

    public BattleHistoryEntry Append(
        ClockState clock,
        string runId,
        string kind,
        string source,
        string outcome,
        string battleId,
        IReadOnlyList<string> selectedCharacterIds,
        string? encounterId = null,
        BattleHistorySettlement? settlement = null,
        BattleHistoryProjection? projection = null,
        BattleHistorySessionSummary? session = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        ArgumentNullException.ThrowIfNull(selectedCharacterIds);

        var entry = new BattleHistoryEntry(
            EntryNumber: _nextEntryNumber++,
            RunId: runId.Trim(),
            Timestamp: new ClockRecord(clock.Year, clock.Month, clock.Day, clock.TimeSlot),
            Kind: kind.Trim(),
            Source: source.Trim(),
            Outcome: outcome.Trim(),
            BattleId: battleId.Trim(),
            SelectedCharacterIds: NormalizeIds(selectedCharacterIds),
            EncounterId: string.IsNullOrWhiteSpace(encounterId) ? null : encounterId.Trim(),
            Settlement: settlement,
            Projection: projection,
            Session: session);
        _entries.Add(entry);
        return entry;
    }

    public BattleHistoryRecord ToRecord() =>
        new(_entries.Select(static entry => entry.ToRecord()).ToArray(), _nextEntryNumber, _nextRunNumber);

    private static IReadOnlyList<string> NormalizeIds(IEnumerable<string> values) =>
        values
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => value.Trim())
            .ToArray();

    private static bool TryParseRunNumber(string runId, out long runNumber)
    {
        const string prefix = "battle_run_";
        runNumber = 0;
        return runId.StartsWith(prefix, StringComparison.Ordinal) &&
               long.TryParse(runId.AsSpan(prefix.Length), out runNumber) &&
               runNumber > 0;
    }
}

public sealed record BattleHistoryEntry(
    long EntryNumber,
    string RunId,
    ClockRecord Timestamp,
    string Kind,
    string Source,
    string Outcome,
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds,
    string? EncounterId,
    BattleHistorySettlement? Settlement,
    BattleHistoryProjection? Projection,
    BattleHistorySessionSummary? Session)
{
    public static BattleHistoryEntry Restore(BattleHistoryEntryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(record.Timestamp);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.EntryNumber, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.RunId);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Source);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.BattleId);

        return new BattleHistoryEntry(
            record.EntryNumber,
            record.RunId,
            record.Timestamp,
            record.Kind,
            record.Source,
            record.Outcome,
            record.BattleId,
            record.SelectedCharacterIds.ToArray(),
            record.EncounterId,
            record.Settlement is null ? null : BattleHistorySettlement.Restore(record.Settlement),
            record.Projection is null ? null : BattleHistoryProjection.Restore(record.Projection),
            record.Session is null ? null : BattleHistorySessionSummary.Restore(record.Session));
    }

    public BattleHistoryEntryRecord ToRecord() =>
        new(
            EntryNumber,
            RunId,
            Timestamp,
            Kind,
            Source,
            Outcome,
            BattleId,
            SelectedCharacterIds.ToArray(),
            EncounterId,
            Settlement?.ToRecord(),
            Projection?.ToRecord(),
            Session?.ToRecord());
}

public sealed record BattleHistorySessionSummary(
    int GridWidth,
    int GridHeight,
    string Topology,
    long Tick,
    long ActionCount,
    int EventCount,
    IReadOnlyList<BattleHistoryUnitSnapshot> InitialUnits,
    IReadOnlyList<BattleHistoryUnitSnapshot> FinalUnits,
    IReadOnlyList<BattleHistoryEventCount> EventCounts,
    IReadOnlyList<BattleHistoryEventTrace> EventTrace,
    IReadOnlyList<BattleHistoryCommandTrace> CommandTrace,
    int RandomSeed = 0)
{
    public BattleHistorySessionSummary(
        int GridWidth,
        int GridHeight,
        string Topology,
        long Tick,
        long ActionCount,
        int EventCount,
        IReadOnlyList<BattleHistoryUnitSnapshot> InitialUnits,
        IReadOnlyList<BattleHistoryUnitSnapshot> FinalUnits,
        IReadOnlyList<BattleHistoryEventCount> EventCounts,
        IReadOnlyList<BattleHistoryEventTrace> EventTrace)
        : this(
            GridWidth,
            GridHeight,
            Topology,
            Tick,
            ActionCount,
            EventCount,
            InitialUnits,
            FinalUnits,
            EventCounts,
            EventTrace,
            [],
            RandomSeed: 0)
    {
    }

    public static BattleHistorySessionSummary Restore(BattleHistorySessionSummaryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.GridWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.GridHeight, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Topology);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Tick);
        ArgumentOutOfRangeException.ThrowIfNegative(record.ActionCount);
        ArgumentOutOfRangeException.ThrowIfNegative(record.EventCount);

        return new BattleHistorySessionSummary(
            record.GridWidth,
            record.GridHeight,
            record.Topology.Trim(),
            record.Tick,
            record.ActionCount,
            record.EventCount,
            record.InitialUnits.Select(static unit => BattleHistoryUnitSnapshot.Restore(unit)).ToArray(),
            record.FinalUnits.Select(static unit => BattleHistoryUnitSnapshot.Restore(unit)).ToArray(),
            record.EventCounts.Select(static count => BattleHistoryEventCount.Restore(count)).ToArray(),
            record.EventTrace.Select(static trace => BattleHistoryEventTrace.Restore(trace)).ToArray(),
            (record.CommandTrace ?? [])
                .Select(static trace => BattleHistoryCommandTrace.Restore(trace))
                .ToArray(),
            record.RandomSeed);
    }

    public BattleHistorySessionSummaryRecord ToRecord() =>
        new(
            GridWidth,
            GridHeight,
            Topology,
            Tick,
            ActionCount,
            EventCount,
            InitialUnits.Select(static unit => unit.ToRecord()).ToArray(),
            FinalUnits.Select(static unit => unit.ToRecord()).ToArray(),
            EventCounts.Select(static count => count.ToRecord()).ToArray(),
            EventTrace.Select(static trace => trace.ToRecord()).ToArray(),
            CommandTrace.Select(static trace => trace.ToRecord()).ToArray(),
            RandomSeed);
}

public sealed record BattleHistoryCommandTrace(
    long Index,
    long Tick,
    long ActionSerial,
    string Kind,
    string UnitId,
    GridPosition? SourcePosition,
    GridPosition? TargetPosition,
    string? TargetUnitId,
    string? SkillId,
    string? ResolvedSkillId,
    string? ItemId,
    IReadOnlyList<GridPosition> Path,
    int EventStartIndex,
    int EventCount,
    string? ReactionId = null,
    string? BattleObjectId = null)
{
    public static BattleHistoryCommandTrace Restore(BattleHistoryCommandTraceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.Index, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Tick);
        ArgumentOutOfRangeException.ThrowIfNegative(record.ActionSerial);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.UnitId);
        ArgumentOutOfRangeException.ThrowIfNegative(record.EventStartIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(record.EventCount);

        return new BattleHistoryCommandTrace(
            record.Index,
            record.Tick,
            record.ActionSerial,
            record.Kind.Trim(),
            record.UnitId.Trim(),
            RestorePosition(record.SourceX, record.SourceY),
            RestorePosition(record.TargetX, record.TargetY),
            NormalizeOptional(record.TargetUnitId),
            NormalizeOptional(record.SkillId),
            NormalizeOptional(record.ResolvedSkillId),
            NormalizeOptional(record.ItemId),
            record.Path.Select(static step => new GridPosition(step.X, step.Y)).ToArray(),
            record.EventStartIndex,
            record.EventCount,
            NormalizeOptional(record.ReactionId),
            NormalizeOptional(record.BattleObjectId));
    }

    public BattleHistoryCommandTraceRecord ToRecord() =>
        new(
            Index,
            Tick,
            ActionSerial,
            Kind,
            UnitId,
            SourcePosition?.X,
            SourcePosition?.Y,
            TargetPosition?.X,
            TargetPosition?.Y,
            TargetUnitId,
            SkillId,
            ResolvedSkillId,
            ItemId,
            Path.Select(static position => new BattleHistoryCommandPathStepRecord(position.X, position.Y)).ToArray(),
            EventStartIndex,
            EventCount,
            ReactionId,
            BattleObjectId);

    private static GridPosition? RestorePosition(int? x, int? y) =>
        x is null && y is null
            ? null
            : x is not null && y is not null
                ? new GridPosition(x.Value, y.Value)
                : throw new InvalidOperationException("Battle command position must contain both X and Y.");

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record BattleHistoryUnitSnapshot(
    string UnitId,
    string CharacterId,
    string Name,
    int Team,
    GridPosition Position,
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
    string? SelectedReactionId = null)
{
    public static BattleHistoryUnitSnapshot Restore(BattleHistoryUnitSnapshotRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.UnitId);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.CharacterId);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Facing);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.MaxHp, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Hp);
        ArgumentOutOfRangeException.ThrowIfNegative(record.MaxMp);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Mp);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Rage);
        ArgumentOutOfRangeException.ThrowIfNegative(record.ActionGauge);

        return new BattleHistoryUnitSnapshot(
            record.UnitId.Trim(),
            record.CharacterId.Trim(),
            string.IsNullOrWhiteSpace(record.Name) ? record.CharacterId.Trim() : record.Name.Trim(),
            record.Team,
            new GridPosition(record.X, record.Y),
            record.Facing.Trim(),
            record.MaxHp,
            Math.Min(record.Hp, record.MaxHp),
            record.MaxMp,
            Math.Min(record.Mp, record.MaxMp),
            record.Rage,
            record.IsAlive,
            record.ActionGauge,
            record.BuffIds
                .Where(static buffId => !string.IsNullOrWhiteSpace(buffId))
                .Select(static buffId => buffId.Trim())
                .ToArray(),
            record.IsGuarding,
            record.HasRetreated,
            NormalizeOptional(record.SelectedReactionId));
    }

    public BattleHistoryUnitSnapshotRecord ToRecord() =>
        new(
            UnitId,
            CharacterId,
            Name,
            Team,
            Position.X,
            Position.Y,
            Facing,
            MaxHp,
            Hp,
            MaxMp,
            Mp,
            Rage,
            IsAlive,
            ActionGauge,
            BuffIds.ToArray(),
            IsGuarding,
            HasRetreated,
            SelectedReactionId);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record BattleHistoryEventCount(
    string Kind,
    int Count)
{
    public static BattleHistoryEventCount Restore(BattleHistoryEventCountRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Count);

        return new BattleHistoryEventCount(record.Kind.Trim(), record.Count);
    }

    public BattleHistoryEventCountRecord ToRecord() => new(Kind, Count);
}

public sealed record BattleHistoryEventTrace(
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
    int? RestoredMp)
{
    public static BattleHistoryEventTrace Restore(BattleHistoryEventTraceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfLessThan(record.Index, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.UnitId);
        if (record.Damage is { } damage)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(damage);
        }

        if (record.RestoredHp is { } restoredHp)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(restoredHp);
        }

        if (record.RestoredMp is { } restoredMp)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(restoredMp);
        }

        return new BattleHistoryEventTrace(
            record.Index,
            record.Kind.Trim(),
            record.UnitId.Trim(),
            NormalizeOptional(record.Detail),
            NormalizeOptional(record.Timing),
            NormalizeOptional(record.SkillId),
            NormalizeOptional(record.SkillName),
            record.Damage,
            record.IsCritical,
            record.RestoredHp,
            record.RestoredMp);
    }

    public BattleHistoryEventTraceRecord ToRecord() =>
        new(
            Index,
            Kind,
            UnitId,
            Detail,
            Timing,
            SkillId,
            SkillName,
            Damage,
            IsCritical,
            RestoredHp,
            RestoredMp);

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record BattleHistorySettlement(
    int ExperiencePerMember,
    int Silver,
    int Gold,
    IReadOnlyList<BattleHistoryRewardDrop> Drops)
{
    public static BattleHistorySettlement Restore(BattleHistorySettlementRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfNegative(record.ExperiencePerMember);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Silver);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Gold);

        return new BattleHistorySettlement(
            record.ExperiencePerMember,
            record.Silver,
            record.Gold,
            record.Drops.Select(static drop => BattleHistoryRewardDrop.Restore(drop)).ToArray());
    }

    public BattleHistorySettlementRecord ToRecord() =>
        new(
            ExperiencePerMember,
            Silver,
            Gold,
            Drops.Select(static drop => drop.ToRecord()).ToArray());
}

public sealed record BattleHistoryRewardDrop(
    string Kind,
    string ContentId,
    int Quantity,
    IReadOnlyList<BattleHistoryEquipmentAffixRoll> Rolls)
{
    public static BattleHistoryRewardDrop Restore(BattleHistoryRewardDropRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.ContentId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(record.Quantity);

        return new BattleHistoryRewardDrop(
            record.Kind,
            record.ContentId,
            record.Quantity,
            record.Rolls.Select(static roll => BattleHistoryEquipmentAffixRoll.Restore(roll)).ToArray());
    }

    public BattleHistoryRewardDropRecord ToRecord() =>
        new(
            Kind,
            ContentId,
            Quantity,
            Rolls.Select(static roll => roll.ToRecord()).ToArray());
}

public sealed record BattleHistoryEquipmentAffixRoll(
    string Key,
    string Kind)
{
    public static BattleHistoryEquipmentAffixRoll Restore(BattleHistoryEquipmentAffixRollRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Key);
        ArgumentException.ThrowIfNullOrWhiteSpace(record.Kind);

        return new BattleHistoryEquipmentAffixRoll(record.Key, record.Kind);
    }

    public BattleHistoryEquipmentAffixRollRecord ToRecord() => new(Key, Kind);
}

public sealed record BattleHistoryProjection(
    bool HasProjection,
    string? FlowType,
    string? FlowTargetId,
    string? JournalLog,
    int EffectCount)
{
    public static BattleHistoryProjection Restore(BattleHistoryProjectionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfNegative(record.EffectCount);

        return new BattleHistoryProjection(
            record.HasProjection,
            record.FlowType,
            record.FlowTargetId,
            record.JournalLog,
            record.EffectCount);
    }

    public BattleHistoryProjectionRecord ToRecord() =>
        new(HasProjection, FlowType, FlowTargetId, JournalLog, EffectCount);
}
