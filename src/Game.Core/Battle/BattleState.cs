using Game.Core.Model;
using Game.Foundation.Abstractions;
using Game.Foundation.Engine;
using Game.Core.Definitions;

namespace Game.Core.Battle;

public sealed class BattleState
{
    private readonly List<BattleUnit> _units;
    private readonly List<BattleObject> _objects;
    private readonly List<BattleFieldTrigger> _triggers;
    private readonly List<BattleEvent> _events = [];
    private readonly List<BattleCommandTraceEntry> _commandTrace = [];

    public BattleState(
        BattleGrid grid,
        IEnumerable<BattleUnit> units,
        IEnumerable<BattleObject>? objects = null,
        IEnumerable<BattleFieldTrigger>? triggers = null,
        int randomSeed = 0,
        IRandomService? random = null,
        BattleCompletionDefinition? completion = null,
        int playerTeam = 1)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(units);

        Grid = grid;
        RandomSeed = randomSeed;
        Random = random ?? new DeterministicRandomService(randomSeed);
        Completion = completion;
        PlayerTeam = playerTeam;
        _units = units.ToList();
        _objects = objects?.ToList() ?? [];
        _triggers = triggers?.ToList() ?? [];
        if (_units.Count == 0)
        {
            throw new ArgumentException("Battle must contain at least one unit.", nameof(units));
        }

        foreach (var unit in _units)
        {
            if (!Grid.IsWalkable(unit.Position))
            {
                throw new InvalidOperationException($"Unit '{unit.Id}' starts on an invalid cell '{unit.Position}'.");
            }
        }

        foreach (var battleObject in _objects)
        {
            if (!Grid.IsWalkable(battleObject.Position))
            {
                throw new InvalidOperationException($"Battle object '{battleObject.Id}' starts on an invalid cell '{battleObject.Position}'.");
            }
        }

        foreach (var trigger in _triggers)
        {
            if (trigger.Position is { } position && !Grid.IsWalkable(position))
            {
                throw new InvalidOperationException($"Battle trigger '{trigger.Id}' starts on an invalid cell '{position}'.");
            }
        }

        var duplicatedObjectId = _objects
            .GroupBy(static battleObject => battleObject.Id, StringComparer.Ordinal)
            .FirstOrDefault(static group => group.Count() > 1);
        if (duplicatedObjectId is not null)
        {
            throw new InvalidOperationException($"Battle object id '{duplicatedObjectId.Key}' is duplicated.");
        }

        var duplicatedTriggerId = _triggers
            .GroupBy(static trigger => trigger.Id, StringComparer.Ordinal)
            .FirstOrDefault(static group => group.Count() > 1);
        if (duplicatedTriggerId is not null)
        {
            throw new InvalidOperationException($"Battle trigger id '{duplicatedTriggerId.Key}' is duplicated.");
        }

        var duplicatedPosition = _units
            .Where(static unit => unit.IsAlive)
            .GroupBy(static unit => unit.Position)
            .FirstOrDefault(static group => group.Count() > 1);
        if (duplicatedPosition is not null)
        {
            throw new InvalidOperationException($"Multiple units start on cell '{duplicatedPosition.Key}'.");
        }

        var blockingObjectPosition = _objects
            .Where(static battleObject => battleObject.BlocksMovement)
            .GroupBy(static battleObject => battleObject.Position)
            .FirstOrDefault(static group => group.Count() > 1);
        if (blockingObjectPosition is not null)
        {
            throw new InvalidOperationException($"Multiple blocking battle objects start on cell '{blockingObjectPosition.Key}'.");
        }

        var unitBlockedByObject = _units
            .Where(static unit => unit.IsAlive)
            .FirstOrDefault(unit => IsObjectBlocked(unit.Position));
        if (unitBlockedByObject is not null)
        {
            throw new InvalidOperationException($"Unit '{unitBlockedByObject.Id}' starts on a battle object cell '{unitBlockedByObject.Position}'.");
        }

        InitialUnits = _units.Select(CaptureUnitState).ToArray();
    }

    public BattleGrid Grid { get; }

    public int RandomSeed { get; }

    public IRandomService Random { get; }

    public BattleCompletionDefinition? Completion { get; }

    public int PlayerTeam { get; }

    public IReadOnlyList<BattleUnit> Units => _units;

    public IReadOnlyList<BattleObject> Objects => _objects;

    public IReadOnlyList<BattleFieldTrigger> Triggers => _triggers;

    public IReadOnlyList<BattleUnitStateSnapshot> InitialUnits { get; }

    public IReadOnlyList<BattleEvent> Events => _events;

    public IReadOnlyList<BattleCommandTraceEntry> CommandTrace => _commandTrace;

    public BattleActionContext? CurrentAction { get; internal set; }

    public BattlePhase Phase { get; internal set; } = BattlePhase.Waiting;

    public BattleStatus Status { get; private set; } = BattleStatus.Active;

    public string? Outcome { get; private set; }

    public bool IsEnded => Status == BattleStatus.Ended;

    public long Tick { get; internal set; }

    public long ActionSerial { get; internal set; }

    public BattleUnit GetUnit(string unitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        return _units.First(unit => string.Equals(unit.Id, unitId, StringComparison.Ordinal));
    }

    public BattleUnit? TryGetUnit(string unitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        return _units.FirstOrDefault(unit => string.Equals(unit.Id, unitId, StringComparison.Ordinal));
    }

    public BattleUnit? GetUnitAt(GridPosition position, string? ignoredUnitId = null) =>
        _units.FirstOrDefault(unit =>
            unit.IsAlive &&
            unit.Position == position &&
            !string.Equals(unit.Id, ignoredUnitId, StringComparison.Ordinal));

    public bool IsOccupied(GridPosition position, string? ignoredUnitId = null) =>
        GetUnitAt(position, ignoredUnitId) is not null || IsObjectBlocked(position);

    public BattleObject GetObject(string objectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectId);
        return _objects.First(battleObject => string.Equals(battleObject.Id, objectId, StringComparison.Ordinal));
    }

    public BattleObject? TryGetObject(string objectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectId);
        return _objects.FirstOrDefault(battleObject => string.Equals(battleObject.Id, objectId, StringComparison.Ordinal));
    }

    public BattleObject? GetObjectAt(GridPosition position) =>
        _objects.FirstOrDefault(battleObject => battleObject.Position == position);

    public IReadOnlyList<BattleObject> GetInteractableObjectsForUnit(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return _objects
            .Where(static battleObject => battleObject.CanInteract)
            .Where(battleObject => Grid.Topology.GetDistance(unit.Position, battleObject.Position) <= battleObject.InteractionRange)
            .OrderBy(battleObject => Grid.Topology.GetDistance(unit.Position, battleObject.Position))
            .ThenBy(static battleObject => battleObject.Id, StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlyList<BattleFieldTrigger> GetMatchingTriggers(
        BattleUnit unit,
        string timing,
        GridPosition position)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentException.ThrowIfNullOrWhiteSpace(timing);

        return _triggers
            .Where(trigger => trigger.Matches(this, unit, timing, position))
            .OrderBy(static trigger => trigger.Id, StringComparer.Ordinal)
            .ToArray();
    }

    private bool IsObjectBlocked(GridPosition position) =>
        _objects.Any(battleObject =>
            battleObject.BlocksMovement &&
            !battleObject.IsConsumed &&
            battleObject.Position == position);

    public bool AreEnemies(BattleUnit first, BattleUnit second) => first.Team != second.Team;

    public IReadOnlyList<BattleUnit> GetLivingUnits() =>
        _units.Where(static unit => unit.IsAlive).ToList();

    public static BattleUnitStateSnapshot CaptureUnitState(BattleUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);

        return new BattleUnitStateSnapshot(
            unit.Id,
            unit.Character.Id,
            unit.Character.Name,
            unit.Team,
            unit.Position,
            unit.Facing,
            unit.MaxHp,
            unit.Hp,
            unit.MaxMp,
            unit.Mp,
            unit.Rage,
            unit.IsAlive,
            unit.ActionGauge,
            unit.IsGuarding,
            unit.HasRetreated,
            unit.SelectedReactionId,
            unit.GetActiveBuffs()
                .Select(static buff => buff.Definition.Id)
                .ToArray());
    }

    internal void AddEvent(BattleEvent battleEvent) => _events.Add(battleEvent);

    internal bool TryEnd(string outcome)
    {
        if (IsEnded)
        {
            return false;
        }

        var normalized = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalized))
        {
            throw new InvalidOperationException($"Unknown battle outcome '{outcome}'.");
        }

        Outcome = normalized;
        Status = BattleStatus.Ended;
        Phase = BattlePhase.Ended;
        CurrentAction = null;
        AddEvent(new BattleEvent(BattleEventKind.BattleEnded, string.Empty, Detail: normalized));
        return true;
    }

    public BattleCommandTraceEntry RecordCommand(
        string kind,
        string unitId,
        GridPosition? sourcePosition = null,
        GridPosition? targetPosition = null,
        string? targetUnitId = null,
        string? skillId = null,
        string? resolvedSkillId = null,
        string? itemId = null,
        string? reactionId = null,
        string? battleObjectId = null,
        IReadOnlyList<GridPosition>? path = null,
        int eventStartIndex = 0,
        int eventCount = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        ArgumentOutOfRangeException.ThrowIfNegative(eventStartIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(eventCount);

        var entry = new BattleCommandTraceEntry(
            _commandTrace.Count + 1,
            Tick,
            ActionSerial,
            kind.Trim(),
            unitId.Trim(),
            sourcePosition,
            targetPosition,
            NormalizeOptional(targetUnitId),
            NormalizeOptional(skillId),
            NormalizeOptional(resolvedSkillId),
            NormalizeOptional(itemId),
            path?.ToArray() ?? [],
            eventStartIndex,
            eventCount,
            NormalizeOptional(reactionId),
            NormalizeOptional(battleObjectId));
        _commandTrace.Add(entry);
        return entry;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record BattleUnitStateSnapshot(
    string UnitId,
    string CharacterId,
    string Name,
    int Team,
    GridPosition Position,
    BattleFacing Facing,
    int MaxHp,
    int Hp,
    int MaxMp,
    int Mp,
    int Rage,
    bool IsAlive,
    double ActionGauge,
    bool IsGuarding,
    bool HasRetreated,
    string? SelectedReactionId,
    IReadOnlyList<string> BuffIds);
