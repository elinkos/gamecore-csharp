using Game.Application;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Character;

namespace Game.Tests;

public sealed class SkillMasteryServiceTests
{
    [Fact]
    public void GrantMaxLevelBonus_AppliesBeforeSkillIsLearned()
    {
        var skill = TestContentFactory.CreateExternalSkill("sword");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var state = CreateState(heroDefinition, out var hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], externalSkills: [skill]));

        session.SkillMasteryService.GrantMaxLevelBonus(skill.Id, 3);
        session.CharacterService.LearnExternalSkill(hero, skill.Id, 99);

        var learned = Assert.Single(hero.GetExternalSkills());
        Assert.Equal(23, learned.MaxLevel);
        Assert.Equal(23, learned.Level);
    }

    [Fact]
    public void LearnExternalSkill_DoesNotLowerKnownLevelOrResetExperience()
    {
        var skill = TestContentFactory.CreateExternalSkill("sword");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            externalSkills: [new InitialExternalSkillEntryDefinition(skill, Level: 12)]);
        var state = CreateState(heroDefinition, out var hero);
        var existing = Assert.Single(hero.GetExternalSkills());
        existing.Exp = 37;
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], externalSkills: [skill]));

        session.CharacterService.LearnExternalSkill(hero, skill.Id, 5);

        var learned = Assert.Single(hero.GetExternalSkills());
        Assert.Equal(12, learned.Level);
        Assert.Equal(37, learned.Exp);
    }

    [Fact]
    public void SaveLoad_RestoresMasteryAndReconcilesSkillCaps()
    {
        var skill = TestContentFactory.CreateExternalSkill("sword");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            externalSkills: [new InitialExternalSkillEntryDefinition(skill, Level: 20)]);
        var state = CreateState(heroDefinition, out _);
        var repository = TestContentFactory.CreateRepository(characters: [heroDefinition], externalSkills: [skill]);
        var session = new GameSession(state, repository);
        session.SkillMasteryService.GrantMaxLevelBonus(skill.Id, 4);

        var save = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(save);

        var restored = Assert.Single(session.State.Party.Members).GetExternalSkills().Single();
        Assert.Equal(4, session.State.SkillMastery.GetMaxLevelBonus(skill.Id));
        Assert.Equal(24, restored.MaxLevel);
        Assert.Equal(20, restored.Level);
    }

    [Fact]
    public void SkillProficiency_ResolveStage_MapsThresholds()
    {
        Assert.Equal(SkillProficiencyStage.Initiate, SkillProficiency.ResolveStage(0));
        Assert.Equal(SkillProficiencyStage.Initiate, SkillProficiency.ResolveStage(999));
        Assert.Equal(SkillProficiencyStage.Minor, SkillProficiency.ResolveStage(1000));
        Assert.Equal(SkillProficiencyStage.Minor, SkillProficiency.ResolveStage(4999));
        Assert.Equal(SkillProficiencyStage.Major, SkillProficiency.ResolveStage(5000));
        Assert.Equal(SkillProficiencyStage.Major, SkillProficiency.ResolveStage(19999));
        Assert.Equal(SkillProficiencyStage.Complete, SkillProficiency.ResolveStage(20000));
        Assert.Equal(SkillProficiencyStage.Complete, SkillProficiency.ResolveStage(49999));
        Assert.Equal(SkillProficiencyStage.Peak, SkillProficiency.ResolveStage(50000));
    }

    [Fact]
    public void SaveLoad_RestoresSkillProficiency()
    {
        var skill = TestContentFactory.CreateExternalSkill("sword");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var state = CreateState(heroDefinition, out var hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], externalSkills: [skill]));

        session.CharacterService.LearnExternalSkill(hero, skill.Id, 5);
        var learned = Assert.Single(hero.GetExternalSkills());
        learned.Proficiency = 23000;

        var save = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(save);

        var restored = Assert.Single(session.State.Party.Members).GetExternalSkills().Single();
        Assert.Equal(23000, restored.Proficiency);
        Assert.Equal(SkillProficiencyStage.Complete, restored.ProficiencyStage);
    }

    private static GameState CreateState(
        CharacterDefinition definition,
        out CharacterInstance hero)
    {
        var state = new GameState();
        hero = TestContentFactory.CreateCharacterInstance("hero", definition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        return state;
    }
}
