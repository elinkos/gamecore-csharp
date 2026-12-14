using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class LifeOriginServiceTests
{
    [Fact]
    public void RollTalentOptions_UsesContentDefinitionsAndExcludesConflicts()
    {
        var repository = TestContentFactory.CreateRepository(
            lifeOriginTalents:
            [
                CreateTalent("seed", exclusiveTalentIds: ["body"]),
                CreateTalent("body"),
                CreateTalent("merchant"),
            ]);
        var session = new GameSession(new GameState(), repository);

        var options = session.LifeOriginService.RollTalentOptions(3);
        var optionIds = options.Select(static option => option.Id).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(2, options.Count);
        Assert.Contains(options, static option => option.Id == "merchant");
        Assert.False(optionIds.Contains("seed") && optionIds.Contains("body"));
    }

    [Fact]
    public void SelectTalent_WritesLifeOriginStateAndStoryProjection()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition);
        var party = new Party();
        party.AddMember(hero);
        var state = new GameState();
        state.SetParty(party);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            lifeOriginTalents:
            [
                CreateTalent(
                    "seed",
                    attributeChanges: new Dictionary<string, int> { ["cultivation"] = 2 },
                    bonusStatPoints: 1,
                    storyFlags: ["flag_seed"]),
            ]);
        var session = new GameSession(state, repository);
        var publishedEvents = new List<ISessionEvent>();
        using var subscription = session.Events.SubscribeAll(publishedEvents.Add);

        var result = session.LifeOriginService.SelectTalent("hero", "seed");

        Assert.Equal("seed", result.Talent.Id);
        Assert.Equal("seed", state.LifeOrigin.GetSelectedTalent("hero"));
        Assert.Contains("seed", state.LifeOrigin.TraitIds);
        Assert.Equal(2, state.LifeOrigin.GetAttribute("cultivation"));
        Assert.Equal(1, hero.UnspentStatPoints);
        AssertStringVariable(state, "life_origin_talent_hero", "seed");
        AssertBooleanVariable(state, "life_origin_talent_seed", true);
        AssertBooleanVariable(state, "life_origin_talent_hero_seed", true);
        AssertBooleanVariable(state, "flag_seed", true);
        Assert.Contains(publishedEvents, static evt => evt is LifeOriginChangedEvent);
        Assert.Contains(publishedEvents, static evt => evt is StoryStateChangedEvent);
        Assert.Contains(publishedEvents, static evt => evt is CharacterChangedEvent { CharacterId: "hero" });
    }

    private static LifeOriginTalentDefinition CreateTalent(
        string id,
        IReadOnlyList<string>? exclusiveTalentIds = null,
        IReadOnlyDictionary<string, int>? attributeChanges = null,
        int bonusStatPoints = 0,
        IReadOnlyList<string>? storyFlags = null) =>
        new()
        {
            Id = id,
            Name = id,
            Description = id,
            Grade = 1,
            Weight = 1,
            ExclusiveTalentIds = exclusiveTalentIds ?? [],
            AttributeChanges = attributeChanges ?? new Dictionary<string, int>(),
            BonusStatPoints = bonusStatPoints,
            StoryFlags = storyFlags ?? [],
            Tags = ["test"],
        };

    private static void AssertStringVariable(GameState state, string name, string expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsString(name));
    }

    private static void AssertBooleanVariable(GameState state, string name, bool expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsBoolean(name));
    }
}
