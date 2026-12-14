using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class BattleActionContext
{
    private readonly List<GridPosition> _movementTrace = [];
    private readonly HashSet<string> _spokenUnitIds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _chainTriggerCounts = new(StringComparer.Ordinal);

    internal BattleActionContext(BattleUnit unit)
    {
        ActingUnitId = unit.Id;
        StartPosition = unit.Position;
        CurrentPosition = unit.Position;
        StartFacing = unit.Facing;
        RemainingMovePower = unit.GetMovePower();
    }

    public string ActingUnitId { get; }

    public GridPosition StartPosition { get; }

    public GridPosition CurrentPosition { get; internal set; }

    public BattleFacing StartFacing { get; }

    public int RemainingMovePower { get; internal set; }

    public bool HasMoved { get; internal set; }

    /// <summary>
    /// 本次行动的移动期间是否已应用不可逆效果（OnEnter 战场触发器的治疗/伤害/怒气/MP/buff、
    /// 一次性机关消耗、移动钩子副作用）。RollbackMove 只回滚位置/朝向/移动力/移动痕迹，
    /// 无法逆放这些效果，因此置位后禁止撤销移动。
    /// </summary>
    public bool HasIrreversibleEffects { get; internal set; }

    public bool HasCommittedMainAction { get; internal set; }

    public bool IsGuarding { get; internal set; }

    public bool HasRetreated { get; internal set; }

    public string? SelectedReactionId { get; internal set; }

    public IReadOnlyList<GridPosition> MovementTrace => _movementTrace;

    internal void SetMovementTrace(IEnumerable<GridPosition> path)
    {
        _movementTrace.Clear();
        _movementTrace.AddRange(path);
    }

    internal void ClearMovementTrace() => _movementTrace.Clear();

    internal void SetReaction(string? reactionId) => SelectedReactionId = NormalizeOptional(reactionId);

    internal bool TryRegisterSpeech(string unitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        return _spokenUnitIds.Add(unitId);
    }

    internal int GetChainTriggerCount(string unitId, string chainId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chainId);
        return _chainTriggerCounts.TryGetValue(BuildChainTriggerKey(unitId, chainId), out var count)
            ? count
            : 0;
    }

    internal void RegisterChainTrigger(string unitId, string chainId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(unitId);
        ArgumentException.ThrowIfNullOrWhiteSpace(chainId);
        var key = BuildChainTriggerKey(unitId, chainId);
        _chainTriggerCounts[key] = GetChainTriggerCount(unitId, chainId) + 1;
    }

    internal void MarkGuarding() => IsGuarding = true;

    internal void MarkRetreated() => HasRetreated = true;

    internal void MarkIrreversibleEffects() => HasIrreversibleEffects = true;

    private static string BuildChainTriggerKey(string unitId, string chainId) =>
        $"{unitId.Trim()}::{chainId.Trim()}";

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
