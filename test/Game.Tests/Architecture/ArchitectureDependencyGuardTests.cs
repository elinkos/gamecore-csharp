using Xunit;

namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 A：程序集依赖守卫。
/// 依据 docs/architecture-boundaries-and-migration.md §2（各层禁止依赖）：
/// Core/Content/Application/StoryDsl.Runtime 不得依赖 Godot、HTTP、或更高层程序集；
/// HTTP 只允许出现在 Game.Infrastructure。
/// 检查对象是编译期固化的 AssemblyReferences 表，注释与字符串不参与判定。
/// </summary>
public sealed class ArchitectureDependencyGuardTests
{
    private const string GodotSharp = "GodotSharp";

    [Theory]
    [InlineData("Game.Foundation")]
    [InlineData("Game.Foundation.Hosting")]
    [InlineData("Game.Modules.Economy")]
    [InlineData("Game.Modules.Quests")]
    [InlineData("Game.Modules.Cards")]
    [InlineData("Game.Core")]
    [InlineData("Game.Content")]
    [InlineData("Game.Application")]
    [InlineData("Game.Infrastructure")]
    [InlineData("Game.Headless")]
    [InlineData("StoryDsl.Runtime")]
    public void NonHostAssemblies_DoNotReferenceGodotSharp(string assemblyName)
    {
        var references = Inspect(assemblyName);

        var violation = references.Where(name =>
                name.StartsWith("Godot", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            violation.Count == 0,
            $"{assemblyName} must not depend on Godot, but references: {string.Join(", ", violation)}");
    }

    [Fact]
    public void GameFoundation_DoesNotReferenceOtherGameOrStoryAssemblies()
    {
        var references = Inspect("Game.Foundation");

        var forbidden = references
            .Where(name => name.StartsWith("Game.", StringComparison.Ordinal)
                || name.StartsWith("StoryDsl", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            "Game.Foundation must be pure engine-free and genre-free (BCL + STJ only), " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void GameFoundationHosting_ReferencesOnlyGameFoundation()
    {
        var references = Inspect("Game.Foundation.Hosting");

        var forbidden = references
            .Where(name => (name.StartsWith("Game.", StringComparison.Ordinal)
                    && !string.Equals(name, "Game.Foundation", StringComparison.Ordinal))
                || name.StartsWith("StoryDsl", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            "Game.Foundation.Hosting must only depend on Game.Foundation and BCL " +
            "(zero Game.Core/Game.Application/StoryDsl.Runtime drag), " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Theory]
    [InlineData("Game.Modules.Economy")]
    [InlineData("Game.Modules.Quests")]
    [InlineData("Game.Modules.Cards")]
    public void OptionalModules_ReferenceOnlyGameFoundation(string assemblyName)
    {
        var references = Inspect(assemblyName);

        var forbidden = references
            .Where(name => (name.StartsWith("Game.", StringComparison.Ordinal)
                    && !string.Equals(name, "Game.Foundation", StringComparison.Ordinal))
                || name.StartsWith("StoryDsl", StringComparison.Ordinal)
                || name.StartsWith("System.Net", StringComparison.Ordinal)
                || name.StartsWith("Godot", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            $"{assemblyName} must only depend on Game.Foundation and BCL, " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void GameCore_DoesNotReferenceHigherGameAssemblies()
    {
        var references = Inspect("Game.Core");

        var gameReferences = references
            .Where(name => name.StartsWith("Game.", StringComparison.Ordinal)
                && !string.Equals(name, "Game.Foundation", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            gameReferences.Count == 0,
            "Game.Core must only depend on Game.Foundation, StoryDsl.Runtime, and BCL, " +
            $"but references: {string.Join(", ", gameReferences)}");
    }

    [Fact]
    public void GameApplication_DoesNotReferenceContentInfrastructureOrHeadless()
    {
        var references = Inspect("Game.Application");

        var forbidden = references
            .Where(name => name is "Game.Content" or "Game.Infrastructure" or "Game.Headless")
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            "Game.Application must not depend on Game.Content/Game.Infrastructure/Game.Headless, " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void GameContent_DoesNotReferenceApplicationInfrastructureOrHeadless()
    {
        var references = Inspect("Game.Content");

        var forbidden = references
            .Where(name => name is "Game.Application" or "Game.Infrastructure" or "Game.Headless")
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            "Game.Content must only depend on Game.Core/StoryDsl.Runtime, " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Theory]
    [InlineData("Game.Foundation")]
    [InlineData("Game.Foundation.Hosting")]
    [InlineData("Game.Modules.Economy")]
    [InlineData("Game.Modules.Quests")]
    [InlineData("Game.Modules.Cards")]
    [InlineData("Game.Core")]
    [InlineData("Game.Content")]
    [InlineData("Game.Application")]
    [InlineData("StoryDsl.Runtime")]
    public void RuleLayers_DoNotReferenceSystemNet(string assemblyName)
    {
        var references = Inspect(assemblyName);

        var netReferences = references
            .Where(name => name.StartsWith("System.Net", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            netReferences.Count == 0,
            $"{assemblyName} is a rule/content/application layer and must not use HTTP " +
            $"(System.Net.* is owned by Game.Infrastructure), but references: " +
            $"{string.Join(", ", netReferences)}");
    }

    [Fact]
    public void TestProject_DoesNotReferenceGodotSharp()
    {
        var references = AssemblyReferenceInspector.GetAssemblyReferences(
            Path.Combine(ArchitectureGuardPaths.TestBinDirectory, "Game.Tests.dll"));

        Assert.DoesNotContain(GodotSharp, references);
    }

    private static IReadOnlyList<string> Inspect(string assemblyName) =>
        AssemblyReferenceInspector.GetAssemblyReferences(
            Path.Combine(ArchitectureGuardPaths.TestBinDirectory, assemblyName + ".dll"));
}
