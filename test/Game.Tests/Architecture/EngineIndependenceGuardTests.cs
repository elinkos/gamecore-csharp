using Xunit;

namespace Game.Tests.Architecture;

/// <summary>
/// 引擎独立性守卫：通用核心必须能在没有游戏引擎的机器上构建与测试。
/// 判定只看项目文件与核心解决方案文件，不依赖引擎构建产物，
/// 因此本组测试在「只有核心子树」的检出上也能通过。
/// </summary>
public sealed class EngineIndependenceGuardTests
{
    private const string EngineFreeSolutionFileName = "engine-free-core.sln";

    [Fact]
    public void CoreProjects_DoNotDeclareEngineSdkOrReferenceEngineHost()
    {
        var projectPaths = EngineIndependenceScanner.CoreProjectPaths(ArchitectureGuardPaths.RepoRoot);

        var violations = EngineIndependenceScanner.Scan(projectPaths);

        Assert.True(
            violations.Count == 0,
            "engine-free core projects must not declare a game engine SDK or reference the engine host:\n" +
            string.Join("\n", violations));
    }

    [Fact]
    public void EngineFreeCoreSolution_ExistsAndExcludesEngineHost()
    {
        var solutionPath = Path.Combine(
            ArchitectureGuardPaths.RepoRoot,
            EngineFreeSolutionFileName);

        Assert.True(
            File.Exists(solutionPath),
            $"{EngineFreeSolutionFileName} must exist and build the engine-free core without Godot.");

        var text = File.ReadAllText(solutionPath);

        Assert.DoesNotContain("engine-free-rpg.csproj", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Game.Godot", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Godot", text, StringComparison.OrdinalIgnoreCase);

        foreach (var project in new[]
                 {
                     "StoryDsl.Runtime",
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
                 })
        {
            Assert.Contains(project, text, StringComparison.Ordinal);
        }
    }
}