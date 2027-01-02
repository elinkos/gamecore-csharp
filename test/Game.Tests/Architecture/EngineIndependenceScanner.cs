namespace Game.Tests.Architecture;

/// <summary>
/// 引擎独立性静态扫描：通用核心的项目文件不得声明游戏引擎 SDK、
/// 不得引用引擎程序集或引擎宿主项目。
/// </summary>
internal static class EngineIndependenceScanner
{
    internal static readonly string[] ForbiddenMarkers =
    [
        "Godot.NET.Sdk",
        "GodotSharp",
        "Game.Godot",
        "engine-free-rpg.csproj",
        "UnityEngine",
        "UnityEditor",
        "MonoGame",
        "Stride.",
        "FNA.",
        "WaveEngine",
        "Evergine",
        "FlatRedBall",
        "Duality",
    ];

    /// <summary>七个纯净引擎无关核心与可选模块项目（相对仓库根的固定路径）。</summary>
    public static IReadOnlyList<string> CoreProjectPaths(string repoRoot) =>
    [
        Path.Combine(repoRoot, "src", "StoryDsl.Runtime", "StoryDsl.Runtime.csproj"),
        Path.Combine(repoRoot, "src", "Game.Foundation", "Game.Foundation.csproj"),
        Path.Combine(repoRoot, "src", "Game.Foundation.Hosting", "Game.Foundation.Hosting.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Economy", "Game.Modules.Economy.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Quests", "Game.Modules.Quests.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Cards", "Game.Modules.Cards.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.TurnQueue", "Game.Modules.TurnQueue.csproj"),
    ];

    public static IReadOnlyList<string> Scan(IEnumerable<string> projectPaths)
    {
        ArgumentNullException.ThrowIfNull(projectPaths);

        var violations = new List<string>();
        foreach (var path in projectPaths)
        {
            if (!File.Exists(path))
            {
                violations.Add($"{path}: project file not found");
                continue;
            }

            var text = File.ReadAllText(path);
            foreach (var marker in ForbiddenMarkers)
            {
                if (text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Path.GetFileName(path)}: contains '{marker}'");
                }
            }
        }

        return violations;
    }
}
