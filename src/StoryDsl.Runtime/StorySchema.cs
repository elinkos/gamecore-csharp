namespace StoryDsl;

public sealed record StoryParameterSchema(
    string Name,
    StoryValueKind? Type = null,
    bool Optional = false,
    bool Variadic = false);

public sealed record StoryInvocationSchema(
    string Name,
    IReadOnlyList<StoryParameterSchema> Parameters);

public sealed record StoryInteractionSchema(
    string Kind,
    IReadOnlySet<string> RequiredProperties,
    IReadOnlySet<string> OptionalProperties,
    IReadOnlySet<string> AllowedOutcomes,
    bool RequiresOutcome = true);

public sealed class StorySchema
{
    private readonly Dictionary<string, StoryInvocationSchema> _commands = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoryInvocationSchema> _predicates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoryInteractionSchema> _interactions = new(StringComparer.Ordinal);

    public bool RequireKnownCommands { get; init; } = true;
    public bool RequireKnownPredicates { get; init; } = true;

    public StorySchema AddCommand(StoryInvocationSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!_commands.TryAdd(schema.Name, schema))
        {
            throw new InvalidOperationException($"Command schema '{schema.Name}' is duplicated.");
        }
        return this;
    }

    public StorySchema AddPredicate(StoryInvocationSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!_predicates.TryAdd(schema.Name, schema))
        {
            throw new InvalidOperationException($"Predicate schema '{schema.Name}' is duplicated.");
        }
        return this;
    }

    public StorySchema AddInteraction(StoryInteractionSchema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        if (!_interactions.TryAdd(schema.Kind, schema))
        {
            throw new InvalidOperationException($"Interaction schema '{schema.Kind}' is duplicated.");
        }
        return this;
    }

    public bool TryGetCommand(string name, out StoryInvocationSchema schema) => _commands.TryGetValue(name, out schema!);
    public bool TryGetPredicate(string name, out StoryInvocationSchema schema) => _predicates.TryGetValue(name, out schema!);
    public bool TryGetInteraction(string kind, out StoryInteractionSchema schema) => _interactions.TryGetValue(kind, out schema!);
}

public sealed record StoryCompileOptions
{
    public int SupportedVersion { get; init; } = 1;
    public int MaxDepth { get; init; } = 64;
    public int MaxNodes { get; init; } = 100_000;
    public bool ValidateJumpTargets { get; init; } = true;
    public bool AllowEmptyPresentationText { get; init; }
    public IReadOnlySet<string> AllowedRootExtensions { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    public StorySchema Schema { get; init; } = new();
}
