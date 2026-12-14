using StoryDsl;

namespace StoryDsl.Runtime.Tests;

public sealed class StoryRunnerTests
{
    [Fact]
    public async Task RunAsync_ExecutesChoiceBranchCommandInteractionAndJump()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "dialogue", "speaker": "Narrator", "text": "Begin" },
                    {
                      "kind": "choice",
                      "prompt": { "speaker": "Narrator", "text": "Choose" },
                      "options": [
                        { "text": "First", "steps": [] },
                        { "text": "Second", "steps": [{ "kind": "command", "name": "mark", "args": ["chosen"] }] }
                      ]
                    },
                    {
                      "kind": "branch",
                      "cases": [
                        { "when": ["pred", "marked", "chosen"], "steps": [{ "kind": "interaction", "interaction": "challenge", "properties": {}, "outcomes": { "win": [{ "kind": "jump", "target": "end" }] } }] }
                      ]
                    }
                  ]
                },
                { "name": "end", "steps": [{ "kind": "dialogue", "speaker": "Narrator", "text": "End" }] }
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
                new HashSet<string>(["win"], StringComparer.Ordinal)));
        var program = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new TestHost { SelectedOption = 1, InteractionOutcome = "win" };
        var observer = new TestObserver();

        var result = await new StoryRunner().RunAsync(program, new StoryRunRequest("start"), host, observer);

        Assert.Equal(StoryRunCompletion.Completed, result.Completion);
        Assert.Equal("end", result.FinalSegment);
        Assert.Equal(["Begin", "End"], host.Dialogues);
        Assert.Contains("chosen", host.Flags);
        Assert.Contains(observer.Events, item => item is SegmentExitedEvent { SegmentId: "start", ExitedByJump: true });
    }

    [Fact]
    public async Task RunAsync_StopsInfiniteJumpAtStepBudget()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                { "name": "loop", "steps": [{ "kind": "jump", "target": "loop" }] }
              ]
            }
            """;
        var options = new StoryCompileOptions
        {
            Schema = new StorySchema { RequireKnownCommands = false, RequireKnownPredicates = false },
        };
        var program = new StoryCompiler().Compile("loop.json", json, options).RequireProgram();

        var result = await new StoryRunner().RunAsync(program, new StoryRunRequest("loop", MaxExecutedSteps: 3), new TestHost());

        Assert.Equal(StoryRunCompletion.StepBudgetExceeded, result.Completion);
        Assert.Equal(3, result.ExecutedSteps);
    }

    [Fact]
    public async Task RunAsync_ShortCircuitsBooleanExpressions()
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
                      "cases": [{ "when": ["and", false, ["pred", "must_not_run"]], "steps": [] }],
                      "fallback": [{ "kind": "dialogue", "speaker": "N", "text": "fallback" }]
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema().AddPredicate(new StoryInvocationSchema("must_not_run", []));
        var program = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new TestHost { ThrowOnPredicate = true };

        var result = await new StoryRunner().RunAsync(program, new StoryRunRequest("start"), host);

        Assert.Equal(StoryRunCompletion.Completed, result.Completion);
        Assert.Equal(["fallback"], host.Dialogues);
    }

    [Fact]
    public async Task RunAsync_ExecutesHostDefinedNonGameWorkflow()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "review",
                  "steps": [
                    {
                      "kind": "interaction",
                      "interaction": "approval",
                      "properties": { "documentId": "proposal-42" },
                      "outcomes": {
                        "approved": [
                          { "kind": "dialogue", "speaker": "System", "text": "Approved" }
                        ],
                        "rejected": [
                          { "kind": "dialogue", "speaker": "System", "text": "Rejected" }
                        ]
                      }
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema().AddInteraction(new StoryInteractionSchema(
            "approval",
            new HashSet<string>(["documentId"], StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(["approved", "rejected"], StringComparer.Ordinal)));
        var program = new StoryCompiler().Compile(
            "approval.story.json",
            json,
            new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new TestHost { InteractionOutcome = "approved" };

        var result = await new StoryRunner().RunAsync(program, new StoryRunRequest("review"), host);

        Assert.Equal(StoryRunCompletion.Completed, result.Completion);
        Assert.Equal(["Approved"], host.Dialogues);
        var interaction = Assert.Single(host.Interactions);
        Assert.Equal("approval", interaction.Kind);
        Assert.Equal("proposal-42", interaction.Properties["documentId"].Text);
        Assert.Equal(["approved", "rejected"], interaction.AvailableOutcomes);
        Assert.Equal("approval.story.json", interaction.Location.SourceId);
    }

    private sealed class TestHost : IStoryHost
    {
        public int SelectedOption { get; init; }
        public string InteractionOutcome { get; init; } = "win";
        public bool ThrowOnPredicate { get; init; }
        public List<string> Dialogues { get; } = [];
        public HashSet<string> Flags { get; } = new(StringComparer.Ordinal);
        public List<StoryInteraction> Interactions { get; } = [];

        public ValueTask PresentDialogueAsync(StoryDialogue dialogue, CancellationToken cancellationToken)
        {
            Dialogues.Add(dialogue.Text);
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> SelectOptionAsync(StoryChoice choice, CancellationToken cancellationToken) => ValueTask.FromResult(SelectedOption);
        public ValueTask<StoryValue> GetVariableAsync(string name, CancellationToken cancellationToken) => ValueTask.FromResult(StoryValue.FromBoolean(false));

        public ValueTask<bool> EvaluatePredicateAsync(string name, IReadOnlyList<StoryValue> arguments, CancellationToken cancellationToken)
        {
            if (ThrowOnPredicate) throw new InvalidOperationException("Predicate should have short-circuited.");
            return ValueTask.FromResult(name == "marked" && Flags.Contains(arguments[0].Text!));
        }

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(StoryCommand command, CancellationToken cancellationToken)
        {
            if (command.Name == "mark") Flags.Add(command.Arguments[0].Text!);
            return ValueTask.FromResult(StoryCommandResult.Continue);
        }

        public ValueTask<StoryInteractionResult> ExecuteInteractionAsync(StoryInteraction interaction, CancellationToken cancellationToken)
        {
            Interactions.Add(interaction);
            return ValueTask.FromResult(new StoryInteractionResult(InteractionOutcome));
        }
    }

    private sealed class TestObserver : IStoryObserver
    {
        public List<StoryExecutionEvent> Events { get; } = [];

        public ValueTask OnEventAsync(StoryExecutionEvent storyEvent, CancellationToken cancellationToken)
        {
            Events.Add(storyEvent);
            return ValueTask.CompletedTask;
        }
    }
}
