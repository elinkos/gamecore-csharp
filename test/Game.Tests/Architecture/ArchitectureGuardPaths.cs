namespace Game.Tests.Architecture;

/// <summary>
/// 架构守卫的仓库路径定位。找不到仓库根时必须失败，不允许静默跳过。
/// </summary>
internal static class ArchitectureGuardPaths
{
    private static readonly Lazy<string> RepositoryRoot = new(FindRepositoryRoot);

    /// <summary>通用核心仓库根（以引擎无关的构建标记定位，不依赖引擎宿主解决方案）。</summary>
    public static string RepoRoot => RepositoryRoot.Value;

    public static string SrcRoot => Path.Combine(RepoRoot, "src");

    public static string TestRoot => Path.Combine(RepoRoot, "test");

    public static string GodotSourceRoot => Path.Combine(SrcRoot, "Game.Godot");

    public static string InfrastructureSourceRoot => Path.Combine(SrcRoot, "Game.Infrastructure");

    public static string ContentSourceRoot => Path.Combine(SrcRoot, "Game.Content");

    /// <summary>非宿主（无 Godot）程序集与其 dll 文件名。</summary>
    public static IReadOnlyList<string> NonHostAssemblyNames { get; } =
    [
        "Game.Foundation",
        "Game.Foundation.Hosting",
        "Game.Modules.Economy",
        "Game.Modules.Quests",
        "Game.Modules.Cards",
        "Game.Core",
        "Game.Content",
        "Game.Application",
        "Game.Infrastructure",
        "Game.Headless",
        "StoryDsl.Runtime",
    ];

    /// <summary>测试输出目录（Game.Tests 与全部被测程序集同目录部署）。</summary>
    public static string TestBinDirectory => AppContext.BaseDirectory;

    private static string FindRepositoryRoot()
    {
        // 以「引擎无关核心」自身的构建标记定位仓库根：即使只检出核心子树、
        // 没有 Godot 宿主解决方案（engine-free-rpg.sln），守卫也必须能运行。
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !IsRepositoryRoot(dir.FullName))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException(
                "Architecture guard could not locate the repository root: " +
                "no Directory.Build.props + src/Game.Core/Game.Core.csproj found above the " +
                "test output directory. Refusing to run guards against an unknown tree.");
        }

        return dir.FullName;
    }

    private static bool IsRepositoryRoot(string directory) =>
        File.Exists(Path.Combine(directory, "Directory.Build.props")) &&
        File.Exists(Path.Combine(directory, "src", "Game.Core", "Game.Core.csproj"));
}
