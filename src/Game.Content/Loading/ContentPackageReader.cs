using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Game.Core.Cultivation;
using Game.Core.Event;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Core.Story;
using Game.Core.Worldview;
using Game.Core.WorldBoss;

namespace Game.Content.Loading;

/// <summary>
/// 按 <see cref="ContentPackageLayout"/>（清单单一事实源）从任意 <see cref="IContentSource"/>
/// 构建内容包。文件系统与 Godot 两个宿主只提供来源原语，不再各自维护内容清单。
/// </summary>
public static class ContentPackageReader
{
    /// <summary>按第一游戏包的默认清单装载。</summary>
    public static ContentPackage Read(IContentSource source) =>
        Read(source, ContentPackageLayout.Entries);

    /// <summary>
    /// 按给定清单装载（roadmap Step 11：第二游戏包用自己的内容清单，
    /// 共享同一装载引擎——真实复用而非抽象幻觉）。
    /// </summary>
    public static ContentPackage Read(
        IContentSource source,
        IReadOnlyList<ContentPackageEntry> entries) =>
        Read(source, entries, new ContentPackage());

    /// <summary>
    /// 按给定清单装载到调用方提供的包容器（roadmap Step 11 后续：
    /// 第二游戏包的包级条目由它自己的 <see cref="ContentPackage"/> 子类承载，
    /// 不污染共享容器的属性面）。
    /// </summary>
    public static T Read<T>(
        IContentSource source,
        IReadOnlyList<ContentPackageEntry> entries,
        T package)
        where T : ContentPackage
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(package);
        var sources = new List<ContentSourceRecord>();

        foreach (var entry in entries)
        {
            entry.ReadInto(package, source, sources);
        }

        LoadStoryContent(source, package, sources);
        package.Identity = ReadIdentity(source);
        package.LoadedSources = sources;
        return package;
    }

    /// <summary>读取包内可选的身份声明文件；缺失时返回 null（沿用代码声明的当前身份）。</summary>
    public static ContentPackageIdentity? ReadIdentity(IContentSource source)
    {
        if (!source.FileExists(ContentPackageLayout.IdentityFileName))
        {
            return null;
        }

        var json = source.ReadText(ContentPackageLayout.IdentityFileName);
        return JsonSerializer.Deserialize(json, GameContentJsonContext.PortableDefault.ContentPackageIdentity)
            ?? throw new ContentLoadException(
                ContentDiagnosticCodes.DeserializeFailed,
                $"Unable to deserialize content package identity from '{ContentPackageLayout.IdentityFileName}'.");
    }

    internal static List<T> LoadList<T>(
        IContentSource source,
        string fileName,
        bool required,
        JsonTypeInfo<T>? itemTypeInfo = null,
        JsonTypeInfo<List<T>>? listTypeInfo = null)
    {
        if (!source.FileExists(fileName))
        {
            if (required)
            {
                throw new ContentLoadException(
                    ContentDiagnosticCodes.DeserializeFailed,
                    $"Content file '{fileName}' was not found in the content source.");
            }

            return [];
        }

        return ParseList(source.ReadText(fileName), fileName, itemTypeInfo, listTypeInfo);
    }

    internal static List<T> LoadFragments<T>(
        IContentSource source,
        string fragmentsDirectoryName,
        List<ContentSourceRecord> sources,
        JsonTypeInfo<T>? itemTypeInfo = null,
        JsonTypeInfo<List<T>>? listTypeInfo = null)
    {
        if (!source.DirectoryExists(fragmentsDirectoryName))
        {
            return [];
        }

        var items = new List<T>();
        foreach (var fragmentPath in source
                     .EnumerateFiles(fragmentsDirectoryName, "*.json")
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            items.AddRange(ParseList(source.ReadText(fragmentPath), fragmentPath, itemTypeInfo, listTypeInfo));
            sources.Add(new ContentSourceRecord(fragmentPath, "Fragment"));
        }

        return items;
    }

    internal static T LoadRequiredObject<T>(
        IContentSource source,
        string fileName,
        JsonTypeInfo<T>? typeInfo = null)
    {
        var json = source.ReadText(fileName);
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ContentLoadException(ContentDiagnosticCodes.DeserializeFailed, $"Content file '{fileName}' must be a JSON object.");
        }

        var resolvedTypeInfo = ResolveTypeInfo(typeInfo, fileName);
        return JsonSerializer.Deserialize(json, resolvedTypeInfo)
            ?? throw new ContentLoadException(ContentDiagnosticCodes.DeserializeFailed, $"Unable to deserialize content file '{fileName}'.");
    }

    private static List<T> ParseList<T>(
        string json,
        string fileName,
        JsonTypeInfo<T>? itemTypeInfo,
        JsonTypeInfo<List<T>>? listTypeInfo)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind switch
        {
            JsonValueKind.Array => JsonSerializer.Deserialize(json, ResolveTypeInfo(listTypeInfo, fileName))
                ?? throw new ContentLoadException(ContentDiagnosticCodes.DeserializeFailed, $"Unable to deserialize content file '{fileName}'."),
            JsonValueKind.Object => [JsonSerializer.Deserialize(json, ResolveTypeInfo(itemTypeInfo, fileName))
                ?? throw new ContentLoadException(ContentDiagnosticCodes.DeserializeFailed, $"Unable to deserialize content file '{fileName}'.")],
            _ => throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, $"Content file '{fileName}' must be a JSON object or array."),
        };
    }

    private static JsonTypeInfo<T> ResolveTypeInfo<T>(JsonTypeInfo<T>? explicitTypeInfo, string fileName) =>
        explicitTypeInfo
        ?? GameContentJsonContext.TryGetTypeInfo<T>()
        ?? throw new ContentLoadException(
            ContentDiagnosticCodes.DeserializeFailed,
            $"No AOT/source-generated JSON metadata registered for '{typeof(T).Name}' when loading '{fileName}'.");

    private static void LoadStoryContent(
        IContentSource source,
        ContentPackage package,
        List<ContentSourceRecord> sources)
    {
        if (!source.DirectoryExists(ContentPackageLayout.StoryDirectoryName))
        {
            return;
        }

        foreach (var storyPath in source
                     .EnumerateFiles(ContentPackageLayout.StoryDirectoryName, ContentPackageLayout.StoryFilePattern)
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            var scriptId = BuildStoryProgramId(storyPath);
            StoryContentDocumentLoader.AddToPackage(package, scriptId, source.ReadText(storyPath));
            sources.Add(new ContentSourceRecord(storyPath, "Story"));
        }
    }

    private static string BuildStoryProgramId(string storyPath)
    {
        var normalized = storyPath.Replace('\\', '/');
        var prefix = $"{ContentPackageLayout.StoryDirectoryName}/";
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Story file '{normalized}' must be under '{ContentPackageLayout.StoryDirectoryName}'.");
        }

        var relativePath = normalized[prefix.Length..];
        const string suffix = ContentPackageLayout.StoryFileSuffix;
        if (!relativePath.EndsWith(suffix, StringComparison.Ordinal))
        {
            throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
                $"Story file '{relativePath}' must end with '{suffix}'.");
        }

        return relativePath[..^suffix.Length];
    }
}
