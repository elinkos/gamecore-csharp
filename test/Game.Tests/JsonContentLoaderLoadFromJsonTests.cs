using Game.Content.Loading;
using StoryDsl;

namespace Game.Tests;

/// <summary>JsonContentLoader.LoadFromJson 的零 IO 入口参数校验（补 ContentLoadingTests 未覆盖的两条）。</summary>
public sealed class JsonContentLoaderLoadFromJsonTests
{
    [Fact]
    public void LoadFromJson_Null_ThrowsArgumentNullException()
    {
        var loader = new JsonContentLoader();

        Assert.Throws<ArgumentNullException>(() => loader.LoadFromJson(null!));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1,2,3]")]
    public void LoadFromJson_InvalidJson_ThrowsContentLoadExceptionWithDeserializeFailedCode(string json)
    {
        var loader = new JsonContentLoader();

        var error = Assert.Throws<ContentLoadException>(() => loader.LoadFromJson(json));

        Assert.Equal(ContentDiagnosticCodes.DeserializeFailed, error.Code);
    }

    [Fact]
    public void LoadFromPackage_DuplicateStorySegmentAcrossFiles_ThrowsDuplicateStorySegmentCode()
    {
        const string storyJson = """
            {
              "version": 1,
              "segments": [
                {
                  "name": "dup_segment",
                  "steps": [{ "kind": "dialogue", "speaker": "N", "text": "Hi" }]
                }
              ]
            }
            """;
        var compiler = new StoryCompiler();
        var options = new StoryCompileOptions
        {
            Schema = new StorySchema { RequireKnownCommands = false, RequireKnownPredicates = false },
        };
        var package = new ContentPackage
        {
            StoryPrograms = new Dictionary<string, StoryProgram>(StringComparer.Ordinal)
            {
                ["first"] = compiler.Compile("first.story.json", storyJson, options).RequireProgram(),
                ["second"] = compiler.Compile("second.story.json", storyJson, options).RequireProgram(),
            },
        };

        var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromPackage(package));

        Assert.Equal(ContentDiagnosticCodes.DuplicateStorySegment, error.Code);
    }

    [Theory]
    [InlineData("../escape.json")]
    [InlineData("sub/../../escape.json")]
    [InlineData("/rooted.json")]
    public void FileSystemContentSource_RejectsEscapingOrRootedPaths(string path)
    {
        var root = Directory.CreateTempSubdirectory("iml-content-source-").FullName;
        try
        {
            var source = new FileSystemContentSource(root);

            Assert.Throws<ArgumentException>(() => source.FileExists(path));
            Assert.Throws<ArgumentException>(() => source.ReadText(path));
            Assert.Throws<ArgumentException>(() => source.DirectoryExists(path));
            Assert.Throws<ArgumentException>(() => source.EnumerateFiles(path, "*.json"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
