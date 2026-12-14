using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class BattleEncounterResultPreviewServiceTests
{
    [Fact]
    public void GetPreview_ReturnsConfiguredOutcomeConsequencesWithoutApplyingSideEffects()
    {
        var battle = CreateBattle("battle_gate");
        var potion = CreateNormalItem("healing_potion", "Healing Potion");
        var storyScript = new StoryScript(1, [new Segment("after_gate", [])]);
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            Name = "Gate Encounter",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "Gate cleared.",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "after_gate",
                    },
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = 120,
                        },
                        new BattleResultItemEffectDefinition
                        {
                            ItemId = potion.Id,
                            Quantity = 2,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "gate_cleared",
                        },
                    ],
                },
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Gold,
                            Amount = -3,
                            ClampSpendToAvailable = true,
                        },
                        new BattleResultClearStoryFlagEffectDefinition
                        {
                            Flag = "gate_pending",
                        },
                    ],
                },
            ],
        };
        var session = CreateSession(
            battle,
            encounter,
            items: [potion],
            storyScripts: [storyScript]);

        var preview = session.BattleEncounterResultPreviewService.GetPreview(encounter.Id);

        Assert.Equal(encounter.Id, preview.EncounterId);
        Assert.Equal("Gate Encounter", preview.EncounterName);
        Assert.Equal(battle.Id, preview.BattleId);
        Assert.Equal("Gate Battle", preview.BattleName);
        Assert.True(preview.HasAnyProjection);
        Assert.Equal(
            [
                BattleResultProjectionOutcomes.Win,
                BattleResultProjectionOutcomes.Lose,
                BattleResultProjectionOutcomes.Timeout,
            ],
            preview.Outcomes.Select(static outcome => outcome.Outcome).ToArray());

        var win = preview.Outcomes[0];
        Assert.True(win.HasProjection);
        Assert.Equal("configured", win.Status);
        Assert.True(win.HasWorldWriteback);
        Assert.Equal("Gate cleared.", win.JournalLog);
        Assert.NotNull(win.Flow);
        Assert.Equal(InteractionFlowKind.Story, win.Flow!.Kind);
        Assert.Equal("after_gate", win.Flow.TargetId);
        Assert.Equal("after_gate", win.Flow.TargetName);
        Assert.Collection(
            win.Effects,
            effect =>
            {
                Assert.Equal("currency", effect.Type);
                Assert.Equal(BattleResultProjectionCurrencies.Silver, effect.TargetId);
                Assert.Equal("silver", effect.TargetName);
                Assert.Equal(120, effect.Amount);
                Assert.False(effect.ClampSpendToAvailable);
            },
            effect =>
            {
                Assert.Equal("item", effect.Type);
                Assert.Equal(potion.Id, effect.TargetId);
                Assert.Equal("Healing Potion", effect.TargetName);
                Assert.Equal(2, effect.Amount);
            },
            effect =>
            {
                Assert.Equal("set_flag", effect.Type);
                Assert.Equal("gate_cleared", effect.TargetId);
            });

        var lose = preview.Outcomes[1];
        Assert.True(lose.HasProjection);
        Assert.Equal("configured", lose.Status);
        Assert.Null(lose.JournalLog);
        Assert.Null(lose.Flow);
        Assert.Collection(
            lose.Effects,
            effect =>
            {
                Assert.Equal("currency", effect.Type);
                Assert.Equal(BattleResultProjectionCurrencies.Gold, effect.TargetId);
                Assert.Equal("gold", effect.TargetName);
                Assert.Equal(-3, effect.Amount);
                Assert.True(effect.ClampSpendToAvailable);
            },
            effect =>
            {
                Assert.Equal("clear_flag", effect.Type);
                Assert.Equal("gate_pending", effect.TargetId);
            });

        var timeout = preview.Outcomes[2];
        Assert.False(timeout.HasProjection);
        Assert.Equal("missing_projection", timeout.Status);
        Assert.False(timeout.HasWorldWriteback);
        Assert.Empty(timeout.Effects);

        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(0, session.State.Currency.Gold);
        Assert.Empty(session.State.Journal.Entries);
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.False(session.State.Story.TryGetVariable("gate_cleared", out _));
    }

    [Fact]
    public void GetOutcomePreview_ProjectionWithoutWritebackIsExplicit()
    {
        var battle = CreateBattle("battle_gate");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Timeout,
                },
            ],
        };
        var session = CreateSession(battle, encounter);
        var request = session.BattleEncounterService.Resolve(encounter.Id);

        var preview = session.BattleEncounterResultPreviewService.GetOutcomePreview(
            request,
            BattleResultProjectionOutcomes.Timeout);

        Assert.Equal(BattleResultProjectionOutcomes.Timeout, preview.Outcome);
        Assert.True(preview.HasProjection);
        Assert.Equal("projection_without_writeback", preview.Status);
        Assert.False(preview.HasWorldWriteback);
        Assert.Null(preview.JournalLog);
        Assert.Null(preview.Flow);
        Assert.Empty(preview.Effects);
    }

    [Fact]
    public void GetCoverage_ReportsMissingAndEmptyOutcomeProjectionsAcrossEncounters()
    {
        var fullBattle = CreateBattle("encounter_full", "Full Battle");
        var partialBattle = CreateBattle("encounter_partial", "Partial Battle");
        var emptyBattle = CreateBattle("encounter_empty", "Empty Battle");
        var fullEncounter = new BattleEncounterDefinition
        {
            Id = fullBattle.Id,
            Name = "Full Encounter",
            BattleId = fullBattle.Id,
            ResultProjections =
            [
                CreateJournalProjection(BattleResultProjectionOutcomes.Win),
                CreateJournalProjection(BattleResultProjectionOutcomes.Lose),
                CreateJournalProjection(BattleResultProjectionOutcomes.Timeout),
            ],
        };
        var partialEncounter = new BattleEncounterDefinition
        {
            Id = partialBattle.Id,
            Name = "Partial Encounter",
            BattleId = partialBattle.Id,
            ResultProjections =
            [
                CreateJournalProjection(BattleResultProjectionOutcomes.Win),
            ],
        };
        var emptyEncounter = new BattleEncounterDefinition
        {
            Id = emptyBattle.Id,
            Name = "Empty Timeout Encounter",
            BattleId = emptyBattle.Id,
            ResultProjections =
            [
                CreateJournalProjection(BattleResultProjectionOutcomes.Win),
                CreateJournalProjection(BattleResultProjectionOutcomes.Lose),
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Timeout,
                },
            ],
        };
        var session = CreateSession(
            [fullBattle, partialBattle, emptyBattle],
            [fullEncounter, partialEncounter, emptyEncounter]);

        var coverage = session.BattleEncounterResultPreviewService.GetCoverage();

        Assert.False(coverage.IsComplete);
        Assert.Equal(3, coverage.EncounterCount);
        Assert.Equal(1, coverage.FullyConfiguredCount);
        Assert.Equal(2, coverage.MissingProjectionCount);
        Assert.Equal(1, coverage.ProjectionWithoutWritebackCount);
        Assert.Equal(3, coverage.IssueCount);

        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == emptyEncounter.Id &&
                issue.EncounterName == "Empty Timeout Encounter" &&
                issue.BattleId == emptyBattle.Id &&
                issue.BattleName == "Empty Battle" &&
                issue.Outcome == BattleResultProjectionOutcomes.Timeout &&
                issue.Status == BattleEncounterResultPreviewService.StatusProjectionWithoutWriteback);
        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == partialEncounter.Id &&
                issue.Outcome == BattleResultProjectionOutcomes.Lose &&
                issue.Status == BattleEncounterResultPreviewService.StatusMissingProjection);
        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == partialEncounter.Id &&
                issue.Outcome == BattleResultProjectionOutcomes.Timeout &&
                issue.Status == BattleEncounterResultPreviewService.StatusMissingProjection);

        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(0, session.State.Currency.Gold);
        Assert.Empty(session.State.Journal.Entries);
        Assert.Empty(session.State.BattleHistory.Entries);
    }

    [Fact]
    public void GetCoverage_ReportsProjectionReferenceIssuesWithoutApplyingSideEffects()
    {
        var battle = CreateBattle("encounter_reference_gaps", "Reference Gap Battle");
        var encounter = new BattleEncounterDefinition
        {
            Id = battle.Id,
            Name = "Reference Gap Encounter",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    Effects =
                    [
                        new BattleResultItemEffectDefinition
                        {
                            ItemId = "missing_reward",
                            Quantity = 1,
                        },
                    ],
                },
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "missing_after_battle",
                    },
                },
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Timeout,
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Map,
                    },
                },
            ],
        };
        var session = CreateSession(battle, encounter);

        var coverage = session.BattleEncounterResultPreviewService.GetCoverage();

        Assert.False(coverage.IsComplete);
        Assert.Equal(1, coverage.EncounterCount);
        Assert.Equal(0, coverage.FullyConfiguredCount);
        Assert.Equal(0, coverage.MissingProjectionCount);
        Assert.Equal(0, coverage.ProjectionWithoutWritebackCount);
        Assert.Equal(3, coverage.ReferenceIssueCount);
        Assert.Equal(3, coverage.IssueCount);
        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == encounter.Id &&
                issue.Outcome == BattleResultProjectionOutcomes.Win &&
                issue.Status == BattleEncounterResultPreviewService.StatusMissingItemReference &&
                issue.Detail == "item:missing_reward");
        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == encounter.Id &&
                issue.Outcome == BattleResultProjectionOutcomes.Lose &&
                issue.Status == BattleEncounterResultPreviewService.StatusMissingFlowReference &&
                issue.Detail == "flow:story:missing_after_battle");
        Assert.Contains(
            coverage.Issues,
            issue =>
                issue.EncounterId == encounter.Id &&
                issue.Outcome == BattleResultProjectionOutcomes.Timeout &&
                issue.Status == BattleEncounterResultPreviewService.StatusMissingFlowTarget &&
                issue.Detail == "flow:map");

        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(0, session.State.Currency.Gold);
        Assert.Empty(session.State.Journal.Entries);
        Assert.Empty(session.State.BattleHistory.Entries);
    }

    [Fact]
    public void GetPreviews_ReturnsEncountersInStableIdOrder()
    {
        var secondBattle = CreateBattle("encounter_second");
        var firstBattle = CreateBattle("encounter_first");
        var session = CreateSession(
            [secondBattle, firstBattle],
            [
                new BattleEncounterDefinition
                {
                    Id = secondBattle.Id,
                    BattleId = secondBattle.Id,
                },
                new BattleEncounterDefinition
                {
                    Id = firstBattle.Id,
                    BattleId = firstBattle.Id,
                },
            ]);

        var previews = session.BattleEncounterResultPreviewService.GetPreviews();

        Assert.Equal(
            ["encounter_first", "encounter_second"],
            previews.Select(static preview => preview.EncounterId).ToArray());
    }

    private static GameSession CreateSession(
        BattleDefinition battle,
        BattleEncounterDefinition encounter,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<StoryScript>? storyScripts = null) =>
        CreateSession([battle], [encounter], items, storyScripts);

    private static GameSession CreateSession(
        IEnumerable<BattleDefinition> battles,
        IEnumerable<BattleEncounterDefinition> encounters,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<StoryScript>? storyScripts = null)
    {
        var repository = TestContentFactory.CreateRepository(
            battles: battles,
            battleEncounters: encounters,
            items: items,
            storyScripts: storyScripts);
        return new GameSession(new GameState(), repository);
    }

    private static BattleResultProjectionDefinition CreateJournalProjection(string outcome) =>
        new()
        {
            Outcome = outcome,
            JournalLog = $"{outcome} journal",
        };

    private static NormalItemDefinition CreateNormalItem(string id, string name) =>
        new()
        {
            Id = id,
            Name = name,
            Type = ItemType.Consumable,
        };

    private static BattleDefinition CreateBattle(string id, string? name = null) =>
        new()
        {
            Id = id,
            Name = name ?? "Gate Battle",
            MapId = "test_map",
            Participants = [],
            RandomParticipants = [],
        };
}
