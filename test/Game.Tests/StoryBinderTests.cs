using Game.Application;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Tests;

public sealed class StoryBinderTests
{
    [Fact]
    public async Task StoryCommandBinder_BindsParamsArrayArguments()
    {
        var target = new RecordingTarget();
        var binder = new StoryCommandBinder(target);

        var executed = binder.TryExecute(
            "music",
            [ExprValue.FromString("a"), ExprValue.FromString("b"), ExprValue.FromString("c")],
            CancellationToken.None,
            out var result);

        Assert.True(executed);
        await result;
        Assert.Equal(["a", "b", "c"], target.TrackIds);
    }

    [Fact]
    public async Task StoryCommandBinder_AllowsCommandsToReturnJumpResults()
    {
        var target = new RecordingTarget();
        var binder = new StoryCommandBinder(target);

        var executed = binder.TryExecute(
            "jump",
            [ExprValue.FromString("next")],
            CancellationToken.None,
            out var result);

        Assert.True(executed);
        Assert.Equal("next", (await result).JumpTarget);
    }

    [Fact]
    public async Task StoryCommandBinder_BindsOptionalArgumentBeforeCancellationToken()
    {
        var target = new RecordingTarget();
        var binder = new StoryCommandBinder(target);
        using var source = new CancellationTokenSource();

        var executedDefault = binder.TryExecute(
            "select_talent",
            [],
            source.Token,
            out var defaultResult);

        Assert.True(executedDefault);
        await defaultResult;
        Assert.Equal("default_hero", target.SelectedTalentCharacterId);
        Assert.Equal(source.Token, target.SelectedTalentCancellationToken);

        var executedExplicit = binder.TryExecute(
            "select_talent",
            [ExprValue.FromString("hero_2")],
            source.Token,
            out var explicitResult);

        Assert.True(executedExplicit);
        await explicitResult;
        Assert.Equal("hero_2", target.SelectedTalentCharacterId);
        Assert.Equal(source.Token, target.SelectedTalentCancellationToken);
    }

    [Fact]
    public async Task StoryCommandBinder_BindsCommandsFromMultipleTargets()
    {
        var first = new RecordingTarget();
        var second = new SecondaryRecordingTarget();
        var binder = new StoryCommandBinder(new object[] { first, second });

        var executedFirst = binder.TryExecute(
            "jump",
            [ExprValue.FromString("next")],
            CancellationToken.None,
            out var firstResult);
        var executedSecond = binder.TryExecute(
            "secondary",
            [ExprValue.FromString("value")],
            CancellationToken.None,
            out var secondResult);

        Assert.True(executedFirst);
        Assert.True(executedSecond);
        Assert.Equal("next", (await firstResult).JumpTarget);
        await secondResult;
        Assert.Equal("value", second.Value);
    }

    [Fact]
    public async Task StoryCommandBinder_DirectRegistration_BindsWithoutReflection()
    {
        var recordedTrack = string.Empty;
        var recordedQty = 0;
        var binder = new StoryCommandBinder()
            .RegisterStringCommand(["set_bgm"], "TestHost", "SetBgm", "track", track =>
            {
                recordedTrack = track;
                return ValueTask.CompletedTask;
            })
            .RegisterStringOptionalInt32Command(["give"], "TestHost", "Give", "id", "qty", 2, (id, qty) =>
            {
                recordedTrack = id;
                recordedQty = qty;
                return ValueTask.CompletedTask;
            });

        Assert.True(binder.TryExecute("set_bgm", [ExprValue.FromString("theme_1")], CancellationToken.None, out var bgmTask));
        await bgmTask;
        Assert.Equal("theme_1", recordedTrack);

        Assert.True(binder.TryExecute("give", [ExprValue.FromString("elixir")], CancellationToken.None, out var giveTask));
        await giveTask;
        Assert.Equal("elixir", recordedTrack);
        Assert.Equal(2, recordedQty);
    }

    [Fact]
    public void StoryCommandDispatcher_DirectRegistrations_MatchEveryStoryCommandAttribute()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var dispatcher = new StoryCommandDispatcher(session, NullRpgStoryHost.Instance);
        var expected = new StoryCommandBinder(
            StoryCommandDispatcher.CommandLibraryTypes.Select(type =>
                type == typeof(StoryStateCommands) || type == typeof(StorySpecialFlowCommands)
                    ? Activator.CreateInstance(type, session, NullRpgStoryHost.Instance)!
                    : Activator.CreateInstance(type, session)!));

        Assert.Equal(expected.Descriptors.Keys.OrderBy(static k => k), dispatcher.Descriptors.Keys.OrderBy(static k => k));
        foreach (var (name, expectedDesc) in expected.Descriptors)
        {
            var actualDesc = dispatcher.Descriptors[name];
            Assert.Equal(expectedDesc.DeclaringType, actualDesc.DeclaringType);
            Assert.Equal(expectedDesc.MethodName, actualDesc.MethodName);
            Assert.Equal(expectedDesc.Parameters, actualDesc.Parameters);
        }
    }

    private sealed class RecordingTarget
    {
        public IReadOnlyList<string> TrackIds { get; private set; } = [];
        public string? SelectedTalentCharacterId { get; private set; }
        public CancellationToken SelectedTalentCancellationToken { get; private set; }

        [StoryCommand("music")]
        private ValueTask ExecuteMusicAsync(params string[] trackIds)
        {
            TrackIds = trackIds;
            return ValueTask.CompletedTask;
        }

        [StoryCommand("select_talent")]
        private ValueTask ExecuteSelectTalentAsync(
            string characterId = "default_hero",
            CancellationToken cancellationToken = default)
        {
            SelectedTalentCharacterId = characterId;
            SelectedTalentCancellationToken = cancellationToken;
            return ValueTask.CompletedTask;
        }

        [StoryCommand("jump")]
        private StoryCommandResult ExecuteJump(string target) => StoryCommandResult.Jump(target);
    }

    private sealed class SecondaryRecordingTarget
    {
        public string? Value { get; private set; }

        [StoryCommand("secondary")]
        private ValueTask ExecuteSecondaryAsync(string value)
        {
            Value = value;
            return ValueTask.CompletedTask;
        }
    }
}
