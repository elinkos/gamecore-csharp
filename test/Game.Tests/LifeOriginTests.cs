using Game.Application;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class LifeOriginTests
{
    [Fact]
    public async Task LifeOriginCommand_WritesStructuredStateAndStoryProjection()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var dispatcher = new StoryCommandDispatcher(session, new ThrowingRuntimeHost());
        var publishedEvents = new List<object>();
        var unsubscribe = session.Events.SubscribeAll(publishedEvents.Add);

        try
        {
            await dispatcher.ExecuteCommandAsync(
                "life_origin",
                [ExprValue.FromString("origin"), ExprValue.FromString("出身_农家")],
                default);
            await dispatcher.ExecuteCommandAsync(
                "life_origin",
                [ExprValue.FromString("origin"), ExprValue.FromString("出身_商贾")],
                default);
            await dispatcher.ExecuteCommandAsync(
                "life_origin",
                [ExprValue.FromString("history"), ExprValue.FromString("经历_灵鱼相救")],
                default);
            await dispatcher.ExecuteCommandAsync(
                "life_origin",
                [ExprValue.FromString("history"), ExprValue.FromString("经历_灵鱼相救")],
                default);
        }
        finally
        {
            unsubscribe.Dispose();
        }

        Assert.Equal("出身_商贾", session.State.LifeOrigin.OriginId);
        Assert.Equal(["经历_灵鱼相救"], session.State.LifeOrigin.HistoryEventIds);
        AssertStringVariable(session.State, "人生_origin", "出身_商贾");
        AssertBooleanVariable(session.State, "人生_origin_出身_商贾", true);
        AssertBooleanVariable(session.State, "人生_history_经历_灵鱼相救", true);
        Assert.False(session.State.Story.TryGetVariable("人生_origin_出身_农家", out _));
        Assert.Equal(4, publishedEvents.OfType<LifeOriginChangedEvent>().Count());
        Assert.Equal(4, publishedEvents.OfType<StoryStateChangedEvent>().Count());
    }

    private static void AssertStringVariable(GameState state, string name, string expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsString(name));
    }

    private static void AssertBooleanVariable(GameState state, string name, bool expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsBoolean(name));
    }

    private sealed class ThrowingRuntimeHost : IRpgStoryHost
    {
        public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected dialogue host call.");

        public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected variable host call.");

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected predicate host call.");

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException($"Unexpected command host call '{name}'.");

        public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected choice host call.");

        public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected battle host call.");
    }
}

