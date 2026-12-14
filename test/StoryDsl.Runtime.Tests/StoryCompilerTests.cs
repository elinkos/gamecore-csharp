using StoryDsl;
using System.Text.Json;

namespace StoryDsl.Runtime.Tests;

public sealed class StoryCompilerTests
{
    [Fact]
    public void DistributedJsonSchema_IsValidJson()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "story.schema.json");

        using var document = JsonDocument.Parse(File.ReadAllText(path));

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", document.RootElement.GetProperty("$schema").GetString());
        Assert.Equal("StoryDsl Story Program", document.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public void Compile_RejectsUnknownAndDuplicatePropertiesWithStableDiagnostics()
    {
        const string json = """
            {
              "version": 1,
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "dialogue", "speaker": "Narrator", "text": "Hello", "txet": "typo" }
                  ]
                }
              ]
            }
            """;

        var result = new StoryCompiler().Compile("story.json", json, PermissiveOptions());

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.DuplicateProperty && item.Location.JsonPointer == "/version");
        Assert.Contains(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.UnknownProperty && item.Location.JsonPointer.EndsWith("/txet", StringComparison.Ordinal));
    }

    [Fact]
    public void Compile_ValidatesCommandsPredicatesAndInteractionsAgainstSchema()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "command", "name": "grant", "args": ["coins", "wrong"] },
                    {
                      "kind": "branch",
                      "cases": [{ "when": ["pred", "has", "coins"], "steps": [] }]
                    },
                    {
                      "kind": "interaction",
                      "interaction": "challenge",
                      "properties": { "id": "trial" },
                      "outcomes": { "victory": [], "invalid": [] }
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddCommand(new StoryInvocationSchema("grant",
            [
                new StoryParameterSchema("resource", StoryValueKind.String),
                new StoryParameterSchema("amount", StoryValueKind.Number),
            ]))
            .AddPredicate(new StoryInvocationSchema("has",
            [
                new StoryParameterSchema("resource", StoryValueKind.String),
            ]))
            .AddInteraction(new StoryInteractionSchema(
                "challenge",
                new HashSet<string>(["id"], StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(["victory", "defeat"], StringComparer.Ordinal)));

        var result = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions { Schema = schema });

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.ArgumentType);
        Assert.Contains(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.InteractionOutcome && item.Message.Contains("invalid", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.UnknownPredicate);
    }

    [Fact]
    public void Compile_AllowsDeclaredEnvelopeExtensionsButRejectsMisspellings()
    {
        const string json = """
            {
              "version": 1,
              "beats": [],
              "beat": [],
              "segments": []
            }
            """;

        var result = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions
        {
            Schema = new StorySchema { RequireKnownCommands = false, RequireKnownPredicates = false },
            AllowedRootExtensions = new HashSet<string>(["beats"], StringComparer.Ordinal),
        });

        Assert.Contains(result.Diagnostics, item => item.Code == StoryDiagnosticCodes.UnknownProperty && item.Location.JsonPointer == "/beat");
        Assert.DoesNotContain(result.Diagnostics, item => item.Location.JsonPointer == "/beats");
    }

    [Fact]
    public void Compile_RejectsDomainSpecificStepKinds()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "battle", "encounterId": "gate", "outcomes": { "win": [] } }
                  ]
                }
              ]
            }
            """;

        var result = new StoryCompiler().Compile("story.json", json, PermissiveOptions());

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, item =>
            item.Code == StoryDiagnosticCodes.InvalidValue &&
            item.Location.JsonPointer == "/segments/0/steps/0/kind");
    }

    [Fact]
    public void Compile_InteractionWithOptionalOutcomes_AllowsOmittingOutcomes()
    {
        const string json = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "start",
                  "steps": [
                    { "kind": "interaction", "interaction": "notice", "properties": { "id": "n1" } }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddInteraction(new StoryInteractionSchema(
                "notice",
                new HashSet<string>(["id"], StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                RequiresOutcome: false));

        var result = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions { Schema = schema });

        Assert.True(result.Success);
        var step = Assert.IsType<InteractionStep>(Assert.Single(result.Program!.Segments["start"].Steps));
        Assert.Empty(step.Outcomes);
    }

    [Fact]
    public void Compile_InteractionOutcomeStepDiagnostics_UseDirectOutcomePointer()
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
                      "interaction": "challenge",
                      "outcomes": {
                        "victory": [
                          { "kind": "dialogue", "speaker": "N", "text": "Win", "txet": "typo" }
                        ]
                      }
                    }
                  ]
                }
              ]
            }
            """;
        var schema = new StorySchema()
            .AddInteraction(new StoryInteractionSchema(
                "challenge",
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal),
                new HashSet<string>(["victory"], StringComparer.Ordinal)));

        var result = new StoryCompiler().Compile("story.json", json, new StoryCompileOptions { Schema = schema });

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, item =>
            item.Code == StoryDiagnosticCodes.UnknownProperty &&
            item.Location.JsonPointer == "/segments/0/steps/0/outcomes/victory/0/txet");
    }

    private static StoryCompileOptions PermissiveOptions() => new()
    {
        Schema = new StorySchema { RequireKnownCommands = false, RequireKnownPredicates = false },
    };
}
