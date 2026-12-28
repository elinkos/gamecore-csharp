using Game.Foundation.Abstractions;

namespace Game.Core;

public static class Probability
{
    /// <summary>按注入的随机源掷概率。规则路径必须显式传入随机源，保证可复现。</summary>
    public static bool RollChance(IRandomService random, double probability)
    {
        ArgumentNullException.ThrowIfNull(random);
        return probability switch
        {
            <= 0d => false,
            >= 1d => true,
            _ => random.NextDouble() < probability,
        };
    }

    public static bool RollPercentage(IRandomService random, int percentage) =>
        RollChance(random, percentage / 100d);
}
