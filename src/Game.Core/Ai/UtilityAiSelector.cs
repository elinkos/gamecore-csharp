namespace Game.Core.Ai;

public sealed record UtilityConsideration(
    string Name,
    Func<double> Evaluator,
    double Weight = 1.0,
    double MinScore = 0.0);

public sealed record UtilityActionCandidate(
    string ActionId,
    double BaseWeight,
    IReadOnlyList<UtilityConsideration> Considerations);

public sealed record UtilityEvaluatedAction(
    string ActionId,
    double Score,
    bool Eligible);

/// <summary>
/// 确定性效用 AI 决策器：零系统随机、严格按归一化考察因子乘积与权重打分，
/// 得分一致时按 ActionId 字典序确定性破平，可在战棋、模拟经营、策略与行为原型中复用。
/// </summary>
public static class UtilityAiSelector
{
    public static IReadOnlyList<UtilityEvaluatedAction> EvaluateAll(IEnumerable<UtilityActionCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var evaluated = new List<UtilityEvaluatedAction>();
        foreach (var candidate in candidates)
        {
            ArgumentNullException.ThrowIfNull(candidate);
            ArgumentException.ThrowIfNullOrWhiteSpace(candidate.ActionId);
            if (double.IsNaN(candidate.BaseWeight) || double.IsInfinity(candidate.BaseWeight) || candidate.BaseWeight < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(candidates), $"Action '{candidate.ActionId}' BaseWeight must be finite non-negative.");
            }

            if (candidate.BaseWeight == 0.0)
            {
                evaluated.Add(new UtilityEvaluatedAction(candidate.ActionId.Trim(), 0.0, false));
                continue;
            }

            var score = candidate.BaseWeight;
            var eligible = true;
            foreach (var consideration in candidate.Considerations)
            {
                ArgumentNullException.ThrowIfNull(consideration);
                var raw = consideration.Evaluator();
                if (double.IsNaN(raw) || double.IsInfinity(raw))
                {
                    throw new InvalidOperationException($"Consideration '{consideration.Name}' returned non-finite score {raw}.");
                }

                var clamped = Math.Clamp(raw, 0.0, 1.0);
                if (clamped < consideration.MinScore || clamped == 0.0)
                {
                    eligible = false;
                    score = 0.0;
                    break;
                }

                var factor = consideration.Weight == 1.0
                    ? clamped
                    : Math.Pow(clamped, Math.Max(0.0, consideration.Weight));
                score *= factor;
            }

            evaluated.Add(new UtilityEvaluatedAction(candidate.ActionId.Trim(), score, eligible && score > 0.0));
        }

        return evaluated
            .OrderByDescending(static e => e.Eligible)
            .ThenByDescending(static e => e.Score)
            .ThenBy(static e => e.ActionId, StringComparer.Ordinal)
            .ToArray();
    }

    public static UtilityEvaluatedAction? DecideBest(IEnumerable<UtilityActionCandidate> candidates)
    {
        var ranked = EvaluateAll(candidates);
        return ranked.FirstOrDefault(static e => e.Eligible);
    }
}
