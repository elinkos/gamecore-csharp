namespace Game.Tests.Architecture;

/// <summary>
/// 引擎独立性守卫：通用核心必须能在没有游戏引擎的机器上构建与测试，
/// 且不包含已归档的旧题材层（保留在远端 tag archive/legacy-rpg）。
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
    public void EngineFreeCoreSolution_ExistsContainsOnlyPureProjectsAndExcludesEngineHost()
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

        foreach (var archived in new[] { "Game.Core", "Game.Content", "Game.Application", "Game.Infrastructure", "Game.Headless" })
        {
            Assert.DoesNotContain(archived, text, StringComparison.Ordinal);
        }

        foreach (var project in ArchitectureGuardPaths.NonHostAssemblyNames)
        {
            Assert.Contains(project, text, StringComparison.Ordinal);
        }
    }
}
