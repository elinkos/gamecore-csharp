using Game.Application;
using Game.Core.Model;

namespace Game.Tests;

public sealed class DeathPenaltyServiceTests
{
    [Fact]
    public void InstantRevive_RestoresHalfResourcesWithoutWeakness()
    {
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 201,
                [StatType.MaxMp] = 101,
            });
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero",
            definition,
            state.EquipmentInstanceFactory);
        hero.SetCurrentResources(0, 0);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [definition]));

        session.DeathPenaltyService.InstantRevive(hero);

        Assert.Equal(101, hero.CurrentHp);
        Assert.Equal(51, hero.CurrentMp);
    }

    [Fact]
    public void SafeRevive_RefillsResourcesAndPublishesWeakness()
    {
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 200,
                [StatType.MaxMp] = 100,
            });
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero",
            definition,
            state.EquipmentInstanceFactory);
        hero.SetCurrentResources(1, 2);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [definition]));
        var weaknessEvents = 0;
        using var subscription = session.Events.Subscribe<WeaknessStateAppliedEvent>(_ => weaknessEvents++);

        session.DeathPenaltyService.SafeRevive(hero);

        Assert.Equal(hero.MaxHp, hero.CurrentHp);
        Assert.Equal(hero.MaxMp, hero.CurrentMp);
        Assert.Equal(1, weaknessEvents);
    }
}
