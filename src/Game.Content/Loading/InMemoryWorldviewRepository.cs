using System.Diagnostics.CodeAnalysis;
using Game.Core.Worldview;

namespace Game.Content.Loading;

public sealed class InMemoryWorldviewRepository : IWorldviewRepository
{
    public required string ActiveWorldviewId { get; init; }
    public required Dictionary<string, WorldviewDefinition> Worldviews { get; init; }

    public WorldviewDefinition GetWorldview(string id) => Worldviews[id];

    public bool TryGetWorldview(string id, [NotNullWhen(true)] out WorldviewDefinition? worldview) =>
        Worldviews.TryGetValue(id, out worldview);

    public IReadOnlyCollection<WorldviewDefinition> GetWorldviews() => Worldviews.Values;
}
