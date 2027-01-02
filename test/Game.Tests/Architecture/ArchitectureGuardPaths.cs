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

    /// <summary>七个纯净非宿主（无引擎、无旧题材层）核心与可选模块程序集。</summary>
    public static IReadOnlyList<string> NonHostAssemblyNames { get; } =
    [
        "Game.Foundation",
        "Game.Foundation.Hosting",
        "Game.Modules.Economy",
        "Game.Modules.Quests",
        "Game.Modules.Cards",
        "Game.Modules.TurnQueue",
        "StoryDsl.Runtime",
    ];

    /// <summary>测试输出目录（Game.Tests 与全部被测程序集同目录部署）。</summary>
    public static string TestBinDirectory => AppContext.BaseDirectory;

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !IsRepositoryRoot(dir.FullName))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException(
                "Architecture guard could not locate the repository root: " +
                "no Directory.Build.props + src/Game.Foundation/Game.Foundation.csproj found above the " +
                "test output directory. Refusing to run guards against an unknown tree.");
        }

        return dir.FullName;
    }

    private static bool IsRepositoryRoot(string directory) =>
        File.Exists(Path.Combine(directory, "Directory.Build.props")) &&
        File.Exists(Path.Combine(directory, "src", "Game.Foundation", "Game.Foundation.csproj"));
}
