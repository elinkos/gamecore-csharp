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

    [Fact]
    public async Task StoryProgram_RoundTripsStoryValue_AndHandlesOptionalEmptyOutcomesAndNullFrames()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    {
                      "kind": "interaction",
                      "interaction": "notify",
                      "properties": { "flag": true, "score": 3.5, "label": "hi" }
                    },
                    {
                      "kind": "branch",
                      "cases": [
                        { "when": ["==", 3.5, 3.5], "steps": [{ "kind": "dialogue", "speaker": "N", "text": "OK" }] }
                      ]
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddInteraction(new StoryInteractionSchema(
                "notify",
                new HashSet<string>(["flag", "score", "label"], StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                RequiresOutcome: false));
        var program = new StoryCompiler().Compile("rt.json", json, new StoryCompileOptions { Schema = schema }).RequireProgram();

        // 1. NativeAOT 源生成序列化/反序列化 StoryProgram（含 StoryValue）
        var serialized = JsonSerializer.Serialize(program, StoryDslJsonContext.PortableDefault.StoryProgram);
        var roundTripped = JsonSerializer.Deserialize(serialized, StoryDslJsonContext.PortableDefault.StoryProgram);
        Assert.NotNull(roundTripped);
        var step = Assert.IsType<InteractionStep>(roundTripped!.Segments["start"].Steps[0]);
        Assert.True(step.Properties["flag"].Boolean);
        Assert.Equal(3.5, step.Properties["score"].Number);
        Assert.Equal("hi", step.Properties["label"].Text);

        // 2. RequiresOutcome: false 且无 outcomes 时推进不死锁
        var session = new StorySession(roundTripped, new StoryRunRequest("start", MaxExecutedSteps: 10));
        var host = new RecordingStoryHost();
        Assert.Equal(StoryCursorStatus.AwaitingInteraction, (await session.AdvanceAsync(host)).Status);
        session.SubmitInteractionResult(new StoryInteractionResult("ignored"));
        var next = await session.AdvanceAsync(host);
        Assert.Equal(StoryCursorStatus.AwaitingDialogue, next.Status);
        Assert.Equal("OK", next.Dialogue!.Text);

        // 3. Restore 拒绝 null Frames（抛 StoryExecutionException 而非 ArgumentNullException）
        Assert.Throws<StoryExecutionException>(() =>
            StorySession.Restore(roundTripped, new StoryCursorSnapshot(
                StoryCursorSnapshot.CurrentVersion, "start", false, null!, 0, 10, StoryCursorStatus.Ready)));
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
