using Game.Core.Battle;
using Game.Core.Definitions.Skills;
using Game.Foundation.Engine;
using Game.Core.Model.Skills;

namespace Game.Tests;

public sealed class LegendSkillResolverTests
{
    private const string StartSkillId = "strike";

    [Fact]
    public void Resolve_PrefersHigherPriorityAcrossSameStartSkill()
    {
        var lowFirst = CreateDefinition("legend_low", priority: 0);
        var highSecond = CreateDefinition("legend_high", priority: 10);

        var resolved = Resolve([lowFirst, highSecond]);

        Assert.Equal("legend_high", resolved.Id);
    }

    [Fact]
    public void Resolve_SamePriorityKeepsDefinitionOrder()
    {
        var first = CreateDefinition("legend_first", priority: 3);
        var second = CreateDefinition("legend_second", priority: 3);

        var resolved = Resolve([first, second]);

        Assert.Equal("legend_first", resolved.Id);
    }

    [Fact]
    public void Resolve_DefaultPriorityIsZeroAndBackwardCompatible()
    {
        var legacyDefinition = new LegendSkillDefinition(
            "legend_legacy",
            "传世·旧格式",
            StartSkillId,
            Probability: 1d,
            Conditions: [],
            Buffs: []);

        Assert.Equal(0, legacyDefinition.Priority);
        Assert.Equal("legend_legacy", Resolve([legacyDefinition]).Id);
    }

    [Fact]
    public void Resolve_HighPriorityCandidateFailingChanceFallsBackToNext()
    {
        var reliableLow = CreateDefinition("legend_low", priority: 0, probability: 1d);
        var neverHigh = CreateDefinition("legend_high", priority: 10, probability: 0d);

        var resolved = Resolve([reliableLow, neverHigh]);

        Assert.Equal("legend_low", resolved.Id);
    }

    [Fact]
    public void Resolve_IneligibleHighPriorityCandidateIsSkipped()
    {
        var eligibleLow = CreateDefinition("legend_low", priority: 0);
        var ineligibleHigh = CreateDefinition("legend_high", priority: 10, requiredLevel: 99);

        var resolved = Resolve([eligibleLow, ineligibleHigh]);

        Assert.Equal("legend_low", resolved.Id);
    }

    private static SkillInstance Resolve(IReadOnlyList<LegendSkillDefinition> definitions)
    {
        var owner = TestContentFactory.CreateCharacterInstance(
            "hero",
            TestContentFactory.CreateCharacterDefinition("hero"));
        var baseSkill = new ExternalSkillInstance(
            TestContentFactory.CreateExternalSkill(StartSkillId),
            owner,
            active: true);

        return new LegendSkillResolver().Resolve(
            definitions,
            baseSkill,
            new DeterministicRandomService(seed: 20261130));
    }

    private static LegendSkillDefinition CreateDefinition(
        string id,
        int priority,
        double probability = 1d,
        int requiredLevel = 1) =>
        new(
            id,
            $"传世·{id}",
            StartSkillId,
            probability,
            Conditions: [],
            Buffs: [],
            RequiredLevel: requiredLevel,
            Priority: priority);
}
