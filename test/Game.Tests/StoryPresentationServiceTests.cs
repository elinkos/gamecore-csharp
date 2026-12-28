using Game.Application;
using Game.Content.Loading;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Serialization;
using Game.Core.Story;
using System.Text.Json;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class StoryPresentationServiceTests
{
    private static string RealContentDirectoryPath =>
        Path.Combine(AppContext.BaseDirectory, "data");

    [Fact]
    public void BuildReport_ProjectsStoryPresentationWithoutExecutingRuntime()
    {
        var session = CreateStorySession();

        var report = session.StoryPresentationService.BuildReport();

        Assert.True(report.IsStructurallyReady);
        Assert.Equal(2, report.ScriptCount);
        Assert.Equal(3, report.SegmentCount);
        Assert.Equal(6, report.DialogueCount);
        Assert.Equal(1, report.ChoiceCount);
        Assert.Equal(2, report.ChoiceOptionCount);
        Assert.Equal(2, report.CommandCount);
        Assert.Equal(1, report.BattleCount);
        Assert.Equal(1, report.BranchCount);
        Assert.Equal(1, report.JumpCount);
        Assert.Equal(0, report.UnsupportedCommandCount);
        Assert.Equal(0, report.ErrorCount);
        Assert.Contains(report.CommandUsages, usage => usage.Name == "music" && usage.IsKnown);
        Assert.Contains(report.CommandUsages, usage => usage.Name == "item" && usage.IsKnown);
        Assert.Contains(report.BattleUsages, usage =>
            usage.EncounterId == "encounter_bandits" &&
            usage.CanResolve &&
            usage.AppliesResultProjection);
        Assert.Contains(report.Segments, segment =>
            segment.SegmentId == "intro" &&
            segment.Speakers.Contains("Narrator") &&
            segment.Commands.Contains("music") &&
            segment.BattleEncounterIds.Contains("encounter_bandits") &&
            segment.JumpTargets.Contains("ending"));
    }

    [Fact]
    public void BuildReport_FlagsMissingReferencesAndUnknownCommands()
    {
        var script = new StoryScript(
            1,
            [
                new Segment(
                    "broken",
                    [
                        new CommandStep("not_supported_yet", []),
                        new JumpStep("missing_segment"),
                        new BattleStep(
                            "missing_encounter",
                            new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                            {
                                [BattleOutcome.Win] = [new DialogueStep("Narrator", "Win.")],
                            }),
                    ]),
            ]);
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(storyScripts: [script]));

        var report = session.StoryPresentationService.BuildReport();

        Assert.False(report.IsStructurallyReady);
        Assert.Equal(1, report.UnsupportedCommandCount);
        Assert.Equal(2, report.MissingReferenceCount);
        Assert.Contains(report.Issues, issue =>
            issue.Code == "story_unknown_command" &&
            issue.TargetId == "not_supported_yet" &&
            issue.Severity == StoryPresentationIssueSeverities.Warning);
        Assert.Contains(report.Issues, issue =>
            issue.Code == "story_missing_jump_target" &&
            issue.TargetId == "missing_segment" &&
            issue.Severity == StoryPresentationIssueSeverities.Error);
        Assert.Contains(report.Issues, issue =>
            issue.Code == "story_missing_battle_encounter" &&
            issue.TargetId == "missing_encounter" &&
            issue.Severity == StoryPresentationIssueSeverities.Error);
    }

    [Fact]
    public void BuildReport_WarnsWhenProjectedStoryBattleOutcomeAlsoWritesBack()
    {
        var battle = new BattleDefinition
        {
            Id = "battle_duplicate_projection",
            Name = "Duplicate Projection Battle",
            MapId = "test_battle_map",
        };
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_duplicate_projection",
            Name = "Duplicate Projection Encounter",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "Projection journal.",
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "after_win",
                    },
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = 100,
                        },
                        new BattleResultItemEffectDefinition
                        {
                            ItemId = "potion",
                            Quantity = 1,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "battle_won",
                        },
                    ],
                },
            ],
        };
        var script = new StoryScript(
            1,
            [
                new Segment(
                    "intro",
                    [
                        new BattleStep(
                            encounter.Id,
                            new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                            {
                                [BattleOutcome.Win] =
                                [
                                    new CommandStep("log", [new LiteralExprNode(ExprValue.FromString("Outcome journal."))]),
                                    new CommandStep("get_money", [new LiteralExprNode(ExprValue.FromNumber(50))]),
                                    new CommandStep("item", [new LiteralExprNode(ExprValue.FromString("potion")), new LiteralExprNode(ExprValue.FromNumber(1))]),
                                    new CommandStep("set_flag", [new LiteralExprNode(ExprValue.FromString("battle_won"))]),
                                    new JumpStep("after_win"),
                                ],
                            },
                            ApplyResultProjection: true),
                    ]),
                new Segment("after_win", [new DialogueStep("Narrator", "Done.")]),
            ]);
        var repository = TestContentFactory.CreateRepository(
            storyScripts: [script],
            battles: [battle],
            battleEncounters: [encounter],
            items:
            [
                new NormalItemDefinition
                {
                    Id = "potion",
                    Name = "Potion",
                    Type = ItemType.Consumable,
                },
            ]);
        var session = new GameSession(new GameState(), repository);

        var report = session.StoryPresentationService.BuildReport();

        var issues = report.Issues
            .Where(issue => issue.Code == StoryPresentationService.IssueStoryBattleProjectionDuplicateWriteback)
            .ToArray();
        Assert.Equal(5, issues.Length);
        Assert.All(issues, issue =>
        {
            Assert.Equal(StoryPresentationIssueSeverities.Warning, issue.Severity);
            Assert.Equal("intro", issue.SegmentId);
            Assert.Equal("encounter_duplicate_projection:win", issue.TargetId);
        });
        Assert.Contains(issues, issue => issue.Message.Contains("journal logs", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("silver rewards or costs", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("item rewards or costs", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("story flags", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Message.Contains("story follow-up flow", StringComparison.Ordinal));
        Assert.Equal(0, report.ErrorCount);
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void RealContent_CanBuildPresentationReportWithoutSideEffects()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(gameConfig.InitialPartyCharacterIds);
        var silverBefore = state.Currency.Silver;
        var goldBefore = state.Currency.Gold;
        var journalCountBefore = state.Journal.Entries.Count;
        var battleHistoryCountBefore = state.BattleHistory.Entries.Count;
        var session = new GameSession(state, repository, config: gameConfig);

        var report = session.StoryPresentationService.BuildReport();

        Assert.Equal(repository.GetStoryPrograms().Count, report.ScriptCount);
        Assert.Equal(repository.GetStorySegments().Count, report.SegmentCount);
        Assert.True(report.DialogueCount > 0);
        Assert.True(report.CommandCount > 0);
        Assert.True(report.KnownCommandCount > 0);
        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(goldBefore, session.State.Currency.Gold);
        Assert.Equal(journalCountBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryCountBefore, session.State.BattleHistory.Entries.Count);
    }

    [Fact]
    public void ReadinessScan_IncludesStoryPresentationChecks()
    {
        var session = CreateStorySession();

        var report = session.GameFrameworkReadinessService.Scan();

        Assert.Contains(report.Checks, check =>
            check.Id == "story.presentation_projection" &&
            check.Passed);
        Assert.Contains(report.Checks, check =>
            check.Id == "story.command_contract" &&
            check.Passed);
    }

    private static GameSession CreateStorySession()
    {
        var battle = new BattleDefinition
        {
            Id = "battle_bandits",
            Name = "Bandits",
            MapId = "test_battle_map",
        };
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_bandits",
            Name = "Bandit Encounter",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = "win",
                },
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    JournalLog = "lose",
                },
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Timeout,
                    JournalLog = "timeout",
                },
            ],
        };
        var firstScript = new StoryScript(
            1,
            [
                new Segment(
                    "intro",
                    [
                        new DialogueStep("Narrator", "A test scene starts."),
                        new CommandStep("music", [new LiteralExprNode(ExprValue.FromString("bgm.test"))]),
                        new ChoiceStep(
                            new ChoicePrompt("Narrator", "Choose."),
                            [
                                new ChoiceOption(
                                    "Fight",
                                    [
                                        new BattleStep(
                                            "encounter_bandits",
                                            new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                                            {
                                                [BattleOutcome.Win] = [new CommandStep("item", [new LiteralExprNode(ExprValue.FromString("potion")), new LiteralExprNode(ExprValue.FromNumber(1))])],
                                                [BattleOutcome.Lose] = [new DialogueStep("Narrator", "Lost.")],
                                                [BattleOutcome.Timeout] = [new DialogueStep("Narrator", "Timeout.")],
                                            },
                                            ApplyResultProjection: true),
                                    ]),
                                new ChoiceOption("Leave", [new JumpStep("ending")]),
                            ]),
                    ]),
            ]);
        var secondScript = new StoryScript(
            1,
            [
                new Segment(
                    "ending",
                    [
                        new BranchStep(
                            [new BranchCase(new LiteralExprNode(ExprValue.FromBoolean(true)), [new DialogueStep("Narrator", "Done.")])],
                            [new DialogueStep("Narrator", "Fallback.")]),
                    ]),
                new Segment("unused", [new DialogueStep("Narrator", "Unused but valid.")]),
            ]);
        var repository = TestContentFactory.CreateRepository(
            storyScripts: [firstScript, secondScript],
            battles: [battle],
            battleEncounters: [encounter],
            items:
            [
                new NormalItemDefinition
                {
                    Id = "potion",
                    Name = "Potion",
                    Type = ItemType.Consumable,
                },
            ]);
        return new GameSession(new GameState(), repository);
    }

    private static GameConfig LoadGameConfig()
    {
        var path = Path.Combine(RealContentDirectoryPath, "game-config.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GameConfig>(json, GameJson.Default)
               ?? throw new InvalidOperationException($"Unable to deserialize game config: {path}");
    }
}
