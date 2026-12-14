using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Tests;

public sealed class BattleEncounterDeploymentServiceTests
{
    [Fact]
    public void Resolve_SelectionAllowed_ReturnsRequiredCharactersWithoutAutoSelection()
    {
        var session = CreateSession(
            CreateBattle("battle_gate", deploySlotCount: 2, requiredCharacterIds: ["hero"]),
            CreateEncounter("encounter_gate", requiredCharacterIds: ["companion"]),
            partyCharacterIds: ["hero", "companion"]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var decision = session.BattleEncounterDeploymentService.Resolve(request);

        Assert.True(decision.RequiresPlayerSelection);
        Assert.Empty(decision.SelectedCharacterIds);
        Assert.Equal(2, decision.DeploySlotCount);
        Assert.Equal(["companion", "hero"], decision.RequiredCharacterIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Resolve_SelectionDisabled_AutoSelectsRequiredCharactersAndPartyOrder()
    {
        var session = CreateSession(
            CreateBattle("battle_gate", deploySlotCount: 2),
            CreateEncounter(
                "encounter_gate",
                allowSelection: false,
                requiredCharacterIds: ["companion"]),
            partyCharacterIds: ["hero", "companion", "reserve"]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var decision = session.BattleEncounterDeploymentService.Resolve(request);

        Assert.False(decision.RequiresPlayerSelection);
        Assert.Equal(2, decision.DeploySlotCount);
        Assert.Equal(["hero", "companion"], decision.SelectedCharacterIds);
        Assert.Equal(["companion"], decision.RequiredCharacterIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Resolve_SelectionDisabledWithoutRequiredCharacters_AutoSelectsPartyOrder()
    {
        var session = CreateSession(
            CreateBattle("battle_gate", deploySlotCount: 2),
            CreateEncounter("encounter_gate", allowSelection: false),
            partyCharacterIds: ["hero", "companion", "third"]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var decision = session.BattleEncounterDeploymentService.Resolve(request);

        Assert.False(decision.RequiresPlayerSelection);
        Assert.Equal(["hero", "companion"], decision.SelectedCharacterIds);
        Assert.Empty(decision.RequiredCharacterIds);
    }

    [Fact]
    public void Resolve_FixedBattleWithoutDeploymentSlots_StillValidatesRequiredPartyMembers()
    {
        var session = CreateSession(
            CreateBattle("battle_cutscene", deploySlotCount: 0, requiredCharacterIds: ["hero"]),
            CreateEncounter("encounter_cutscene"),
            partyCharacterIds: ["hero"]);
        var request = session.BattleEncounterService.Resolve("encounter_cutscene");

        var decision = session.BattleEncounterDeploymentService.Resolve(request);

        Assert.False(decision.RequiresPlayerSelection);
        Assert.Empty(decision.SelectedCharacterIds);
        Assert.Equal(["hero"], decision.RequiredCharacterIds);
        Assert.Equal(0, decision.DeploySlotCount);
    }

    [Fact]
    public void Resolve_RequiredCharacterMissingFromParty_Throws()
    {
        var session = CreateSession(
            CreateBattle("battle_gate", deploySlotCount: 2),
            CreateEncounter("encounter_gate", requiredCharacterIds: ["companion"]),
            partyCharacterIds: ["hero"],
            repositoryCharacterIds: ["hero", "companion"]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.BattleEncounterDeploymentService.Resolve(request));

        Assert.Contains("requires character 'companion' to be in the current party", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_RequiredCharactersExceedDeploySlots_Throws()
    {
        var session = CreateSession(
            CreateBattle("battle_gate", deploySlotCount: 1, requiredCharacterIds: ["hero"]),
            CreateEncounter("encounter_gate", requiredCharacterIds: ["companion"]),
            partyCharacterIds: ["hero", "companion"]);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.BattleEncounterDeploymentService.Resolve(request));

        Assert.Contains("requires 2 characters", error.Message, StringComparison.Ordinal);
    }

    private static GameSession CreateSession(
        BattleDefinition battle,
        BattleEncounterDefinition encounter,
        IReadOnlyList<string> partyCharacterIds,
        IReadOnlyList<string>? repositoryCharacterIds = null)
    {
        var characterIds = repositoryCharacterIds ?? partyCharacterIds;
        var characterDefinitions = characterIds
            .Distinct(StringComparer.Ordinal)
            .Select(characterId => TestContentFactory.CreateCharacterDefinition(characterId))
            .ToArray();
        var repository = TestContentFactory.CreateRepository(
            characters: characterDefinitions,
            battles: [battle],
            battleEncounters: [encounter]);

        var state = new GameState();
        var party = new Party();
        foreach (var characterId in partyCharacterIds)
        {
            party.AddMember(TestContentFactory.CreateCharacterInstance(
                characterId,
                repository.GetCharacter(characterId),
                state.EquipmentInstanceFactory));
        }

        state.SetParty(party);
        return new GameSession(state, repository);
    }

    private static BattleDefinition CreateBattle(
        string id,
        int deploySlotCount,
        IReadOnlyList<string>? requiredCharacterIds = null) =>
        new()
        {
            Id = id,
            Name = id,
            MapId = "test_map",
            RequiredCharacterIds = requiredCharacterIds ?? [],
            Participants = Enumerable.Range(0, deploySlotCount)
                .Select(index => new BattleParticipantDefinition
                {
                    Position = new GridPosition(index, 0),
                    Team = 1,
                    Facing = 1,
                    PartyIndex = index,
                })
                .ToArray(),
            RandomParticipants = [],
        };

    private static BattleEncounterDefinition CreateEncounter(
        string id,
        bool allowSelection = true,
        IReadOnlyList<string>? requiredCharacterIds = null) =>
        new()
        {
            Id = id,
            BattleId = id.Replace("encounter", "battle", StringComparison.Ordinal),
            Deployment = new BattleEncounterDeploymentDefinition
            {
                AllowSelection = allowSelection,
                RequiredCharacterIds = requiredCharacterIds ?? [],
            },
        };
}
