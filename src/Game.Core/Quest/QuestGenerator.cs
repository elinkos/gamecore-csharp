namespace Game.Core.Quest;

public static class QuestGenerator
{
    public static IReadOnlyDictionary<string, QuestObjectiveDefinition> GenerateObjectives(
        QuestDefinition definition,
        int seed)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var generation = definition.Generation;
        var source = generation?.ObjectivePool is { Count: > 0 }
            ? generation.ObjectivePool
            : definition.Objectives;
        if (source.Count == 0)
        {
            return new Dictionary<string, QuestObjectiveDefinition>(StringComparer.Ordinal);
        }

        if (generation is null)
        {
            return source.ToDictionary(objective => objective.Id, StringComparer.Ordinal);
        }

        var minObjectives = generation is null ? source.Count : Math.Clamp(generation.MinObjectives, 1, source.Count);
        var maxObjectives = generation is null ? source.Count : Math.Clamp(generation.MaxObjectives, minObjectives, source.Count);
        var minRequired = generation is null ? 1 : Math.Max(1, generation.MinRequiredCount);
        var maxRequired = generation is null ? minRequired : Math.Max(minRequired, generation.MaxRequiredCount);
        var rng = new DeterministicQuestRandom(seed);
        var count = rng.Next(minObjectives, maxObjectives);
        var candidates = source.OrderBy(objective => objective.Id, StringComparer.Ordinal).ToList();
        var result = new Dictionary<string, QuestObjectiveDefinition>(StringComparer.Ordinal);

        for (var index = 0; index < count; index++)
        {
            var candidate = candidates[rng.Next(0, candidates.Count - 1)];
            candidates.Remove(candidate);
            var required = rng.Next(minRequired, maxRequired);
            var id = $"generated.{candidate.Id}.{index + 1}";
            result[id] = candidate with
            {
                Id = id,
                RequiredCount = required,
            };
        }

        return result;
    }

    private sealed class DeterministicQuestRandom
    {
        private uint _state;

        public DeterministicQuestRandom(int seed) => _state = unchecked((uint)seed);

        public int Next(int minInclusive, int maxInclusive)
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            var range = checked(maxInclusive - minInclusive + 1);
            return minInclusive + (int)(_state % (uint)range);
        }
    }
}
