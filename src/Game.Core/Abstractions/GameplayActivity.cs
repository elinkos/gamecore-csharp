namespace Game.Foundation.Abstractions;

/// <summary>
/// 玩法活动生命周期相位。与具体玩法规则无关：战斗、经营、卡牌各自拥有自己的
/// 状态模型，只共享本生命周期（roadmap §6.2/§7；不把不同战斗形态合并成状态模型）。
/// </summary>
public enum GameplayActivityPhase
{
    NotStarted,
    Running,
    Paused,
    Cancelled,
    Completed,
    Failed,
}

/// <summary>进行中的玩法活动能否被存档（roadmap §8.5：由玩法模块声明，不默认可中断恢复）。</summary>
public enum GameplayActivitySavePolicy
{
    CannotSave,
    CanSaveSnapshot,
}

/// <summary>
/// 生命周期失败事实：操作名、失败前相位与异常摘要。活动一旦进入
/// <see cref="GameplayActivityPhase.Failed"/> 即为终态，不回到失败前相位，也不自动重试。
/// </summary>
public sealed record GameplayActivityFailure(
    string Operation,
    GameplayActivityPhase PhaseBeforeFailure,
    string Detail);

/// <summary>
/// 生命周期令牌快照。宿主与异步回调携带它；实例、版本或相位不匹配即过期输入，
/// 由活动拒绝而不是污染模块状态（roadmap §4.1：用生命周期令牌丢弃过期输入）。
/// InstanceId 区分同一 ActivityId/版本/相位的不同活动实例，避免默认 id 相同的新旧活动令牌互相接受。
/// </summary>
public readonly record struct GameplayActivityToken(
    string ActivityId,
    int Version,
    GameplayActivityPhase Phase)
{
    internal Guid InstanceId { get; init; }
}

/// <summary>玩法命令的最小载体；具体命令模型由各玩法模块定义。</summary>
public interface IGameplayCommand
{
    string Kind { get; }
}

/// <summary>命令分发的结构化结果。Payload 是模块特定负载（如战斗的引擎结果），由宿主按活动类型解释。</summary>
public sealed record GameplayCommandResult(
    bool Accepted,
    string? RejectionCode,
    GameplayActivityToken Token,
    object? Payload = null)
{
    public const string RejectionStaleInput = "gameplay_activity_stale_input";
    public const string RejectionNotAcceptingCommands = "gameplay_activity_not_accepting_commands";
    public const string RejectionUnknownCommand = "gameplay_activity_unknown_command";
}

/// <summary>活动快照：宿主面板刷新生命周期状态的最小查询入口。</summary>
public sealed record GameplayActivitySnapshot(
    string ActivityId,
    GameplayActivityPhase Phase,
    int Version,
    GameplayActivityToken Token,
    GameplayActivitySavePolicy SavePolicy,
    bool CanAcceptCommands,
    GameplayActivityFailure? Failure = null)
{
    /// <summary>当前活动快照是否可作为存档快照保存；失败/终态与非快照策略均为 false。</summary>
    public bool IsSaveable =>
        SavePolicy == GameplayActivitySavePolicy.CanSaveSnapshot &&
        Phase is GameplayActivityPhase.Running or GameplayActivityPhase.Paused;
}

/// <summary>结果投影：活动终态后由宿主读取模块特定的结果负载。</summary>
public interface IGameplayResultProjection<TResult>
{
    TResult ProjectResult();
}

/// <summary>
/// 玩法活动生命周期骨架：start/dispatch/query/pause/resume/cancel/complete + save policy。
/// 相位转换与版本推进在此实现（版本每转换一次 +1），子类只实现命令分发与结果负载；
/// 非法相位转换抛 <see cref="InvalidOperationException"/>（状态机编程错误）。
/// Start/Complete 的钩子先于相位提交执行：钩子成功后才提交 Running/Completed；
/// 钩子抛异常则进入显式 Failed 终态（版本 +1）并原样抛出，不回到失败前相位。
/// Failed 是终态：不可重试、不可存档（<see cref="IsSaveable"/> 为 false），旧令牌按过期输入拒绝。
/// 模块需要“命令处理后完成”时调用 <see cref="CompleteAfterDispatch"/>，由基类在分发返回前单点提交，
/// 模块不在 <see cref="DispatchCore"/> 内直接推进生命周期。
/// 结果投影由具体活动类实现 <see cref="IGameplayResultProjection{TResult}"/>（协变）。
/// </summary>
public abstract class GameplayActivity
{
    private GameplayActivityPhase _phase = GameplayActivityPhase.NotStarted;
    private int _version;
    private GameplayActivityFailure? _failure;
    private bool _completeAfterDispatch;
    private readonly Guid _instanceId = Guid.NewGuid();

    protected GameplayActivity(string activityId, GameplayActivitySavePolicy savePolicy)
    {
        ActivityId = activityId ?? throw new ArgumentNullException(nameof(activityId));
        SavePolicy = savePolicy;
    }

    public string ActivityId { get; }

    public GameplayActivityPhase Phase => _phase;

    public int LifecycleVersion => _version;

    public GameplayActivityToken Token =>
        new(ActivityId, _version, _phase) { InstanceId = _instanceId };

    public GameplayActivitySavePolicy SavePolicy { get; }

    /// <summary>失败事实；活动未失败时为 null，失败后保持不覆盖。</summary>
    public GameplayActivityFailure? Failure => _failure;

    /// <summary>当前活动是否可作为存档快照保存；失败与终态不可保存。</summary>
    public bool IsSaveable =>
        SavePolicy == GameplayActivitySavePolicy.CanSaveSnapshot &&
        _phase is GameplayActivityPhase.Running or GameplayActivityPhase.Paused;

    public bool CanAcceptCommands => _phase == GameplayActivityPhase.Running;

    /// <summary>
    /// 启动活动：先执行 <see cref="OnStarted"/>，成功后才提交 Running（版本 +1）。
    /// 钩子异常 → Failed（版本 +1），不留下“Running 但无模块状态”的半启动活动。
    /// </summary>
    public void Start()
    {
        EnsurePhase(GameplayActivityPhase.NotStarted);
        ExecuteHook(nameof(Start), GameplayActivityPhase.NotStarted, OnStarted);
        Transition(GameplayActivityPhase.Running);
    }

    /// <summary>
    /// 分发命令。expectedToken 非空且与当前令牌不一致 → 过期输入拒绝（不抛异常、不改状态）；
    /// 非运行相位 → 结构化拒绝；其余交由模块的 <see cref="DispatchCore"/>。
    /// 模块在 DispatchCore 中通过 <see cref="CompleteAfterDispatch"/> 请求完成后，
    /// 仅在命令结果为 Accepted 时由本方法在返回前统一调用一次 <see cref="Complete"/>；
    /// 结构化拒绝不会改变生命周期，结果令牌反映最终相位/版本。
    /// </summary>
    public GameplayCommandResult Dispatch(IGameplayCommand command, GameplayActivityToken? expectedToken = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (expectedToken is { } expected && expected != Token)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionStaleInput,
                Token);
        }

        if (_phase != GameplayActivityPhase.Running)
        {
            return new GameplayCommandResult(
                false,
                GameplayCommandResult.RejectionNotAcceptingCommands,
                Token);
        }

        _completeAfterDispatch = false;
        var outcome = DispatchCore(command);
        var completeAfterDispatch = _completeAfterDispatch;
        _completeAfterDispatch = false;
        if (completeAfterDispatch && outcome.Accepted)
        {
            Complete();
        }

        return new GameplayCommandResult(
            outcome.Accepted,
            outcome.RejectionCode,
            Token,
            outcome.Payload);
    }

    public void Pause()
    {
        EnsurePhase(GameplayActivityPhase.Running);
        Transition(GameplayActivityPhase.Paused);
        OnPaused();
    }

    public void Resume()
    {
        EnsurePhase(GameplayActivityPhase.Paused);
        Transition(GameplayActivityPhase.Running);
        OnResumed();
    }

    /// <summary>取消：从运行/暂停进入终态，不产生结果负载（与正常完成的结算区分）。</summary>
    public void Cancel()
    {
        EnsurePhase(GameplayActivityPhase.Running, GameplayActivityPhase.Paused);
        Transition(GameplayActivityPhase.Cancelled);
        OnCancelled();
    }

    /// <summary>
    /// 正常完成：先执行 <see cref="OnCompleted"/>（模块结算），成功后才提交 Completed（版本 +1）。
    /// 钩子异常 → Failed（版本 +1）并原样抛出；不自动重试、不回到 Running。
    /// 结算可能已产生部分业务副作用（如战报/资源），跨活动重复结算由单一结算所有权约束，
    /// 生命周期层不做补偿事务。
    /// </summary>
    public void Complete()
    {
        EnsurePhase(GameplayActivityPhase.Running);
        ExecuteHook(nameof(Complete), GameplayActivityPhase.Running, OnCompleted);
        Transition(GameplayActivityPhase.Completed);
    }

    public GameplayActivitySnapshot Query() =>
        new(ActivityId, _phase, _version, Token, SavePolicy, CanAcceptCommands, _failure);

    /// <summary>运行相位下的命令分发（已通过令牌与相位检查）。结果负载由子类的结果投影接口承载。</summary>
    protected abstract GameplayCommandResult DispatchCore(IGameplayCommand command);

    /// <summary>
    /// 在当前命令分发返回前请求完成。基类 <see cref="Dispatch"/> 是唯一提交点，
    /// 确保完成转换不会嵌在模块的 <see cref="DispatchCore"/> 内重复发生。
    /// </summary>
    protected void CompleteAfterDispatch() => _completeAfterDispatch = true;

    protected virtual void OnStarted()
    {
    }

    protected virtual void OnPaused()
    {
    }

    protected virtual void OnResumed()
    {
    }

    protected virtual void OnCancelled()
    {
    }

    protected virtual void OnCompleted()
    {
    }

    private void ExecuteHook(
        string operation,
        GameplayActivityPhase phaseBeforeFailure,
        Action hook)
    {
        try
        {
            hook();
        }
        catch (Exception exception)
        {
            _failure = new GameplayActivityFailure(
                operation,
                phaseBeforeFailure,
                exception.Message);
            Transition(GameplayActivityPhase.Failed);
            throw;
        }
    }

    private void Transition(GameplayActivityPhase next)
    {
        _phase = next;
        _version++;
    }

    private void EnsurePhase(params GameplayActivityPhase[] allowed)
    {
        if (!allowed.Contains(_phase))
        {
            throw new InvalidOperationException(
                $"[gameplay_activity_invalid_transition] Activity '{ActivityId}' is '{_phase}'; " +
                $"operation requires '{string.Join("' or '", allowed)}'.");
        }
    }
}
