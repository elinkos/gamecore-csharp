namespace Game.Foundation.Ai;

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
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            var result = EvaluateSingle(candidate, seenIds);
            evaluated.Add(result);
        }

        return evaluated
            .OrderByDescending(static e => e.Eligible)
            .ThenByDescending(static e => e.Score)
            .ThenBy(static e => e.ActionId, StringComparer.Ordinal)
            .ToArray();
    }

    public static UtilityEvaluatedAction? DecideBest(IEnumerable<UtilityActionCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        UtilityEvaluatedAction? best = null;
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            var current = EvaluateSingle(candidate, seenIds);
            if (!current.Eligible)
            {
                continue;
            }

            if (best is null
                || current.Score > best.Score
                || (current.Score == best.Score && string.CompareOrdinal(current.ActionId, best.ActionId) < 0))
            {
                best = current;
            }
        }

        return best;
    }

    private static UtilityEvaluatedAction EvaluateSingle(UtilityActionCandidate candidate, HashSet<string> seenIds)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentException.ThrowIfNullOrWhiteSpace(candidate.ActionId);
        var id = candidate.ActionId.Trim();
        if (!seenIds.Add(id))
        {
            throw new ArgumentException($"Duplicate utility action ID '{id}'.", nameof(candidate));
        }

        if (double.IsNaN(candidate.BaseWeight) || double.IsInfinity(candidate.BaseWeight) || candidate.BaseWeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(candidate), $"Action '{id}' BaseWeight must be finite non-negative.");
        }

        ArgumentNullException.ThrowIfNull(candidate.Considerations);
        if (candidate.BaseWeight == 0.0)
        {
            return new UtilityEvaluatedAction(id, 0.0, false);
        }

        var score = candidate.BaseWeight;
        var eligible = true;
        foreach (var consideration in candidate.Considerations)
        {
            ArgumentNullException.ThrowIfNull(consideration);
            ArgumentNullException.ThrowIfNull(consideration.Evaluator);
            if (double.IsNaN(consideration.Weight) || double.IsInfinity(consideration.Weight) || consideration.Weight < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(candidate), $"Consideration '{consideration.Name}' Weight must be finite non-negative.");
            }

            if (double.IsNaN(consideration.MinScore) || double.IsInfinity(consideration.MinScore) || consideration.MinScore < 0.0 || consideration.MinScore > 1.0)
            {
                throw new ArgumentOutOfRangeException(nameof(candidate), $"Consideration '{consideration.Name}' MinScore must be in [0, 1].");
            }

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
                : Math.Pow(clamped, consideration.Weight);
            score *= factor;
        }

        return new UtilityEvaluatedAction(id, score, eligible && score > 0.0);
    }
}
