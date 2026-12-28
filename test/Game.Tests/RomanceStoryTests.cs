using System.Text.Json;
using Game.Application;
using Game.Core.Ending;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Romance;
using Game.Core.Serialization;
using Game.Core.Story;

using Game.Foundation.Serialization;

namespace Game.Tests;

public sealed class RomanceStoryTests
{
    [Fact]
    public async Task RomanceCommandsAndPredicates_UseRunState()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var dispatcher = new StoryCommandDispatcher(session, new ThrowingRuntimeHost());
        var evaluator = new StoryConditionEvaluator(session, new ThrowingRuntimeHost());

        await dispatcher.ExecuteCommandAsync("romance_affection", [ExprValue.FromString("heroine_a"), ExprValue.FromNumber(720)], default);
        await dispatcher.ExecuteCommandAsync("romance_trust", [ExprValue.FromString("heroine_a"), ExprValue.FromNumber(400)], default);
        await dispatcher.ExecuteCommandAsync("romance_stage", [ExprValue.FromString("heroine_a"), ExprValue.FromString("intimate")], default);
        await dispatcher.ExecuteCommandAsync("romance_flag", [ExprValue.FromString("heroine_a"), ExprValue.FromString("promise")], default);
        await dispatcher.ExecuteCommandAsync("romance_affection", [ExprValue.FromString("heroine_b"), ExprValue.FromNumber(700)], default);
        await dispatcher.ExecuteCommandAsync("romance_stage", [ExprValue.FromString("heroine_b"), ExprValue.FromString("intimate")], default);

        Assert.True(await evaluator.EvaluatePredicateAsync(
            "romance_affection_at_least",
            [ExprValue.FromString("heroine_a"), ExprValue.FromNumber(700)],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync(
            "romance_trust_at_least",
            [ExprValue.FromString("heroine_a"), ExprValue.FromNumber(400)],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync(
            "romance_stage_at_least",
            [ExprValue.FromString("heroine_a"), ExprValue.FromString("intimate")],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync(
            "romance_flag",
            [ExprValue.FromString("heroine_a"), ExprValue.FromString("promise")],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync("romance_conflict_ready", [], default));
    }

    [Fact]
    public void SaveGame_RoundTripsRomanceState()
    {
        var romance = new RomanceState();
        romance.ChangeAffection("heroine_a", 800);
        romance.ChangeTrust("heroine_a", 300);
        romance.ChangeJealousy("heroine_a", 40);
        romance.SetStage("heroine_a", RomanceStage.Locked);
        romance.SetFlag("heroine_a", "promise");
        var state = new GameState();
        state.SetRomance(romance);

        var saveGame = new GameSession(state, TestContentFactory.CreateRepository()).SaveGameService.CreateSave();
        var json = JsonSerializer.Serialize(saveGame, GameJson.Default);
        var roundTripped = JsonSerializer.Deserialize<SaveGame>(json, GameJson.Default);

        Assert.NotNull(roundTripped);
        var restored = roundTripped!.RestoreRomanceState();
        Assert.Equal(800, restored.GetAffection("heroine_a"));
        Assert.Equal(300, restored.GetTrust("heroine_a"));
        Assert.Equal(40, restored.GetJealousy("heroine_a"));
        Assert.Equal(RomanceStage.Locked, restored.GetStage("heroine_a"));
        Assert.True(restored.HasFlag("heroine_a", "promise"));
    }

    [Fact]
    public void EndingResolver_PicksHighestPrioritySatisfiedEnding()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.RomanceService.ChangeAffection("heroine_a", 800);
        session.RomanceService.SetStage("heroine_a", RomanceStage.Locked);
        session.RomanceService.ChangeAffection("heroine_b", 760);
        session.RomanceService.SetStage("heroine_b", RomanceStage.Intimate);

        var endings = new[]
        {
            new EndingDefinition
            {
                Id = "solo_a",
                Priority = 10,
                Type = EndingType.SoloRomance,
                Conditions =
                [
                    new EndingConditionDefinition
                    {
                        Type = EndingConditionTypes.RomanceLocked,
                        TargetId = "heroine_a",
                    },
                ],
            },
            new EndingDefinition
            {
                Id = "conflict",
                Priority = 100,
                Type = EndingType.Conflict,
                Conditions =
                [
                    new EndingConditionDefinition
                    {
                        Type = EndingConditionTypes.RomanceConflictReady,
                        Threshold = 700,
                        Value = "intimate",
                    },
                ],
            },
        };

        var resolved = session.EndingResolverService.ResolveBestEnding(endings);

        Assert.NotNull(resolved);
        Assert.Equal("conflict", resolved!.Id);
    }

    [Fact]
    public void RomanceDiagnosticService_ProjectsTargetsConflictAndResolvedEnding()
    {
        var endings = new[]
        {
            new EndingDefinition
            {
                Id = "conflict",
                Name = "Conflict",
                Priority = 100,
                Type = EndingType.Conflict,
                SegmentId = "ending_conflict",
                Conditions =
                [
                    new EndingConditionDefinition
                    {
                        Type = EndingConditionTypes.RomanceConflictReady,
                        Threshold = 650,
                        Value = "intimate",
                    },
                    new EndingConditionDefinition
                    {
                        Type = EndingConditionTypes.RomanceJealousyAtLeast,
                        TargetId = "heroine_a",
                        Threshold = 250,
                    },
                ],
            },
            new EndingDefinition
            {
                Id = "open",
                Priority = 1,
                Type = EndingType.Open,
                SegmentId = "ending_open",
                Conditions =
                [
                    new EndingConditionDefinition
                    {
                        Type = EndingConditionTypes.Always,
                    },
                ],
            },
        };
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(endings: endings));
        session.RomanceService.ChangeAffection("heroine_a", 720);
        session.RomanceService.ChangeTrust("heroine_a", 600);
        session.RomanceService.ChangeJealousy("heroine_a", 260);
        session.RomanceService.SetStage("heroine_a", RomanceStage.Intimate);
        session.RomanceService.SetFlag("heroine_a", "promise");
        session.RomanceService.ChangeAffection("heroine_b", 660);
        session.RomanceService.SetStage("heroine_b", RomanceStage.Intimate);

        var report = session.RomanceDiagnosticService.BuildReport();

        Assert.True(report.ConflictReady);
        Assert.Equal(2, report.ConflictTargetCount);
        Assert.Equal(260, report.MaxJealousy);
        Assert.Equal("critical", report.ConflictRisk);
        Assert.Equal("conflict", report.ResolvedEnding?.EndingId);
        Assert.Contains(report.Targets, target =>
            target.TargetId == "heroine_a" &&
            target.Stage == RomanceStageIds.Intimate &&
            target.Flags.Contains("promise"));
        Assert.Contains(report.EndingCandidates, ending =>
            ending.EndingId == "conflict" && ending.Satisfied);
    }

    [Fact]
    public async Task ResolveEndingCommand_JumpsToResolvedEndingSegment()
    {
        var script = new StoryScript(
            1,
            [
                new Segment(
                    "ending_start",
                    [
                        new CommandStep(
                            "resolve_ending",
                            [new LiteralExprNode(ExprValue.FromString("ending_fallback"))]),
                    ]),
                new Segment(
                    "ending_solo",
                    [
                        new DialogueStep("narrator", "solo"),
                    ]),
                new Segment(
                    "ending_fallback",
                    [
                        new DialogueStep("narrator", "fallback"),
                    ]),
            ]);
        var ending = new EndingDefinition
        {
            Id = "solo_a",
            Priority = 10,
            SegmentId = "ending_solo",
            Type = EndingType.SoloRomance,
            Conditions =
            [
                new EndingConditionDefinition
                {
                    Type = EndingConditionTypes.RomanceLocked,
                    TargetId = "heroine_a",
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            storyScripts: [script],
            endings: [ending]);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);
        session.RomanceService.SetStage("heroine_a", RomanceStage.Locked);

        await session.StoryService.ExecuteAsync("ending_start");

        Assert.Equal(["solo"], host.Dialogues.Select(static dialogue => dialogue.Text).ToArray());
        Assert.True(session.State.Story.TryGetVariable("ending_id", out var endingId));
        Assert.Equal("solo_a", endingId.AsString("ending_id"));
        Assert.True(session.State.Story.IsStoryCompleted("ending_solo"));
    }

    private sealed class ThrowingRuntimeHost : IRpgStoryHost
    {
        public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken) =>
            ValueTask.FromException(new InvalidOperationException("Dialogue should not be invoked."));

        public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromException<ExprValue>(new InvalidOperationException("Variable fallback should not be invoked."));

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<bool>(new InvalidOperationException("Predicate fallback should not be invoked."));

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<StoryCommandResult>(new InvalidOperationException("Command fallback should not be invoked."));

        public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken) =>
            ValueTask.FromException<int>(new InvalidOperationException("Choice should not be invoked."));

        public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken) =>
            ValueTask.FromException<BattleResolution>(new InvalidOperationException("Battle should not be invoked."));
    }

    private sealed class RecordingRuntimeHost : IRpgStoryHost
    {
        public List<DialogueContext> Dialogues { get; } = [];

        public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken)
        {
            Dialogues.Add(dialogue);
            return ValueTask.CompletedTask;
        }

        public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromResult(ExprValue.FromNumber(0));

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(false);

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(StoryCommandResult.None);

        public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken) =>
            ValueTask.FromResult(0);

        public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken) =>
            ValueTask.FromException<BattleResolution>(new InvalidOperationException("Battle should not be invoked."));
    }
}
