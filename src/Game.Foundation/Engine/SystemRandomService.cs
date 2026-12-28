using Game.Foundation.Abstractions;

namespace Game.Foundation.Engine;

public sealed class SystemRandomService : IRandomService
{
    public static SystemRandomService Instance { get; } = new();

    private SystemRandomService()
    {
    }

    public double NextDouble() => Random.Shared.NextDouble();

    public int Next(int minInclusive, int maxExclusive) => Random.Shared.Next(minInclusive, maxExclusive);
}
