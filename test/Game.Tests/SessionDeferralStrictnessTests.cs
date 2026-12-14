using Game.Application;

namespace Game.Tests;

/// <summary>
/// 本批 A1：通知 deferral 只允许单一同步 scope。嵌套/跨线程发布必须显式失败，
/// 不允许父 scope 释放后留下仍活跃的子 scope 把后续发布降级为立即发布。
/// </summary>
public sealed class SessionDeferralStrictnessTests
{
    [Fact]
    public void DeferNotifications_NestedScope_ThrowsBeforeCreatingChildScope()
    {
        var sessionEvents = new SessionEvents();
        var calls = new List<string>();
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls.Add("currency"));

        using var parent = sessionEvents.DeferNotifications();
        var exception = Assert.Throws<InvalidOperationException>(
            () => sessionEvents.DeferNotifications());

        Assert.Contains("[session_event_deferral_nested]", exception.Message, StringComparison.Ordinal);
        sessionEvents.Publish(new CurrencyChangedEvent());
        Assert.Empty(calls);
        parent.Commit();
        Assert.Equal(["currency"], calls);
    }

    [Fact]
    public async Task DeferNotifications_ConcurrentPublishFromAnotherThread_ThrowsInsteadOfPublishingImmediately()
    {
        var sessionEvents = new SessionEvents();
        var calls = 0;
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls++);

        using var deferral = sessionEvents.DeferNotifications();
        var publishTask = Task.Run(() => sessionEvents.Publish(new CurrencyChangedEvent()));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => publishTask);
        Assert.Contains("[session_event_deferral_concurrent]", exception.Message, StringComparison.Ordinal);
        Assert.Equal(0, calls);

        deferral.Commit();
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task DeferNotifications_PublishAfterCommitFromAsyncContinuation_PublishesImmediately()
    {
        var sessionEvents = new SessionEvents();
        var calls = 0;
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls++);

        var deferral = sessionEvents.DeferNotifications();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var publishTask = Task.Run(async () =>
        {
            await gate.Task;
            sessionEvents.Publish(new CurrencyChangedEvent());
        });

        deferral.Commit();
        gate.SetResult();
        await publishTask;

        Assert.Equal(1, calls);
    }
}
