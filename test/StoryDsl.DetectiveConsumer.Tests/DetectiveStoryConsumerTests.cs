using StoryDsl;

namespace StoryDsl.DetectiveConsumer.Tests;

public sealed class DetectiveStoryConsumerTests
{
    [Fact]
    public async Task InvestigationRoute_UsesOnlyPortableRuntimeContracts()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "investigate",
                  "steps": [
                    {
                      "kind": "dialogue",
                      "speaker": "Inspector",
                      "text": "The archive was opened after midnight."
                    },
                    {
                      "kind": "choice",
                      "prompt": {
                        "speaker": "Inspector",
                        "text": "Which lead should we follow?"
                      },
                      "options": [
                        {
                          "text": "Inspect the seal",
                          "steps": [
                            {
                              "kind": "command",
                              "name": "record_clue",
                              "args": ["broken_seal"]
                            }
                          ]
                        },
                        {
                          "text": "Question the clerk",
                          "steps": [
                            {
                              "kind": "command",
                              "name": "record_clue",
                              "args": ["clerk_statement"]
                            }
                          ]
                        }
                      ]
                    },
                    {
                      "kind": "branch",
                      "cases": [
                        {
                          "when": ["pred", "has_clue", "broken_seal"],
                          "steps": [
                            {
                              "kind": "interaction",
                              "interaction": "interrogate",
                              "properties": { "suspect": "night_guard" },
                              "outcomes": {
                                "confesses": [
                                  { "kind": "jump", "target": "case_solved" }
                                ],
                                "denies": [
                                  { "kind": "jump", "target": "case_stalled" }
                                ]
                              }
                            }
                          ]
                        }
                      ],
                      "fallback": [
                        { "kind": "jump", "target": "case_stalled" }
                      ]
                    }
                  ]
                },
                {
                  "name": "case_solved",
                  "steps": [
                    { "kind": "dialogue", "speaker": "Clerk", "text": "I will tell you everything." }
                  ]
                },
                {
                  "name": "case_stalled",
                  "steps": [
                    { "kind": "dialogue", "speaker": "Inspector", "text": "We need another lead." }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddCommand(new StoryInvocationSchema(
                "record_clue",
                [new StoryParameterSchema("clue", StoryValueKind.String)]))
            .AddPredicate(new StoryInvocationSchema(
                "has_clue",
                [new StoryParameterSchema("clue", StoryValueKind.String)]))
            .AddInteraction(new StoryInteractionSchema(
                "interrogate",
                new HashSet<string>(["suspect"], StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(["confesses", "denies"], StringComparer.Ordinal)));
        var program = new StoryCompiler().Compile(
            "detective.story.json",
            json,
            new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new DetectiveHost { SelectedOption = 0, InterrogationOutcome = "confesses" };

        var result = await new StoryRunner().RunAsync(
            program,
            new StoryRunRequest("investigate"),
            host);

        Assert.Equal(StoryRunCompletion.Completed, result.Completion);
        Assert.Equal("case_solved", result.FinalSegment);
        Assert.Equal(
            [
                "The archive was opened after midnight.",
                "I will tell you everything."
            ],
            host.Dialogues);
        Assert.Contains("broken_seal", host.Clues);
        var interrogation = Assert.Single(host.Interactions);
        Assert.Equal("interrogate", interrogation.Kind);
        Assert.Equal("night_guard", interrogation.Properties["suspect"].Text);
    }

    [Fact]
    public async Task InvestigationRoute_RejectsUnsupportedInteractionOutcome()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "interrogate",
                  "steps": [
                    {
                      "kind": "interaction",
                      "interaction": "interrogate",
                      "properties": { "suspect": "night_guard" },
                      "outcomes": { "confesses": [] }
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema().AddInteraction(new StoryInteractionSchema(
            "interrogate",
            new HashSet<string>(["suspect"], StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(["confesses"], StringComparer.Ordinal)));
        var program = new StoryCompiler().Compile(
            "invalid-outcome.story.json",
            json,
            new StoryCompileOptions { Schema = schema }).RequireProgram();
        var host = new DetectiveHost { InterrogationOutcome = "unknown" };

        var error = await Assert.ThrowsAsync<StoryExecutionException>(async () =>
            await new StoryRunner().RunAsync(program, new StoryRunRequest("interrogate"), host));

        Assert.Contains("returned undefined outcome 'unknown'", error.Message, StringComparison.Ordinal);
    }

    private sealed class DetectiveHost : IStoryHost
    {
        public int SelectedOption { get; init; }
        public string InterrogationOutcome { get; init; } = "denies";
        public List<string> Dialogues { get; } = [];
        public HashSet<string> Clues { get; } = new(StringComparer.Ordinal);
        public List<StoryInteraction> Interactions { get; } = [];

        public ValueTask PresentDialogueAsync(StoryDialogue dialogue, CancellationToken cancellationToken)
        {
            Dialogues.Add(dialogue.Text);
            return ValueTask.CompletedTask;
        }

        public ValueTask<int> SelectOptionAsync(StoryChoice choice, CancellationToken cancellationToken) =>
            ValueTask.FromResult(SelectedOption);

        public ValueTask<StoryValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromResult(StoryValue.FromBoolean(false));

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<StoryValue> arguments,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(name == "has_clue" && Clues.Contains(arguments[0].Text!));

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            StoryCommand command,
            CancellationToken cancellationToken)
        {
            if (command.Name == "record_clue")
            {
                Clues.Add(command.Arguments[0].Text!);
            }

            return ValueTask.FromResult(StoryCommandResult.Continue);
        }

        public ValueTask<StoryInteractionResult> ExecuteInteractionAsync(
            StoryInteraction interaction,
            CancellationToken cancellationToken)
        {
            Interactions.Add(interaction);
            return ValueTask.FromResult(new StoryInteractionResult(InterrogationOutcome));
        }
    }
}
