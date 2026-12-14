using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class BattleEncounterFlowServiceTests
{
    [Fact]
    public async Task RunProjectedBattleAndHandleActionAsync_SelectsCombatantsAppliesProjectionAndForwardsActionResult()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var storyScript = new StoryScript(1, [new Segment("after_gate", [])]);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate encounter",
            BattleId = battle.Id,
            Deployment = new BattleEncounterDeploymentDefinition
            {
                RequiredCharacterIds = ["hero"],
            },
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = 25,
                        },
                    ],
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "after_gate",
                    },
                },
            ],
        };
        var session = CreateSession(
            battle,
            encounter,
            [heroDefinition, allyDefinition],
            storyScripts: [storyScript]);
        AddPartyMember(session.State, "hero", heroDefinition);
        AddPartyMember(session.State, "ally", allyDefinition);
        var battleHost = new RecordingBattleHost(
            selectedCharacterIds: [["hero", "ally"]],
            battleResults: [true]);
        var actionHost = new RecordingActionResultHost();

        var result = await session.BattleEncounterFlowService.RunProjectedBattleAndHandleActionAsync(
            battleHost,
            actionHost,
            encounter.Id);

        Assert.True(result.IsWin);
        Assert.Equal(BattleResultProjectionOutcomes.Win, result.Outcome);
        Assert.True(result.Projection.HasProjection);
        Assert.Equal(BattleResultProjectionOutcomes.Win, result.Projection.Outcome);
        var appliedEffect = Assert.Single(result.Projection.AppliedEffects);
        Assert.Equal("currency", appliedEffect.Kind);
        Assert.Equal(BattleResultProjectionCurrencies.Silver, appliedEffect.TargetId);
        Assert.Equal(25, appliedEffect.Amount);
        Assert.Same(result.Projection.HistoryEntry, Assert.Single(session.State.BattleHistory.Entries));
        Assert.Equal(encounter.Id, result.EncounterId);
        Assert.Equal(battle.Id, result.BattleId);
        Assert.Equal(["hero", "ally"], result.SelectedCharacterIds);
        Assert.Equal(25, session.State.Currency.Silver);

        var selection = Assert.Single(battleHost.SelectionRequests);
        Assert.Equal(battle.Id, selection.BattleId);
        Assert.Contains("hero", selection.RequiredCharacterIds);

        var request = Assert.IsType<OrdinaryBattleRequest>(Assert.Single(battleHost.BattleRequests));
        Assert.Equal(battle.Id, request.BattleId);
        Assert.Equal(["hero", "ally"], request.SelectedCharacterIds);

        var actionResult = Assert.Single(actionHost.ActionResults);
        Assert.Equal(GameActionOutcome.StoryRequested, actionResult.Outcome);
        Assert.Equal("after_gate", actionResult.TargetId);
    }

    [Fact]
    public async Task RunProjectedBattleAsync_LoseProjectionAppliesFailureWriteback()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = -30,
                            ClampSpendToAvailable = true,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "gate_failed",
                        },
                    ],
                },
            ],
        };
        var session = CreateSession(battle, encounter, [heroDefinition, allyDefinition]);
        session.State.Currency.AddSilver(12);
        AddPartyMember(session.State, "hero", heroDefinition);
        AddPartyMember(session.State, "ally", allyDefinition);
        var battleHost = new RecordingBattleHost(
            selectedCharacterIds: [["hero", "ally"]],
            battleResults: [false]);

        var result = await session.BattleEncounterFlowService.RunProjectedBattleAsync(
            battleHost,
            encounter.Id);

        Assert.False(result.IsWin);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, result.Outcome);
        Assert.True(result.Projection.HasProjection);
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.True(session.State.Story.TryGetVariable("gate_failed", out var flag));
        Assert.True(flag.AsBoolean("gate_failed"));
        Assert.Collection(
            result.Projection.AppliedEffects,
            effect =>
            {
                Assert.Equal("currency", effect.Kind);
                Assert.Equal(BattleResultProjectionCurrencies.Silver, effect.TargetId);
                Assert.Equal(-12, effect.Amount);
            },
            effect =>
            {
                Assert.Equal("set_flag", effect.Kind);
                Assert.Equal("gate_failed", effect.TargetId);
            });

        var entry = Assert.Single(session.State.BattleHistory.Entries);
        Assert.Same(entry, result.Projection.HistoryEntry);
        Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, entry.Kind);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, entry.Outcome);
        Assert.True(entry.Projection!.HasProjection);
        Assert.Equal(2, entry.Projection.EffectCount);
    }

    [Fact]
    public async Task RunProjectedBattleAsync_PreservesTimeoutOutcome()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var battle = CreateBattle("battle_gate", deploySlots: 1);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Timeout,
                    Effects =
                    [
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "gate_timeout",
                        },
                    ],
                },
            ],
        };
        var session = CreateSession(battle, encounter, [heroDefinition]);
        AddPartyMember(session.State, "hero", heroDefinition);
        var battleHost = new RecordingBattleHost(
            selectedCharacterIds: [["hero"]],
            battleOutcomes: [BattleResultProjectionOutcomes.Timeout]);

        var result = await session.BattleEncounterFlowService.RunProjectedBattleAsync(
            battleHost,
            encounter.Id);

        Assert.False(result.IsWin);
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, result.Outcome);
        Assert.True(session.State.Story.TryGetVariable("gate_timeout", out var flag));
        Assert.True(flag.AsBoolean("gate_timeout"));
        Assert.Equal(BattleResultProjectionOutcomes.Timeout, result.Projection.Outcome);
    }

    [Fact]
    public async Task RunBattleAsync_AutoSelectsWhenEncounterDisallowsSelection()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            Deployment = new BattleEncounterDeploymentDefinition
            {
                AllowSelection = false,
                RequiredCharacterIds = ["ally"],
            },
        };
        var session = CreateSession(battle, encounter, [heroDefinition, allyDefinition]);
        AddPartyMember(session.State, "hero", heroDefinition);
        AddPartyMember(session.State, "ally", allyDefinition);
        var battleHost = new RecordingBattleHost(
            selectedCharacterIds: [],
            battleResults: [false]);

        var result = await session.BattleEncounterFlowService.RunBattleAsync(
            battleHost,
            encounter.Id);

        Assert.False(result.IsWin);
        Assert.Empty(battleHost.SelectionRequests);
        Assert.Equal(["hero", "ally"], result.SelectedCharacterIds);

        var request = Assert.IsType<OrdinaryBattleRequest>(Assert.Single(battleHost.BattleRequests));
        Assert.Equal(["hero", "ally"], request.SelectedCharacterIds);
    }

    [Fact]
    public async Task RunBattleAsync_RejectsSelectionMissingRequiredCharacter()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var allyDefinition = TestContentFactory.CreateCharacterDefinition("ally");
        var battle = CreateBattle("battle_gate", deploySlots: 2);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            Deployment = new BattleEncounterDeploymentDefinition
            {
                RequiredCharacterIds = ["hero"],
            },
        };
        var session = CreateSession(battle, encounter, [heroDefinition, allyDefinition]);
        AddPartyMember(session.State, "hero", heroDefinition);
        AddPartyMember(session.State, "ally", allyDefinition);
        var battleHost = new RecordingBattleHost(
            selectedCharacterIds: [["ally"]],
            battleResults: [true]);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.BattleEncounterFlowService.RunBattleAsync(battleHost, encounter.Id).AsTask());

        Assert.Contains("requires character 'hero'", exception.Message, StringComparison.Ordinal);
        Assert.Empty(battleHost.BattleRequests);
    }

    private static GameSession CreateSession(
        BattleDefinition battle,
        BattleEncounterDefinition encounter,
        IEnumerable<CharacterDefinition> characters,
        IEnumerable<StoryScript>? storyScripts = null)
    {
        var repository = TestContentFactory.CreateRepository(
            characters: characters,
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts: storyScripts);
        return new GameSession(new GameState(), repository);
    }

    private static void AddPartyMember(
        GameState state,
        string id,
        CharacterDefinition definition)
    {
        var character = TestContentFactory.CreateCharacterInstance(
            id,
            definition,
            state.EquipmentInstanceFactory);
        state.Party.AddMember(character);
    }

    private static BattleDefinition CreateBattle(string id, int deploySlots)
    {
        var participants = Enumerable
            .Range(0, deploySlots)
            .Select(static index => new BattleParticipantDefinition
            {
                Team = 1,
                PartyIndex = index,
                Position = new GridPosition(index, 0),
            })
            .Concat(
            [
                new BattleParticipantDefinition
                {
                    Team = 2,
                    CharacterId = "enemy",
                    Position = new GridPosition(3, 0),
                },
            ])
            .ToArray();

        return new BattleDefinition
        {
            Id = id,
            Name = id,
            MapId = "test_map",
            Participants = participants,
        };
    }

    private sealed class RecordingBattleHost : ISpecialBattleRuntimeHost
    {
        private readonly Queue<IReadOnlyList<string>> _selectedCharacterIds;
        private readonly Queue<string> _battleOutcomes;

        public RecordingBattleHost(
            IEnumerable<IReadOnlyList<string>> selectedCharacterIds,
            IEnumerable<bool> battleResults)
            : this(
                selectedCharacterIds,
                battleResults.Select(static result =>
                    result
                        ? BattleResultProjectionOutcomes.Win
                        : BattleResultProjectionOutcomes.Lose))
        {
        }

        public RecordingBattleHost(
            IEnumerable<IReadOnlyList<string>> selectedCharacterIds,
            IEnumerable<string> battleOutcomes)
        {
            _selectedCharacterIds = new Queue<IReadOnlyList<string>>(selectedCharacterIds);
            _battleOutcomes = new Queue<string>(battleOutcomes);
        }

        public List<CombatantSelectionRequest> SelectionRequests { get; } = [];

        public List<SpecialBattleRequest> BattleRequests { get; } = [];

        public ValueTask<IReadOnlyList<string>> SelectCombatantsAsync(
            CombatantSelectionRequest request,
            CancellationToken cancellationToken)
        {
            SelectionRequests.Add(request);
            return ValueTask.FromResult(_selectedCharacterIds.Dequeue());
        }

        public ValueTask<bool> RunBattleAsync(
            SpecialBattleRequest request,
            CancellationToken cancellationToken)
        {
            BattleRequests.Add(request);
            var outcome = BattleResultProjectionOutcomes.Normalize(_battleOutcomes.Dequeue());
            return ValueTask.FromResult(
                string.Equals(outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal));
        }

        public ValueTask<string> RunBattleForOutcomeAsync(
            SpecialBattleRequest request,
            CancellationToken cancellationToken)
        {
            BattleRequests.Add(request);
            return ValueTask.FromResult(_battleOutcomes.Dequeue());
        }
    }

    private sealed class RecordingActionResultHost : IGameActionResultHost
    {
        public List<GameActionResult> ActionResults { get; } = [];

        public ValueTask HandleActionResultAsync(
            GameActionResult actionResult,
            CancellationToken cancellationToken)
        {
            ActionResults.Add(actionResult);
            return ValueTask.CompletedTask;
        }
    }
}
