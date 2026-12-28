using Game.Foundation.Model;
using Game.Foundation.Serialization;


namespace Game.Foundation.Simulation;

public sealed record FixedStepOptions(
    double StepDurationSeconds = 1.0 / 60.0,
    int MaxSubStepsPerFrame = 8);

public sealed record FixedStepScheduledTaskRecord(
    string TaskId,
    long DueTick,
    long IntervalTicks,
    int Priority);

public sealed record FixedStepSnapshot(
    long CurrentTick,
    double AccumulatorSeconds,
    double TimeScale,
    bool IsPaused,
    IReadOnlyList<FixedStepScheduledTaskRecord> Tasks);

public readonly record struct FixedStepAdvanceResult(
    int ExecutedTicks,
    long CurrentTick,
    bool Clamped,
    IReadOnlyList<string> FiredTaskIds);

/// <summary>
/// 引擎无关、确定性的定步长仿真调度器：支持可变帧间隔累积、防死亡螺旋步数钳制、
/// 倍速与暂停控制、按 (DueTick, Priority, TaskId) 严格确定性排序的任务调度。
/// </summary>
public sealed class FixedStepScheduler
{
    public const string DefaultExtensionModuleId = "core.simulation.fixed_step";

    private readonly double _stepDurationSeconds;
    private readonly int _maxSubStepsPerFrame;
    private readonly Dictionary<string, ScheduledTask> _tasks = new(StringComparer.Ordinal);

    private sealed class ScheduledTask
    {
        public required string TaskId { get; init; }
        public long DueTick { get; set; }
        public long IntervalTicks { get; init; }
        public int Priority { get; init; }
    }

    public FixedStepScheduler(FixedStepOptions? options = null)
    {
        var opts = options ?? new FixedStepOptions();
        if (double.IsNaN(opts.StepDurationSeconds) || double.IsInfinity(opts.StepDurationSeconds) || opts.StepDurationSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "StepDurationSeconds must be a finite positive number.");
        }

        if (opts.MaxSubStepsPerFrame < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxSubStepsPerFrame must be at least 1.");
        }

        _stepDurationSeconds = opts.StepDurationSeconds;
        _maxSubStepsPerFrame = opts.MaxSubStepsPerFrame;
    }

    public double StepDurationSeconds => _stepDurationSeconds;
    public int MaxSubStepsPerFrame => _maxSubStepsPerFrame;
    public long CurrentTick { get; private set; }
    public double AccumulatorSeconds { get; private set; }
    public double TimeScale { get; private set; } = 1.0;
    public bool IsPaused { get; private set; }
    public int ActiveTaskCount => _tasks.Count;

    public void SetTimeScale(double timeScale)
    {
        if (double.IsNaN(timeScale) || double.IsInfinity(timeScale) || timeScale < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeScale), "TimeScale must be a finite non-negative number.");
        }

        TimeScale = timeScale;
    }

    public void SetPaused(bool paused) => IsPaused = paused;

    public void ScheduleAfter(string taskId, long delayTicks, int priority = 0) =>
        ScheduleInternal(taskId, delayTicks, intervalTicks: 0, priority);

    public void ScheduleEvery(string taskId, long delayTicks, long intervalTicks, int priority = 0)
    {
        if (intervalTicks < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalTicks), "IntervalTicks must be at least 1.");
        }

        ScheduleInternal(taskId, delayTicks, intervalTicks, priority);
    }

    private void ScheduleInternal(string taskId, long delayTicks, long intervalTicks, int priority)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskId);
        if (delayTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delayTicks), "DelayTicks cannot be negative.");
        }

        var normalizedId = taskId.Trim();
        _tasks[normalizedId] = new ScheduledTask
        {
            TaskId = normalizedId,
            DueTick = checked(CurrentTick + delayTicks),
            IntervalTicks = intervalTicks,
            Priority = priority,
        };
    }

    public bool Cancel(string taskId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskId);
        return _tasks.Remove(taskId.Trim());
    }

    public FixedStepAdvanceResult Advance(
        double deltaSeconds,
        Action<long>? onFixedTick = null,
        Action<string, long>? onTaskFired = null)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "DeltaSeconds must be finite and non-negative.");
        }

        if (IsPaused || TimeScale == 0.0 || deltaSeconds == 0.0)
        {
            return new FixedStepAdvanceResult(0, CurrentTick, false, []);
        }

        var scaled = deltaSeconds * TimeScale;
        if (double.IsNaN(scaled) || double.IsInfinity(scaled))
        {
            AccumulatorSeconds = 0.0;
            return new FixedStepAdvanceResult(0, CurrentTick, true, []);
        }

        var nextAccumulator = AccumulatorSeconds + scaled;
        if (double.IsNaN(nextAccumulator) || double.IsInfinity(nextAccumulator))
        {
            AccumulatorSeconds = 0.0;
            return new FixedStepAdvanceResult(0, CurrentTick, true, []);
        }

        AccumulatorSeconds = nextAccumulator;
        var executed = 0;
        var clamped = false;
        List<string>? fired = null;
        var epsilon = Math.Min(1e-12, _stepDurationSeconds * 1e-9);

        while (AccumulatorSeconds + epsilon >= _stepDurationSeconds)
        {
            if (executed >= _maxSubStepsPerFrame)
            {
                // 丢弃多余累积，防止切后台或卡顿恢复时发生螺旋卡死。
                AccumulatorSeconds %= _stepDurationSeconds;
                clamped = true;
                break;
            }

            AccumulatorSeconds = Math.Max(0.0, AccumulatorSeconds - _stepDurationSeconds);
            CurrentTick = checked(CurrentTick + 1);
            executed++;

            onFixedTick?.Invoke(CurrentTick);
            FireDueTasks(CurrentTick, ref fired, onTaskFired);
        }

        return new FixedStepAdvanceResult(executed, CurrentTick, clamped, fired is null ? [] : fired);
    }

    private void FireDueTasks(long tick, ref List<string>? firedLog, Action<string, long>? onTaskFired)
    {
        if (_tasks.Count == 0)
        {
            return;
        }

        var hasDue = false;
        foreach (var task in _tasks.Values)
        {
            if (task.DueTick <= tick)
            {
                hasDue = true;
                break;
            }
        }

        if (!hasDue)
        {
            return;
        }

        var due = _tasks.Values
            .Where(task => task.DueTick <= tick)
            .OrderBy(static task => task.DueTick)
            .ThenByDescending(static task => task.Priority)
            .ThenBy(static task => task.TaskId, StringComparer.Ordinal)
            .ToArray();

        foreach (var task in due)
        {
            // 重入保护：回调中若已取消或重排该任务 ID，跳过旧快照条目
            if (!_tasks.TryGetValue(task.TaskId, out var current) || !ReferenceEquals(current, task))
            {
                continue;
            }

            if (task.IntervalTicks > 0)
            {
                task.DueTick = checked(tick + task.IntervalTicks);
            }
            else
            {
                _tasks.Remove(task.TaskId);
            }

            firedLog ??= [];
            firedLog.Add(task.TaskId);
            onTaskFired?.Invoke(task.TaskId, tick);
        }
    }

    public FixedStepSnapshot ToSnapshot() =>
        new(
            CurrentTick,
            AccumulatorSeconds,
            TimeScale,
            IsPaused,
            _tasks.Values
                .OrderBy(static t => t.DueTick)
                .ThenByDescending(static t => t.Priority)
                .ThenBy(static t => t.TaskId, StringComparer.Ordinal)
                .Select(static t => new FixedStepScheduledTaskRecord(t.TaskId, t.DueTick, t.IntervalTicks, t.Priority))
                .ToArray());

    public void Restore(FixedStepSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.CurrentTick < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Snapshot CurrentTick cannot be negative.");
        }

        if (double.IsNaN(snapshot.AccumulatorSeconds) || double.IsInfinity(snapshot.AccumulatorSeconds) || snapshot.AccumulatorSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Snapshot AccumulatorSeconds must be non-negative and finite.");
        }

        if (double.IsNaN(snapshot.TimeScale) || double.IsInfinity(snapshot.TimeScale) || snapshot.TimeScale < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Snapshot TimeScale must be non-negative and finite.");
        }

        var staged = new Dictionary<string, ScheduledTask>(StringComparer.Ordinal);
        ArgumentNullException.ThrowIfNull(snapshot.Tasks);
        foreach (var task in snapshot.Tasks)
        {
            if (task is null || string.IsNullOrWhiteSpace(task.TaskId) || task.DueTick < 0 || task.IntervalTicks < 0)
            {
                throw new InvalidOperationException("FixedStepSnapshot contains an invalid scheduled task.");
            }

            var id = task.TaskId.Trim();
            staged[id] = new ScheduledTask
            {
                TaskId = id,
                DueTick = task.DueTick,
                IntervalTicks = task.IntervalTicks,
                Priority = task.Priority,
            };
        }

        CurrentTick = snapshot.CurrentTick;
        AccumulatorSeconds = snapshot.AccumulatorSeconds;
        TimeScale = snapshot.TimeScale;
        IsPaused = snapshot.IsPaused;
        _tasks.Clear();
        foreach (var pair in staged)
        {
            _tasks[pair.Key] = pair.Value;
        }
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), FoundationJsonContext.PortableDefault.FixedStepSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, FoundationJsonContext.PortableDefault.FixedStepSnapshot, out var snapshot)
            || snapshot is null)
        {
            return false;
        }

        Restore(snapshot);
        return true;
    }
}
