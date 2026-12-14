using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class BattleFieldTrigger
{
    private readonly HashSet<string> _tags;

    public BattleFieldTrigger(
        string id,
        string name,
        string timing,
        GridPosition? position = null,
        int radius = 0,
        int? team = null,
        bool singleUse = false,
        IEnumerable<string>? tags = null,
        IReadOnlyList<BattleEffectDefinition>? effects = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfNegative(radius);

        var normalizedTiming = BattleFieldTriggerTimings.Normalize(timing);
        if (!BattleFieldTriggerTimings.IsKnown(normalizedTiming))
        {
            throw new ArgumentException($"Unsupported battle field trigger timing '{timing}'.", nameof(timing));
        }

        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
        Timing = normalizedTiming;
        Position = position;
        Radius = radius;
        Team = team;
        SingleUse = singleUse;
        _tags = tags is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(tags.Select(static tag => tag.Trim()).Where(static tag => tag.Length > 0), StringComparer.Ordinal);
        Effects = effects ?? [];
    }

    public string Id { get; }

    public string Name { get; }

    public string Timing { get; }

    public GridPosition? Position { get; }

    public int Radius { get; }

    public int? Team { get; }

    public bool SingleUse { get; }

    public bool IsConsumed { get; private set; }

    public IReadOnlySet<string> Tags => _tags;

    public IReadOnlyList<BattleEffectDefinition> Effects { get; }

    public bool CanTrigger => !SingleUse || !IsConsumed;

    public bool Matches(BattleState state, BattleUnit unit, string timing, GridPosition position)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(unit);

        if (!CanTrigger ||
            !string.Equals(Timing, BattleFieldTriggerTimings.Normalize(timing), StringComparison.Ordinal) ||
            Team is { } team && unit.Team != team)
        {
            return false;
        }

        return Position is not { } triggerPosition ||
            state.Grid.Topology.GetDistance(triggerPosition, position) <= Radius;
    }

    public void Consume()
    {
        if (SingleUse)
        {
            IsConsumed = true;
        }
    }
}
