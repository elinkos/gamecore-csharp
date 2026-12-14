using Game.Core.Model;

namespace Game.Core.Battle;

public sealed class BattleObject
{
    private readonly HashSet<string> _tags;

    public BattleObject(
        string id,
        string name,
        GridPosition position,
        bool blocksMovement = true,
        bool interactable = false,
        int interactionRange = 1,
        bool consumeMainAction = true,
        bool singleUse = true,
        IEnumerable<string>? tags = null,
        IReadOnlyList<BattleEffectDefinition>? effects = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfNegative(interactionRange);

        Id = id.Trim();
        Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
        Position = position;
        BlocksMovement = blocksMovement;
        Interactable = interactable;
        InteractionRange = interactionRange;
        ConsumeMainAction = consumeMainAction;
        SingleUse = singleUse;
        _tags = tags is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(tags.Select(static tag => tag.Trim()).Where(static tag => tag.Length > 0), StringComparer.Ordinal);
        Effects = effects ?? [];
    }

    public string Id { get; }

    public string Name { get; }

    public GridPosition Position { get; }

    public bool BlocksMovement { get; }

    public bool Interactable { get; }

    public int InteractionRange { get; }

    public bool ConsumeMainAction { get; }

    public bool SingleUse { get; }

    public bool IsConsumed { get; private set; }

    public IReadOnlySet<string> Tags => _tags;

    public IReadOnlyList<BattleEffectDefinition> Effects { get; }

    public bool CanInteract => Interactable && (!SingleUse || !IsConsumed);

    public void Consume()
    {
        if (SingleUse)
        {
            IsConsumed = true;
        }
    }
}
