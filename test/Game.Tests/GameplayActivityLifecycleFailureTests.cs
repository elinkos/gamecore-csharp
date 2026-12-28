using Game.Foundation.Abstractions;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 生命周期失败语义验收：Start/Complete 钩子先于相位提交执行；钩子异常进入显式 Failed 终态
/// （GameplayActivityFailure: Operation/PhaseBeforeFailure/Detail）并递增版本；Failed 不可重试、
/// 不可存档、旧令牌 stale；命令处理后的完成由基类 CompleteAfterDispatch 单点提交。
/// </summary>
public sealed class GameplayActivityLifecycleFailureTests
{
    private sealed record ProbeCommand(string Kind) : IGameplayCommand;

    private sealed class ProbeActivity : GameplayActivity
    {
        private readonly Action? _onStarted;
        private readonly Action? _onCompleted;
        private readonly bool _completeAfterDispatch;
        private readonly bool _dispatchAccepted;

        public ProbeActivity(
            GameplayActivitySavePolicy savePolicy = GameplayActivitySavePolicy.CanSaveSnapshot,
            Action? onStarted = null,
            Action? onCompleted = null,
            bool completeAfterDispatch = false,
            bool dispatchAccepted = true,
            string activityId = "probe")
            : base(activityId, savePolicy)
        {
            _onStarted = onStarted;
            _onCompleted = onCompleted;
            _completeAfterDispatch = completeAfterDispatch;
            _dispatchAccepted = dispatchAccepted;
        }

        public int StartedHookCount { get; private set; }

        public int CompletedHookCount { get; private set; }

        public GameplayActivityPhase? PhaseObservedInStarted { get; private set; }

        public GameplayActivityPhase? PhaseObservedInCompleted { get; private set; }

        protected override void OnStarted()
        {
            StartedHookCount++;
            PhaseObservedInStarted = Phase;
            _onStarted?.Invoke();
        }

        protected override void OnCompleted()
        {
            CompletedHookCount++;
            PhaseObservedInCompleted = Phase;
            _onCompleted?.Invoke();
        }

        protected override GameplayCommandResult DispatchCore(IGameplayCommand command)
        {
            if (_completeAfterDispatch)
            {
                CompleteAfterDispatch();
            }

            return new GameplayCommandResult(
                _dispatchAccepted,
                _dispatchAccepted ? null : GameplayCommandResult.RejectionNotAcceptingCommands,
                Token);
        }
    }

    [Fact]
    public void Start_HookRunsBeforeRunningCommit()
    {
        var activity = new ProbeActivity();

        activity.Start();

        Assert.Equal(1, activity.StartedHookCount);
        Assert.Equal(GameplayActivityPhase.NotStarted, activity.PhaseObservedInStarted);
        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.Null(activity.Failure);
    }

    [Fact]
    public void Start_HookFailure_TransitionsToFailedAndBumpsVersion()
    {
        var activity = new ProbeActivity(
            onStarted: () => throw new InvalidOperationException("start hook boom"));

        var exception = Assert.Throws<InvalidOperationException>(activity.Start);

        Assert.Equal("start hook boom", exception.Message);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.False(activity.CanAcceptCommands);
        Assert.False(activity.IsSaveable);

        var failure = Assert.IsType<GameplayActivityFailure>(activity.Failure);
        Assert.Equal(nameof(GameplayActivity.Start), failure.Operation);
        Assert.Equal(GameplayActivityPhase.NotStarted, failure.PhaseBeforeFailure);
        Assert.Contains("start hook boom", failure.Detail, StringComparison.Ordinal);

        var snapshot = activity.Query();
        Assert.Equal(GameplayActivityPhase.Failed, snapshot.Phase);
        Assert.False(snapshot.CanAcceptCommands);
        Assert.False(snapshot.IsSaveable);
        Assert.Equal(failure, snapshot.Failure);
    }

    [Fact]
    public void Start_AfterFailure_IsNotRetryable()
    {
        var activity = new ProbeActivity(
            onStarted: () => throw new InvalidOperationException("start hook boom"));
        Assert.Throws<InvalidOperationException>(activity.Start);

        var retry = Assert.Throws<InvalidOperationException>(activity.Start);

        Assert.Contains("gameplay_activity_invalid_transition", retry.Message, StringComparison.Ordinal);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.Equal(1, activity.StartedHookCount);
    }

    [Fact]
    public void Complete_HookRunsBeforeCompletedCommit()
    {
        var activity = new ProbeActivity();
        activity.Start();

        activity.Complete();

        Assert.Equal(1, activity.CompletedHookCount);
        Assert.Equal(GameplayActivityPhase.Running, activity.PhaseObservedInCompleted);
        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        Assert.Equal(2, activity.LifecycleVersion);
        Assert.Null(activity.Failure);
    }

    [Fact]
    public void Complete_HookFailure_TransitionsToFailedAndBumpsVersion()
    {
        var activity = new ProbeActivity(
            onCompleted: () => throw new InvalidOperationException("complete hook boom"));
        activity.Start();
        var runningToken = activity.Token;

        var exception = Assert.Throws<InvalidOperationException>(activity.Complete);

        Assert.Equal("complete hook boom", exception.Message);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(2, activity.LifecycleVersion);
        Assert.False(activity.IsSaveable);

        var failure = Assert.IsType<GameplayActivityFailure>(activity.Failure);
        Assert.Equal(nameof(GameplayActivity.Complete), failure.Operation);
        Assert.Equal(GameplayActivityPhase.Running, failure.PhaseBeforeFailure);
        Assert.Contains("complete hook boom", failure.Detail, StringComparison.Ordinal);

        // 失败转换使旧令牌（Running/版本 1）过期；即使携带失败后的新令牌也不再接收命令。
        var stale = activity.Dispatch(new ProbeCommand("probe"), runningToken);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
        Assert.Equal(runningToken.Version + 1, stale.Token.Version);
        Assert.Equal(GameplayActivityPhase.Failed, stale.Token.Phase);

        var failedToken = activity.Token;
        var closed = activity.Dispatch(new ProbeCommand("probe"), failedToken);
        Assert.False(closed.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionNotAcceptingCommands, closed.RejectionCode);
    }

    [Fact]
    public void Complete_AfterFailure_IsNotRetryable()
    {
        var activity = new ProbeActivity(
            onCompleted: () => throw new InvalidOperationException("complete hook boom"));
        activity.Start();
        Assert.Throws<InvalidOperationException>(activity.Complete);

        var retry = Assert.Throws<InvalidOperationException>(activity.Complete);

        Assert.Contains("gameplay_activity_invalid_transition", retry.Message, StringComparison.Ordinal);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(2, activity.LifecycleVersion);
        Assert.Equal(1, activity.CompletedHookCount);
        Assert.NotNull(activity.Failure);
    }

    [Fact]
    public void CompleteAfterDispatch_IsCommittedOnceByBaseClass()
    {
        var activity = new ProbeActivity(completeAfterDispatch: true);
        activity.Start();

        var result = activity.Dispatch(new ProbeCommand("finish"));

        Assert.True(result.Accepted);
        Assert.Equal(1, activity.CompletedHookCount);
        Assert.Equal(GameplayActivityPhase.Running, activity.PhaseObservedInCompleted);
        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        Assert.Equal(2, activity.LifecycleVersion);
        Assert.Equal(GameplayActivityPhase.Completed, result.Token.Phase);
        Assert.Equal(2, result.Token.Version);
    }

    [Fact]
    public void CompleteAfterDispatch_WhenCompletionHookFails_TransitionsToFailedAndThrows()
    {
        var activity = new ProbeActivity(
            onCompleted: () => throw new InvalidOperationException("completion boom"),
            completeAfterDispatch: true);
        activity.Start();
        var runningToken = activity.Token;

        var exception = Assert.Throws<InvalidOperationException>(
            () => activity.Dispatch(new ProbeCommand("finish")));

        Assert.Equal("completion boom", exception.Message);
        Assert.Equal(GameplayActivityPhase.Failed, activity.Phase);
        Assert.Equal(2, activity.LifecycleVersion);
        var failure = Assert.IsType<GameplayActivityFailure>(activity.Failure);
        Assert.Equal(nameof(GameplayActivity.Complete), failure.Operation);
        Assert.Equal(GameplayActivityPhase.Running, failure.PhaseBeforeFailure);

        var stale = activity.Dispatch(new ProbeCommand("probe"), runningToken);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
    }

    [Fact]
    public void Tokens_AreInstanceUnique_EvenWithSameActivityId()
    {
        var first = new ProbeActivity(activityId: "probe_same_id");
        var second = new ProbeActivity(activityId: "probe_same_id");
        first.Start();
        second.Start();

        Assert.Equal(first.ActivityId, second.ActivityId);
        Assert.NotEqual(first.Token, second.Token);

        var stale = second.Dispatch(new ProbeCommand("probe"), first.Token);
        Assert.False(stale.Accepted);
        Assert.Equal(GameplayCommandResult.RejectionStaleInput, stale.RejectionCode);
    }

    [Fact]
    public void CompleteAfterDispatch_RejectedCommand_DoesNotChangeLifecycle()
    {
        var activity = new ProbeActivity(completeAfterDispatch: true, dispatchAccepted: false);
        activity.Start();

        var result = activity.Dispatch(new ProbeCommand("rejected"));

        Assert.False(result.Accepted);
        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
        Assert.Equal(1, activity.LifecycleVersion);
        Assert.Equal(0, activity.CompletedHookCount);
    }

    [Fact]
    public void IsSaveable_RequiresSnapshotPolicyAndLivePhase()
    {
        var cannotSave = new ProbeActivity(GameplayActivitySavePolicy.CannotSave);
        cannotSave.Start();
        Assert.False(cannotSave.IsSaveable);
        Assert.False(cannotSave.Query().IsSaveable);
    }
}
