using Game.Foundation.Abstractions;

namespace Game.Foundation.Engine;

public sealed class DeterministicRandomService : IRandomService
{
    private readonly Random _random;

    public DeterministicRandomService(int seed)
    {
        Seed = seed;
        _random = new Random(seed);
    }

    public int Seed { get; }

    public double NextDouble() => _random.NextDouble();

    public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);
}
