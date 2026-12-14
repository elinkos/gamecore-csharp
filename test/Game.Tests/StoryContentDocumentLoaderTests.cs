using Game.Content.Loading;
using Game.Core.Definitions;

namespace Game.Tests;

public sealed class StoryContentDocumentLoaderTests
{
    [Fact]
    public void AddToPackage_LoadsOwnedDefinitionsAndInsertsMapEntryAfterAnchor()
    {
        var package = CreatePackage();

        StoryContentDocumentLoader.AddToPackage(package, "story/example", CreateDocument());

        Assert.True(package.StoryPrograms.ContainsKey("story/example"));
        Assert.Equal("beat_example", Assert.Single(package.StoryBeats).Id);
        Assert.Equal("quest_example", Assert.Single(package.Quests).Id);
        Assert.Collection(
            package.Maps[0].Locations[0].Events,
            mapEvent => Assert.Equal("story_anchor", mapEvent.TargetId),
            mapEvent => Assert.Equal("story_example", mapEvent.TargetId),
            mapEvent => Assert.Equal("story_later", mapEvent.TargetId));
    }

    [Fact]
    public void AddToPackage_RejectsMissingMap()
    {
        var package = CreatePackage();

        var error = Assert.Throws<ContentLoadException>(() =>
            StoryContentDocumentLoader.AddToPackage(
                package,
                "story/example",
                CreateDocument(mapId: "missing")));

        Assert.Contains("missing map 'missing'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddToPackage_RejectsMissingLocation()
    {
        var package = CreatePackage();

        var error = Assert.Throws<ContentLoadException>(() =>
            StoryContentDocumentLoader.AddToPackage(
                package,
                "story/example",
                CreateDocument(locationId: "missing")));

        Assert.Contains("missing location 'world/missing'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddToPackage_RejectsMissingInsertionAnchor()
    {
        var package = CreatePackage();

        var error = Assert.Throws<ContentLoadException>(() =>
            StoryContentDocumentLoader.AddToPackage(
                package,
                "story/example",
                CreateDocument(insertAfterTargetId: "missing")));

        Assert.Contains("cannot find insertion anchor 'missing'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddToPackage_RejectsUnknownStoryPropertyWithStableDiagnostic()
    {
        var package = CreatePackage();
        var document = CreateDocument().Replace(
            "\"kind\": \"command\"",
            "\"kind\": \"command\", \"commnad\": \"typo\"",
            StringComparison.Ordinal);

        var error = Assert.Throws<StoryDsl.StoryCompilationException>(() =>
            StoryContentDocumentLoader.AddToPackage(package, "story/example", document));

        Assert.Contains(error.Diagnostics, diagnostic =>
            diagnostic.Code == StoryDsl.StoryDiagnosticCodes.UnknownProperty &&
            diagnostic.Location.JsonPointer.EndsWith("/commnad", StringComparison.Ordinal));
    }

    [Fact]
    public void AddToPackage_RejectsBeatWithoutMatchingCompletionCommand()
    {
        var package = CreatePackage();
        var document = CreateDocument().Replace(
            "\"complete_beat\"",
            "\"set_flag\"",
            StringComparison.Ordinal);

        var error = Assert.Throws<ContentLoadException>(() =>
            StoryContentDocumentLoader.AddToPackage(package, "story/example", document));

        Assert.Contains("does not complete its owned beat 'beat_example'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AddToPackage_RejectsMapEntryOutsideOwnedBeatSegments()
    {
        var package = CreatePackage();
        var document = CreateDocument().Replace(
            "\"targetId\": \"story_example\"",
            "\"targetId\": \"external_story\"",
            StringComparison.Ordinal);

        var error = Assert.Throws<ContentLoadException>(() =>
            StoryContentDocumentLoader.AddToPackage(package, "story/example", document));

        Assert.Contains("must reference a segment owned by a beat", error.Message, StringComparison.Ordinal);
    }

    private static ContentPackage CreatePackage() => new()
    {
        Maps =
        [
            new MapDefinition
            {
                Id = "world",
                Name = "World",
                Locations =
                [
                    new MapLocationDefinition
                    {
                        Id = "town",
                        Events =
                        [
                            new MapEventDefinition { Type = "story", TargetId = "story_anchor" },
                            new MapEventDefinition { Type = "story", TargetId = "story_later" },
                        ],
                    },
                ],
            },
        ],
    };

    private static string CreateDocument(
        string mapId = "world",
        string locationId = "town",
        string insertAfterTargetId = "story_anchor") =>
        $$"""
        {
          "version": 1,
          "beats": [
            {
              "id": "beat_example",
              "segmentId": "story_example",
              "quest": { "questId": "quest_example" }
            }
          ],
          "quests": [
            {
              "id": "quest_example",
              "name": "Example",
              "description": "Example quest",
              "type": "Main",
              "requiredLevel": 1,
              "objectives": [],
              "reward": { "experience": 0, "gold": 0 }
            }
          ],
          "mapEntries": [
            {
              "mapId": "{{mapId}}",
              "locationId": "{{locationId}}",
              "insertAfterTargetId": "{{insertAfterTargetId}}",
              "event": {
                "type": "story",
                "targetId": "story_example",
                "probability": 100
              }
            }
          ],
          "segments": [
            {
              "name": "story_example",
              "steps": [{ "kind": "command", "name": "complete_beat", "args": ["beat_example"] }]
            }
          ]
        }
        """;
}
