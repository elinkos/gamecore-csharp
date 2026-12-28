using System.Text.Json;
using Game.Content.Loading;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Xunit;

using Game.Foundation.Serialization;

namespace Game.Tests;

/// <summary>
/// 游戏包身份与内容包治理验收（roadmap Step 5）：
/// 错误的游戏包（GameId 不匹配、schema 版本过高）必须被拒绝；
/// 内容清单单一事实源（ContentPackageLayout/ContentPackageReader）修复双清单漂移；
/// 装载提供来源诊断记录。
/// </summary>
public sealed class ContentPackageIdentityTests : IDisposable
{
    private readonly string _root;

    public ContentPackageIdentityTests()
    {
        _root = Directory.CreateTempSubdirectory("iml-content-package-").FullName;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private void WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>清单要求的必填文件最小集合（sects.json 是有序字典对象）。</summary>
    private static readonly IReadOnlyDictionary<string, string> MinimalFiles =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] = "[]",
            ["characters.json"] = "[]",
            ["external-skills.json"] = "[]",
            ["game-tips.json"] = "[]",
            ["grow-templates.json"] = "[]",
            ["internal-skills.json"] = "[]",
            ["legend-skills.json"] = "[]",
            ["maps.json"] = "[]",
            ["mud-rooms.json"] = "[]",
            ["world-npc-battles.json"] = "[]",
            ["world-npc-encounter-rules.json"] = "[]",
            ["world-triggers.json"] = "[]",
            ["resources.json"] = "[]",
            ["sects.json"] = "[]",
            ["shops.json"] = "[]",
            ["special-skills.json"] = "[]",
            ["items.json"] = "[]",
            ["equipment-random-affixes.json"] = "[]",
            ["buffs.json"] = "[]",
            ["talents.json"] = "[]",
            ["towers.json"] = "[]",
            ["cultivation-paths.json"] = "[]",
            ["cultivation-realms.json"] = "[]",
            ["worldview.json"] =
                "{\"activeWorldview\": \"test_wv\", \"worldviews\": {\"test_wv\": " +
                "{\"id\": \"test_wv\", \"name\": \"Test\", \"genre\": \"test\", \"description\": \"test\"," +
                " \"newbieVillage\": \"v\", \"guideNpc\": \"n\", \"guideNpcTitle\": \"t\"," +
                " \"powerTerm\": \"p\", \"cultivationTerm\": \"c\"}}}",
        };

    /// <summary>构造一个只含必填文件的最小内容目录。</summary>
    private void WriteMinimalPackage(string? identityJson = null)
    {
        foreach (var (fileName, content) in MinimalFiles)
        {
            WriteFile(fileName, content);
        }

        if (identityJson is not null)
        {
            WriteFile("content-package.json", identityJson);
        }
    }

    [Fact]
    public void Package_WithoutIdentityFile_LoadsAndUsesCurrentGameId()
    {
        WriteMinimalPackage();
        var package = new JsonContentLoader().LoadPackageFromDirectory(_root);

        Assert.Null(package.Identity);
        // 无声明 → 代码声明的当前身份生效，校验通过。
        var repository = new JsonContentLoader().LoadFromDirectory(_root);
        Assert.Empty(repository.Characters);
        Assert.NotEmpty(package.LoadedSources);
        Assert.Contains(package.LoadedSources, source => source.RelativePath == "characters.json");
        Assert.Contains(package.LoadedSources, source => source.RelativePath == "worldview.json");
    }

    [Fact]
    public void Package_WithMatchingIdentity_Loads()
    {
        var identity = ContentPackageIdentity.Current with { PackageVersion = "1.2.0" };
        WriteMinimalPackage(JsonSerializer.Serialize(identity, GameJson.Default));

        var package = new JsonContentLoader().LoadPackageFromDirectory(_root);

        Assert.NotNull(package.Identity);
        Assert.Equal(ContentPackageIdentity.Current.GameId, package.Identity.GameId);
        Assert.Equal("1.2.0", package.Identity.PackageVersion);
        Assert.Empty(package.Identity.Dependencies);
        new JsonContentLoader().LoadFromPackage(package);
    }

    [Fact]
    public void Package_WithWrongGameId_IsRejected()
    {
        var identity = ContentPackageIdentity.Current with { GameId = "some_other_game" };
        WriteMinimalPackage(JsonSerializer.Serialize(identity, GameJson.Default));

        var error = Assert.Throws<ContentLoadException>(
            () => new JsonContentLoader().LoadFromDirectory(_root));

        Assert.Equal(ContentDiagnosticCodes.PackageIdentityMismatch, error.Code);
        Assert.Contains("some_other_game", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_WithNewerSchemaVersion_IsRejected()
    {
        var identity = ContentPackageIdentity.Current with { ContentSchemaVersion = 2 };
        WriteMinimalPackage(JsonSerializer.Serialize(identity, GameJson.Default));

        var error = Assert.Throws<ContentLoadException>(
            () => new JsonContentLoader().LoadFromDirectory(_root));

        Assert.Equal(ContentDiagnosticCodes.PackageSchemaUnsupported, error.Code);
    }

    [Fact]
    public void Package_WithOlderSchemaVersion_IsAccepted()
    {
        var identity = ContentPackageIdentity.Current with { ContentSchemaVersion = 1 };
        WriteMinimalPackage(JsonSerializer.Serialize(identity, GameJson.Default));

        new JsonContentLoader().LoadFromDirectory(_root);
    }

    [Fact]
    public void MissingRequiredFile_ReportsSourcePath()
    {
        WriteMinimalPackage();
        File.Delete(Path.Combine(_root, "characters.json"));

        var error = Assert.Throws<ContentLoadException>(
            () => new JsonContentLoader().LoadFromDirectory(_root));

        Assert.Contains("characters.json", error.Detail, StringComparison.Ordinal);
        Assert.Equal(ContentDiagnosticCodes.DeserializeFailed, error.Code);
    }

    [Fact]
    public void Reader_LoadsFromInMemorySource_WithLayoutEntries()
    {
        // 清单单一事实源：任何 IContentSource 实现（含内存源）都能装载同一清单。
        var files = MinimalFiles.ToDictionary(
            static pair => pair.Key,
            static pair => pair.Value,
            StringComparer.Ordinal);
        files["content-package.json"] =
            JsonSerializer.Serialize(ContentPackageIdentity.Current, GameJson.Default);
        var source = new InMemoryContentSource(files);

        var package = ContentPackageReader.Read(source);

        Assert.NotNull(package.Identity);
        Assert.Equal(ContentPackageIdentity.Current.GameId, package.Identity.GameId);
        Assert.NotEmpty(package.LoadedSources);
    }

    [Fact]
    public void Layout_ContainsEveryEntryOfHistoricManifest()
    {
        // 清单单一事实源的完整性锚点：历史装载清单中的关键文件必须都在 Entries 中。
        var expected = new[]
        {
            "battles.json", "battle-ai-profiles.json", "battle-encounters.json", "characters.json",
            "external-skills.json", "game-tips.json", "grow-templates.json", "internal-skills.json",
            "legend-skills.json", "maps.json", "mud-rooms.json", "world-npc-battles.json",
            "world-npc-encounter-rules.json", "world/zones.json", "world/npcs.json", "world-triggers.json",
            "world/events.json", "resources.json", "sects.json", "shops.json", "special-skills.json",
            "story-beats.json", "endings.json", "items.json", "equipment-random-affixes.json",
            "event-effect-profiles.json", "buffs.json", "talents.json", "life-origin-talents.json",
            "towers.json", "cultivation-paths.json", "cultivation-realms.json", "alchemy-recipes.json",
            "activities.json", "artifacts.json", "mounts.json", "companions.json", "world-bosses.json",
            "quests.json", "formations.json", "dungeons.json", "worldview.json",
        };
        var entries = ContentPackageLayout.Entries
            .Select(entry => entry.FileName)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Superset(expected.ToHashSet(StringComparer.Ordinal), entries);
    }

    private sealed class InMemoryContentSource(IReadOnlyDictionary<string, string> files) : IContentSource
    {
        public bool FileExists(string relativePath) => files.ContainsKey(Normalize(relativePath));

        public bool DirectoryExists(string relativeDirectory) => files.Keys.Any(key =>
            Normalize(key).StartsWith(Normalize(relativeDirectory) + "/", StringComparison.Ordinal));

        public IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern) =>
            files.Keys
                .Where(key => Normalize(key).StartsWith(
                    Normalize(relativeDirectory) + "/",
                    StringComparison.Ordinal))
                .ToList();

        public string ReadText(string relativePath) =>
            files.TryGetValue(Normalize(relativePath), out var content)
                ? content
                : throw new FileNotFoundException($"Content file '{relativePath}' was not found.");

        private static string Normalize(string path) => path.Replace('\\', '/').Trim('/');
    }
}
