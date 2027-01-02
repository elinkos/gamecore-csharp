namespace Game.Tests.Architecture;

/// <summary>
/// 引擎独立性静态扫描：通用核心的项目文件不得声明游戏引擎 SDK、
/// 不得引用引擎程序集或引擎宿主项目。
/// <para>
/// 判定只读 csproj 文本，不依赖任何引擎构建产物 —— 在未安装引擎（没有
/// <c>Godot.NET.Sdk</c>、没有 <c>engine-free-rpg.dll</c>）的机器上同样可运行。
/// </para>
/// </summary>
internal static class EngineIndependenceScanner
{
    /// <summary>
    /// 核心项目文件中不允许出现的引擎/宿主标记（大小写不敏感）。
    /// 除 Godot 及其宿主外，还覆盖其它常见 C# 引擎：核心要适配任何 C# 引擎，就不能绑定其中任何一种。
    /// 带点号的写法（如 <c>Stride.</c>）用于避免误伤同名英文单词。
    /// </summary>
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

    /// <summary>十一个引擎无关核心与可选模块项目（相对仓库根的固定路径）。</summary>
    public static IReadOnlyList<string> CoreProjectPaths(string repoRoot) =>
    [
        Path.Combine(repoRoot, "src", "StoryDsl.Runtime", "StoryDsl.Runtime.csproj"),
        Path.Combine(repoRoot, "src", "Game.Foundation", "Game.Foundation.csproj"),
        Path.Combine(repoRoot, "src", "Game.Foundation.Hosting", "Game.Foundation.Hosting.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Economy", "Game.Modules.Economy.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Quests", "Game.Modules.Quests.csproj"),
        Path.Combine(repoRoot, "src", "Game.Modules.Cards", "Game.Modules.Cards.csproj"),
        Path.Combine(repoRoot, "src", "Game.Core", "Game.Core.csproj"),
        Path.Combine(repoRoot, "src", "Game.Content", "Game.Content.csproj"),
        Path.Combine(repoRoot, "src", "Game.Application", "Game.Application.csproj"),
        Path.Combine(repoRoot, "src", "Game.Infrastructure", "Game.Infrastructure.csproj"),
        Path.Combine(repoRoot, "src", "Game.Headless", "Game.Headless.csproj"),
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