using Game.Application;
using Game.Content.Loading;
using Game.Core.Model;
using Game.Core.Serialization;
using System.Text.Json;

using Game.Foundation.Serialization;

namespace Game.Tests;

[Trait("Scope", "HostRepo")]
public sealed class GameFrameworkReadinessServiceTests
{
    private static string RealContentDirectoryPath =>
        Path.Combine(AppContext.BaseDirectory, "data");

    [Fact]
    public void RealContentScan_ReportsRunnableContent()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(gameConfig.InitialPartyCharacterIds);
        var session = new GameSession(state, repository, config: gameConfig);

        var report = session.GameFrameworkReadinessService.Scan();

        Assert.True(report.CheckCount > 0);
        Assert.True(report.PassedCount > 0);
        Assert.True(report.IsFrameworkReady);
        Assert.True(report.IsReady);
        Assert.Equal(0, report.ContentIssueCount);
        Assert.Contains(report.Checks, check => check.Id == "story.invocation_schema" && check.Passed);
        Assert.Equal(report.CheckCount, report.Checks.Count);
        Assert.Equal(report.FrameworkIssueCount, report.Issues.Count(issue =>
            issue.Category == GameFrameworkReadinessService.CategoryFramework &&
            issue.Severity == GameFrameworkReadinessService.SeverityError));
        Assert.Equal(report.ContentIssueCount, report.Issues.Count(issue =>
            issue.Category == GameFrameworkReadinessService.CategoryContent &&
            issue.Severity == GameFrameworkReadinessService.SeverityError));
    }

    private static GameConfig LoadGameConfig()
    {
        var path = Path.Combine(RealContentDirectoryPath, "game-config.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GameConfig>(json, GameJson.Default)
               ?? throw new InvalidOperationException($"Unable to deserialize game config: {path}");
    }
}
