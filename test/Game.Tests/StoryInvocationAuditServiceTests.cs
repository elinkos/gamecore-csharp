using Game.Application;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class StoryInvocationAuditServiceTests
{
    [Fact]
    public void Audit_ReportsUnknownCommandAndMakesReadinessFail()
    {
        var repository = TestContentFactory.CreateRepository(storyScripts:
        [
            new StoryScript(1,
            [
                new Segment("start",
                [
                    new CommandStep("missing_command", []),
                ]),
            ]),
        ]);
        var session = new GameSession(new GameState(), repository);

        var audit = session.StoryInvocationAuditService.Audit();
        var readiness = session.GameFrameworkReadinessService.Scan();

        var issue = Assert.Single(audit.Issues, item => item.Code == "STORY_INVOCATION_UNKNOWN");
        Assert.Equal(StoryInvocationAuditStatus.Invalid, issue.Status);
        Assert.Contains("/steps/0", issue.JsonPointer, StringComparison.Ordinal);
        Assert.False(readiness.IsReady);
        Assert.Contains(readiness.Issues, item =>
            item.Category == GameFrameworkReadinessService.CategoryContent &&
            item.Code == "story_invocation_unknown");
    }

    [Fact]
    public void Audit_ReportsLiteralTypeErrorsAndDefersVariableTypes()
    {
        var repository = TestContentFactory.CreateRepository(storyScripts:
        [
            new StoryScript(1,
            [
                new Segment("start",
                [
                    new CommandStep("get_money", [new LiteralExprNode(ExprValue.FromString("ten"))]),
                    new CommandStep("get_money", [new VariableExprNode("reward")]),
                ]),
            ]),
        ]);
        var session = new GameSession(new GameState(), repository);

        var report = session.StoryInvocationAuditService.Audit();

        Assert.Contains(report.Issues, item =>
            item.Code == "STORY_INVOCATION_ARGUMENT_TYPE" &&
            item.Status == StoryInvocationAuditStatus.Invalid);
        Assert.Contains(report.Issues, item =>
            item.Code == "STORY_INVOCATION_ARGUMENT_DEFERRED" &&
            item.Status == StoryInvocationAuditStatus.Deferred);
        Assert.Equal(1, report.DeferredCount);
    }
}
