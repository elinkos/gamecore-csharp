using System.Text.Json;
using StoryDsl;

namespace StoryDsl.Runtime.Tests;

public sealed class StorySessionTests
{
    [Fact]
    public async Task StorySession_RoundTripsSnapshotMidChoiceAndInteractionToCompletion()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "dialogue", "speaker": "Narrator", "text": "Line 1" },
                    {
                      "kind": "choice",
                      "prompt": { "speaker": "Narrator", "text": "Pick route" },
                      "options": [
                        { "text": "Skip", "steps": [] },
                        { "text": "Commit", "steps": [{ "kind": "command", "name": "mark", "args": ["chosen"] }] }
                      ]
                    },
                    {
                      "kind": "branch",
                      "cases": [
                        {
                          "when": ["pred", "marked", "chosen"],
                          "steps": [
                            {
                              "kind": "interaction",
                              "interaction": "challenge",
                              "properties": {},
                              "outcomes": {
                                "win": [{ "kind": "jump", "target": "end" }],
                                "lose": [{ "kind": "dialogue", "speaker": "Narrator", "text": "Lost" }]
                              }
                            }
                          ]
                        }
                      ]
                    }
                  ]
                },
                { "name": "end", "steps": [{ "kind": "dialogue", "speaker": "Narrator", "text": "Done" }] }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddCommand(new StoryInvocationSchema("mark", [new StoryParameterSchema("flag", StoryValueKind.String)]))
            .AddPredicate(new StoryInvocationSchema("marked", [new StoryParameterSchema("flag", StoryValueKind.String)]))
            .AddInteraction(new StoryInteractionSchema(
                "challenge",
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(["win", "lose"], StringComparer.Ordinal)));
        var program = new StoryCompiler().Compile("session.json", json, new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new RecordingStoryHost();
        var observer = new RecordingObserver();

        var session = new StorySession(program, new StoryRunRequest("start", MaxExecutedSteps: 100));
        var first = await session.AdvanceAsync(host, observer);
        Assert.Equal(StoryCursorStatus.AwaitingDialogue, first.Status);
        Assert.Equal("Line 1", first.Dialogue!.Text);

        await session.ContinueDialogueAsync(observer);
        var second = await session.AdvanceAsync(host, observer);
        Assert.Equal(StoryCursorStatus.AwaitingChoice, second.Status);
        Assert.Equal("Pick route", second.Choice!.Text);

        // Save mid-choice via source-generated StoryDslJsonContext and restore on a fresh session instance.
        var savedJson = JsonSerializer.Serialize(session.CaptureSnapshot(), StoryDslJsonContext.PortableDefault.StoryCursorSnapshot);
        var restoredSnapshot = JsonSerializer.Deserialize(savedJson, StoryDslJsonContext.PortableDefault.StoryCursorSnapshot);
        Assert.NotNull(restoredSnapshot);

        var restoredSession = StorySession.Restore(program, restoredSnapshot!);
        Assert.Equal(StoryCursorStatus.AwaitingChoice, restoredSession.Status);
        Assert.Equal("Pick route", restoredSession.CurrentState.Choice!.Text);

        await restoredSession.SubmitChoiceAsync(1, observer);
        var third = await restoredSession.AdvanceAsync(host, observer);
        Assert.Equal(StoryCursorStatus.AwaitingInteraction, third.Status);
        Assert.Equal("challenge", third.Interaction!.Kind);
        Assert.Contains("chosen", host.Flags);

        await restoredSession.SubmitInteractionResultAsync(new StoryInteractionResult("win"), observer);
        var fourth = await restoredSession.AdvanceAsync(host, observer);
        Assert.Equal(StoryCursorStatus.AwaitingDialogue, fourth.Status);
        Assert.Equal("end", fourth.SegmentId);
        Assert.Equal("Done", fourth.Dialogue!.Text);

        await restoredSession.ContinueDialogueAsync(observer);
        var completed = await restoredSession.AdvanceAsync(host, observer);
        Assert.Equal(StoryCursorStatus.Completed, completed.Status);
        Assert.Equal(StoryRunCompletion.Completed, restoredSession.ToRunResult().Completion);
        Assert.Contains(observer.Events, e => e is SegmentExitedEvent { SegmentId: "start", ExitedByJump: true });
        Assert.Contains(observer.Events, e => e is SegmentExitedEvent { SegmentId: "end", ExitedByJump: false });
    }

    [Fact]
    public async Task StorySession_UnwindsEmptyBranchAndRespectsBudget()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    {
                      "kind": "branch",
                      "cases": [{ "when": true, "steps": [] }]
                    },
                    { "kind": "dialogue", "speaker": "N", "text": "AfterBranch" },
                    { "kind": "jump", "target": "missing" }
                  ]
                }
              ]
            }
            """;
        var program = new StoryCompiler().Compile(
            "branch.json",
            json,
            new StoryCompileOptions { ValidateJumpTargets = false }).RequireProgram();
        var session = new StorySession(program, new StoryRunRequest("start", MaxExecutedSteps: 10));
        var host = new RecordingStoryHost();

        var dialogue = await session.AdvanceAsync(host);
        Assert.Equal(StoryCursorStatus.AwaitingDialogue, dialogue.Status);
        Assert.Equal("AfterBranch", dialogue.Dialogue!.Text);

        session.ContinueDialogue();
        var terminal = await session.AdvanceAsync(host);
        Assert.Equal(StoryCursorStatus.JumpedToMissingSegment, terminal.Status);
        Assert.Equal("missing", terminal.SegmentId);

        var budgetedSession = new StorySession(program, new StoryRunRequest("start", MaxExecutedSteps: 2));
        var budgetedDialogue = await budgetedSession.AdvanceAsync(host);
        Assert.Equal(StoryCursorStatus.AwaitingDialogue, budgetedDialogue.Status);
        budgetedSession.ContinueDialogue();
        var budgetExceeded = await budgetedSession.AdvanceAsync(host);
        Assert.Equal(StoryCursorStatus.StepBudgetExceeded, budgetExceeded.Status);
    }

    private sealed class RecordingStoryHost : IStoryHost
    {
        public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);

        public ValueTask PresentDialogueAsync(StoryDialogue dialogue, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask<int> SelectOptionAsync(StoryChoice choice, CancellationToken cancellationToken) =>
            ValueTask.FromResult(0);

        public ValueTask<StoryValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromResult(StoryValue.FromBoolean(false));

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<StoryValue> arguments,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(name == "marked" && arguments.Count > 0 && Flags.Contains(arguments[0].Text!));

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(StoryCommand command, CancellationToken cancellationToken)
        {
            if (command.Name == "mark" && command.Arguments.Count > 0)
            {
                Flags.Add(command.Arguments[0].Text!);
            }

            return ValueTask.FromResult(StoryCommandResult.Continue);
        }

        public ValueTask<StoryInteractionResult> ExecuteInteractionAsync(
            StoryInteraction interaction,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(new StoryInteractionResult("win"));
    }

    private sealed class RecordingObserver : IStoryObserver
    {
        public List<StoryExecutionEvent> Events { get; } = [];

        public ValueTask OnEventAsync(StoryExecutionEvent storyEvent, CancellationToken cancellationToken)
        {
            Events.Add(storyEvent);
            return ValueTask.CompletedTask;
        }
    }
}
