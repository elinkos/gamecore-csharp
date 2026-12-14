namespace Game.Content.Loading;

/// <summary>
/// 内容来源原语抽象：清单装载器（ContentPackageReader）只依赖本接口，
/// 文件系统（Headless/测试）与 Godot 宿主资源层各自提供实现。
/// 所有相对路径使用 '/' 分隔，相对内容包根目录。
/// </summary>
public interface IContentSource
{
    bool FileExists(string relativePath);

    bool DirectoryExists(string relativeDirectory);

    /// <summary>递归枚举目录下匹配模式的文件，返回相对路径（'/' 分隔）。不保证顺序，调用方排序。</summary>
    IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern);

    string ReadText(string relativePath);
}

/// <summary>文件系统内容来源（Headless 与测试使用）。</summary>
public sealed class FileSystemContentSource : IContentSource
{
    private readonly string _rootPath;

    public FileSystemContentSource(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _rootPath = Path.GetFullPath(rootPath);
        if (!Directory.Exists(_rootPath))
        {
            throw new DirectoryNotFoundException($"Content directory '{_rootPath}' was not found.");
        }
    }

    public bool FileExists(string relativePath) => File.Exists(ResolvePath(relativePath));

    public bool DirectoryExists(string relativeDirectory) =>
        Directory.Exists(ResolveDirectoryPath(relativeDirectory));

    public IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern)
    {
        var directoryPath = ResolveDirectoryPath(relativeDirectory);
        if (!Directory.Exists(directoryPath))
        {
            return [];
        }

        return Directory.GetFiles(directoryPath, searchPattern, SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_rootPath, path).Replace('\\', '/'))
            .ToList();
    }

    public string ReadText(string relativePath)
    {
        var path = ResolvePath(relativePath);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Content file '{relativePath}' was not found in '{_rootPath}'.", path);
        }

        return File.ReadAllText(path);
    }

    private string ResolveDirectoryPath(string relativeDirectory)
    {
        ArgumentNullException.ThrowIfNull(relativeDirectory);
        return string.IsNullOrWhiteSpace(relativeDirectory)
            ? _rootPath
            : ResolvePath(relativeDirectory);
    }

    private string ResolvePath(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        var normalized = relativePath.Replace('\\', '/');
        if (Path.IsPathRooted(normalized) || normalized.Split('/').Any(static segment => segment == ".."))
        {
            throw new ArgumentException(
                $"Content path '{relativePath}' must be relative and must not escape '{_rootPath}'.",
                nameof(relativePath));
        }

        var resolved = Path.GetFullPath(Path.Combine(_rootPath, normalized.Replace('/', Path.DirectorySeparatorChar)));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var rootPrefix = _rootPath.EndsWith(Path.DirectorySeparatorChar) || _rootPath.EndsWith(Path.AltDirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;
        var isInside = resolved.StartsWith(rootPrefix, comparison) ||
            string.Equals(
                resolved.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                _rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                comparison);
        if (!isInside)
        {
            throw new ArgumentException(
                $"Content path '{relativePath}' resolves outside '{_rootPath}'.",
                nameof(relativePath));
        }

        return resolved;
    }
}

/// <summary>一条已装载内容来源的诊断记录。</summary>
public sealed record ContentSourceRecord(string RelativePath, string Category);
