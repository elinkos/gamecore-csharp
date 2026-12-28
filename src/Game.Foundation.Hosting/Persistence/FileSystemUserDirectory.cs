using System.Linq;

namespace Game.Foundation.Hosting.Persistence;

/// <summary>
/// 基于文件系统的默认 <see cref="IUserDirectory"/>：以固定根目录为"用户数据目录"，
/// 把逻辑路径拼接为绝对路径。拒绝一切逃出根目录的逻辑路径（绝对路径、含 ".." 段）。
/// 不在构造时创建目录——各存储在写入前自行 <c>Directory.CreateDirectory</c>。
/// </summary>
public sealed class FileSystemUserDirectory : IUserDirectory
{
    private readonly string _rootDirectory;

    public FileSystemUserDirectory(string rootDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        _rootDirectory = Path.GetFullPath(rootDirectory);
    }

    public string ResolveAbsolutePath(string logicalPath)
    {
        var normalized = PersistencePath.NormalizeRelativePath(logicalPath, nameof(logicalPath));
        var combined = normalized.Replace('/', Path.DirectorySeparatorChar);
        var resolved = Path.GetFullPath(Path.Combine(_rootDirectory, combined));
        if (!IsWithinRoot(resolved, _rootDirectory))
        {
            throw new ArgumentException(
                $"Logical path '{logicalPath}' resolves outside the user directory.",
                nameof(logicalPath));
        }

        return resolved;
    }

    private static bool IsWithinRoot(string resolvedPath, string rootDirectory)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var rootPrefix = rootDirectory.EndsWith(Path.DirectorySeparatorChar) || rootDirectory.EndsWith(Path.AltDirectorySeparatorChar)
            ? rootDirectory
            : rootDirectory + Path.DirectorySeparatorChar;
        return resolvedPath.StartsWith(rootPrefix, comparison) ||
            string.Equals(
                resolvedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                rootDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                comparison);
    }
}
