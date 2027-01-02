namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 A：程序集依赖守卫。
/// 保证六个纯净核心与可选模块程序集零引擎依赖、零网络库越界，且分层单向严格收敛到 Game.Foundation。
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
    [InlineData("Game.Modules.TurnQueue")]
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
            "Game.Foundation must be pure engine-free and genre-free (BCL only), " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void StoryDslRuntime_DoesNotReferenceAnyGameAssembly()
    {
        var references = Inspect("StoryDsl.Runtime");

        var forbidden = references
            .Where(name => name.StartsWith("Game.", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            forbidden.Count == 0,
            "StoryDsl.Runtime must stay standalone, " +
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
            "Game.Foundation.Hosting must only depend on Game.Foundation and BCL, " +
            $"but references: {string.Join(", ", forbidden)}");
    }

    [Theory]
    [InlineData("Game.Modules.Economy")]
    [InlineData("Game.Modules.Quests")]
    [InlineData("Game.Modules.Cards")]
    [InlineData("Game.Modules.TurnQueue")]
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

    [Theory]
    [InlineData("Game.Foundation")]
    [InlineData("Game.Foundation.Hosting")]
    [InlineData("Game.Modules.Economy")]
    [InlineData("Game.Modules.Quests")]
    [InlineData("Game.Modules.Cards")]
    [InlineData("Game.Modules.TurnQueue")]
    [InlineData("StoryDsl.Runtime")]
    public void RuleLayers_DoNotReferenceSystemNet(string assemblyName)
    {
        var references = Inspect(assemblyName);

        var netReferences = references
            .Where(name => name.StartsWith("System.Net", StringComparison.Ordinal))
            .ToList();

        Assert.True(
            netReferences.Count == 0,
            $"{assemblyName} must not reference System.Net.* directly, but references: " +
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
