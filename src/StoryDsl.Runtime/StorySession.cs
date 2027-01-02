using System.Text.Json.Serialization;

namespace StoryDsl;

[JsonConverter(typeof(JsonStringEnumConverter<StoryCursorStatus>))]
public enum StoryCursorStatus
{
    Ready = 0,
    AwaitingDialogue = 1,
    AwaitingChoice = 2,
    AwaitingInteraction = 3,
    Completed = 4,
    JumpedToMissingSegment = 5,
    StepBudgetExceeded = 6,
}

[JsonConverter(typeof(JsonStringEnumConverter<StoryCursorFrameKind>))]
public enum StoryCursorFrameKind
{
    Segment = 0,
    ChoiceOption = 1,
    BranchCase = 2,
    BranchFallback = 3,
    InteractionOutcome = 4,
}

public sealed record StoryCursorFrame(
    StoryCursorFrameKind Kind,
    int StepIndex,
    int OptionOrCaseIndex = -1,
    string? OutcomeKey = null);

public sealed record StoryCursorSnapshot(
    int Version,
    string SegmentId,
    bool SegmentEntered,
    IReadOnlyList<StoryCursorFrame> Frames,
    int ExecutedSteps,
    int MaxExecutedSteps,
    StoryCursorStatus Status,
    StoryLocation? LastLocation = null)
{
    public const int CurrentVersion = 1;
}

public sealed record StoryAdvanceResult(
    StoryCursorStatus Status,
    string SegmentId,
    StoryLocation? Location,
    int ExecutedSteps,
    StoryDialogue? Dialogue = null,
    StoryChoice? Choice = null,
    StoryInteraction? Interaction = null)
{
    public bool IsFinished =>
        Status is StoryCursorStatus.Completed or StoryCursorStatus.JumpedToMissingSegment or StoryCursorStatus.StepBudgetExceeded;

    public bool RequiresInput =>
        Status is StoryCursorStatus.AwaitingDialogue or StoryCursorStatus.AwaitingChoice or StoryCursorStatus.AwaitingInteraction;
}

/// <summary>
/// Explicit, frame-driven, snapshot-serializable story execution session.
/// Allows game engines with synchronous tick loops or save/load boundaries to step
/// through a compiled <see cref="StoryProgram"/> without holding an active async call stack.
/// </summary>
public sealed class StorySession
{
    private readonly StoryProgram _program;
    private readonly List<StoryCursorFrame> _frames;
    private readonly int _maxExecutedSteps;
    private string _segmentId;
    private bool _segmentEntered;
    private int _executedSteps;
    private StoryCursorStatus _status;
    private StoryLocation? _lastLocation;

    public StorySession(StoryProgram program, StoryRunRequest request)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.EntrySegment);
        if (request.MaxExecutedSteps <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request.MaxExecutedSteps));
        }

        _program = program;
        _segmentId = request.EntrySegment;
        _maxExecutedSteps = request.MaxExecutedSteps;
        _frames = [new StoryCursorFrame(StoryCursorFrameKind.Segment, 0)];
        _status = StoryCursorStatus.Ready;
    }

    private StorySession(
        StoryProgram program,
        string segmentId,
        bool segmentEntered,
        List<StoryCursorFrame> frames,
        int executedSteps,
        int maxExecutedSteps,
        StoryCursorStatus status,
        StoryLocation? lastLocation)
    {
        _program = program;
        _segmentId = segmentId;
        _segmentEntered = segmentEntered;
        _frames = frames;
        _executedSteps = executedSteps;
        _maxExecutedSteps = maxExecutedSteps;
        _status = status;
        _lastLocation = lastLocation;
    }

    public StoryCursorStatus Status => _status;
    public string SegmentId => _segmentId;
    public int ExecutedSteps => _executedSteps;
    public StoryLocation? LastLocation => _lastLocation;

    public StoryAdvanceResult CurrentState => BuildAdvanceResult();

    public static StorySession Restore(StoryProgram program, StoryCursorSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Version != StoryCursorSnapshot.CurrentVersion)
        {
            throw new StoryExecutionException(
                $"Unsupported story cursor snapshot version {snapshot.Version}, expected {StoryCursorSnapshot.CurrentVersion}.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(snapshot.SegmentId);
        if (snapshot.MaxExecutedSteps <= 0 || snapshot.ExecutedSteps < 0 || !Enum.IsDefined(snapshot.Status))
        {
            throw new StoryExecutionException("Story cursor snapshot contains invalid counters or status.");
        }

        if (snapshot.Frames is null)
        {
            throw new StoryExecutionException("Story cursor snapshot frames cannot be null.");
        }

        var frames = snapshot.Frames.ToList();
        var session = new StorySession(
            program,
            snapshot.SegmentId,
            snapshot.SegmentEntered,
            frames,
            snapshot.ExecutedSteps,
            snapshot.MaxExecutedSteps,
            snapshot.Status,
            snapshot.LastLocation);

        if (snapshot.Status is StoryCursorStatus.Ready or StoryCursorStatus.AwaitingDialogue or StoryCursorStatus.AwaitingChoice or StoryCursorStatus.AwaitingInteraction)
        {
            if (frames.Count == 0)
            {
                throw new StoryExecutionException("Active story cursor snapshot must contain at least one frame.");
            }

            session.ValidateActiveCursor(snapshot.Status);
        }

        return session;
    }

    public StoryCursorSnapshot CaptureSnapshot() =>
        new(
            StoryCursorSnapshot.CurrentVersion,
            _segmentId,
            _segmentEntered,
            _frames.ToArray(),
            _executedSteps,
            _maxExecutedSteps,
            _status,
            _lastLocation);

    public StoryRunResult ToRunResult()
    {
        var completion = _status switch
        {
            StoryCursorStatus.Completed => StoryRunCompletion.Completed,
            StoryCursorStatus.JumpedToMissingSegment => StoryRunCompletion.JumpedToMissingSegment,
            StoryCursorStatus.StepBudgetExceeded => StoryRunCompletion.StepBudgetExceeded,
            _ => throw new InvalidOperationException($"Story session has not finished (status: {_status})."),
        };

        return new StoryRunResult(completion, _segmentId, _lastLocation, _executedSteps);
    }

    public async ValueTask<StoryAdvanceResult> AdvanceAsync(
        IStoryHost host,
        IStoryObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);

        if (_status != StoryCursorStatus.Ready)
        {
            return CurrentState;
        }

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_program.Segments.TryGetValue(_segmentId, out var segment))
            {
                _status = StoryCursorStatus.JumpedToMissingSegment;
                return CurrentState;
            }

            if (!_segmentEntered)
            {
                await NotifyAsync(observer, new SegmentEnteredEvent(segment.Id), cancellationToken);
                _segmentEntered = true;
            }

            while (_frames.Count > 0 && _frames[^1].StepIndex >= ResolveFrameSteps(_frames.Count - 1).Count)
            {
                PopFrameAndAdvanceParent();
            }

            if (_frames.Count == 0)
            {
                await NotifyAsync(observer, new SegmentExitedEvent(segment.Id, ExitedByJump: false), cancellationToken);
                _status = StoryCursorStatus.Completed;
                return CurrentState;
            }

            var currentSteps = ResolveFrameSteps(_frames.Count - 1);
            var step = currentSteps[_frames[^1].StepIndex];
            _lastLocation = step.Location;
            if (_executedSteps >= _maxExecutedSteps)
            {
                _status = StoryCursorStatus.StepBudgetExceeded;
                return CurrentState;
            }

            _executedSteps += 1;

            try
            {
                switch (step)
                {
                    case DialogueStep:
                        _status = StoryCursorStatus.AwaitingDialogue;
                        return CurrentState;

                    case ChoiceStep:
                        _status = StoryCursorStatus.AwaitingChoice;
                        return CurrentState;

                    case InteractionStep:
                        _status = StoryCursorStatus.AwaitingInteraction;
                        return CurrentState;

                    case JumpStep jump:
                        await NotifyAsync(observer, new JumpedEvent(jump.Target, jump.Location), cancellationToken);
                        await NotifyAsync(observer, new SegmentExitedEvent(segment.Id, ExitedByJump: true), cancellationToken);
                        TransitionToSegment(jump.Target);
                        break;

                    case CommandStep command:
                    {
                        var arguments = await StoryExpressionEvaluator.EvaluateArgumentsAsync(
                            command.Arguments,
                            host,
                            cancellationToken);
                        var value = new StoryCommand(command.Name, arguments, command.Location);
                        var result = await host.ExecuteCommandAsync(value, cancellationToken);
                        await NotifyAsync(observer, new CommandCompletedEvent(value), cancellationToken);
                        if (result.JumpTarget is not null)
                        {
                            await NotifyAsync(observer, new JumpedEvent(result.JumpTarget, command.Location), cancellationToken);
                            await NotifyAsync(observer, new SegmentExitedEvent(segment.Id, ExitedByJump: true), cancellationToken);
                            TransitionToSegment(result.JumpTarget);
                        }
                        else
                        {
                            AdvanceTopFrameStepIndex();
                        }

                        break;
                    }

                    case BranchStep branch:
                    {
                        var matched = false;
                        for (var index = 0; index < branch.Cases.Count; index += 1)
                        {
                            var branchCase = branch.Cases[index];
                            if ((await StoryExpressionEvaluator.EvaluateAsync(
                                branchCase.Condition,
                                host,
                                cancellationToken)).RequireBoolean("Branch condition"))
                            {
                                _frames.Add(new StoryCursorFrame(
                                    StoryCursorFrameKind.BranchCase,
                                    0,
                                    OptionOrCaseIndex: index));
                                matched = true;
                                break;
                            }
                        }

                        if (!matched)
                        {
                            if (branch.Fallback is not null)
                            {
                                _frames.Add(new StoryCursorFrame(StoryCursorFrameKind.BranchFallback, 0));
                            }
                            else
                            {
                                AdvanceTopFrameStepIndex();
                            }
                        }

                        break;
                    }

                    default:
                        throw new StoryExecutionException($"Unsupported step type '{step.GetType().Name}'.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (StoryExecutionException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new StoryExecutionException(
                    $"Story execution failed at {step.Location.SourceId}{step.Location.JsonPointer}.",
                    exception);
            }
        }
    }

    public void ContinueDialogue()
    {
        EnsureStatus(StoryCursorStatus.AwaitingDialogue);
        AdvanceTopFrameStepIndex();
        _status = StoryCursorStatus.Ready;
    }

    public async ValueTask ContinueDialogueAsync(
        IStoryObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        EnsureStatus(StoryCursorStatus.AwaitingDialogue);
        var dialogue = ToDialogue((DialogueStep)GetCurrentStep());
        AdvanceTopFrameStepIndex();
        _status = StoryCursorStatus.Ready;
        await NotifyAsync(observer, new DialoguePresentedEvent(dialogue), cancellationToken);
    }

    public void SubmitChoice(int selectedIndex)
    {
        var choice = GetAwaitingChoiceStep();
        if (selectedIndex < 0 || selectedIndex >= choice.Options.Count)
        {
            throw new StoryExecutionException(
                $"Choice index {selectedIndex} is out of range for {choice.Options.Count} options.");
        }

        _frames.Add(new StoryCursorFrame(
            StoryCursorFrameKind.ChoiceOption,
            0,
            OptionOrCaseIndex: selectedIndex));
        _status = StoryCursorStatus.Ready;
    }

    public async ValueTask SubmitChoiceAsync(
        int selectedIndex,
        IStoryObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        var choiceStep = GetAwaitingChoiceStep();
        if (selectedIndex < 0 || selectedIndex >= choiceStep.Options.Count)
        {
            throw new StoryExecutionException(
                $"Choice index {selectedIndex} is out of range for {choiceStep.Options.Count} options.");
        }

        var choiceModel = ToChoice(choiceStep);
        _frames.Add(new StoryCursorFrame(
            StoryCursorFrameKind.ChoiceOption,
            0,
            OptionOrCaseIndex: selectedIndex));
        _status = StoryCursorStatus.Ready;
        await NotifyAsync(observer, new ChoiceSelectedEvent(choiceModel, selectedIndex), cancellationToken);
    }

    public void SubmitInteractionResult(StoryInteractionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var interaction = GetAwaitingInteractionStep();
        if (interaction.Outcomes.Count == 0)
        {
            AdvanceTopFrameStepIndex();
            _status = StoryCursorStatus.Ready;
            return;
        }

        if (!interaction.Outcomes.ContainsKey(result.Outcome))
        {
            throw new StoryExecutionException(
                $"Interaction '{interaction.Kind}' returned undefined outcome '{result.Outcome}'.");
        }

        _frames.Add(new StoryCursorFrame(
            StoryCursorFrameKind.InteractionOutcome,
            0,
            OutcomeKey: result.Outcome));
        _status = StoryCursorStatus.Ready;
    }

    public async ValueTask SubmitInteractionResultAsync(
        StoryInteractionResult result,
        IStoryObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        var interaction = GetAwaitingInteractionStep();
        var interactionModel = ToInteraction(interaction);
        if (interaction.Outcomes.Count == 0)
        {
            AdvanceTopFrameStepIndex();
            _status = StoryCursorStatus.Ready;
            await NotifyAsync(observer, new InteractionCompletedEvent(interactionModel, result.Outcome), cancellationToken);
            return;
        }

        if (!interaction.Outcomes.ContainsKey(result.Outcome))
        {
            throw new StoryExecutionException(
                $"Interaction '{interaction.Kind}' returned undefined outcome '{result.Outcome}'.");
        }

        _frames.Add(new StoryCursorFrame(
            StoryCursorFrameKind.InteractionOutcome,
            0,
            OutcomeKey: result.Outcome));
        _status = StoryCursorStatus.Ready;
        await NotifyAsync(observer, new InteractionCompletedEvent(interactionModel, result.Outcome), cancellationToken);
    }

    private StoryAdvanceResult BuildAdvanceResult() => _status switch
    {
        StoryCursorStatus.AwaitingDialogue => new StoryAdvanceResult(
            _status,
            _segmentId,
            _lastLocation,
            _executedSteps,
            Dialogue: ToDialogue((DialogueStep)GetCurrentStep())),
        StoryCursorStatus.AwaitingChoice => new StoryAdvanceResult(
            _status,
            _segmentId,
            _lastLocation,
            _executedSteps,
            Choice: ToChoice((ChoiceStep)GetCurrentStep())),
        StoryCursorStatus.AwaitingInteraction => new StoryAdvanceResult(
            _status,
            _segmentId,
            _lastLocation,
            _executedSteps,
            Interaction: ToInteraction((InteractionStep)GetCurrentStep())),
        _ => new StoryAdvanceResult(_status, _segmentId, _lastLocation, _executedSteps),
    };

    private void ValidateActiveCursor(StoryCursorStatus status)
    {
        var leafSteps = ResolveFrameSteps(_frames.Count - 1);
        var leafStepIndex = _frames[^1].StepIndex;
        if (leafStepIndex < 0 || leafStepIndex > leafSteps.Count)
        {
            throw new StoryExecutionException("Story cursor frame step index is out of range.");
        }

        if (status == StoryCursorStatus.Ready)
        {
            return;
        }

        if (leafStepIndex >= leafSteps.Count)
        {
            throw new StoryExecutionException("Awaiting story cursor points past the end of its step block.");
        }

        var step = leafSteps[leafStepIndex];
        var validStep = status switch
        {
            StoryCursorStatus.AwaitingDialogue => step is DialogueStep,
            StoryCursorStatus.AwaitingChoice => step is ChoiceStep,
            StoryCursorStatus.AwaitingInteraction => step is InteractionStep,
            _ => false,
        };
        if (!validStep)
        {
            throw new StoryExecutionException(
                $"Story cursor status '{status}' does not match step kind '{step.GetType().Name}'.");
        }
    }

    private IReadOnlyList<StoryStep> ResolveFrameSteps(int frameDepth)
    {
        if (!_program.Segments.TryGetValue(_segmentId, out var segment))
        {
            throw new StoryExecutionException($"Story segment '{_segmentId}' does not exist in program.");
        }

        if (_frames[0].Kind != StoryCursorFrameKind.Segment || _frames[0].StepIndex < 0)
        {
            throw new StoryExecutionException("Root story cursor frame must target a segment.");
        }

        IReadOnlyList<StoryStep> steps = segment.Steps;
        for (var depth = 1; depth <= frameDepth; depth += 1)
        {
            var parentIndex = _frames[depth - 1].StepIndex;
            if (parentIndex < 0 || parentIndex >= steps.Count)
            {
                throw new StoryExecutionException("Parent story cursor frame step index is out of range.");
            }

            var parentStep = steps[parentIndex];
            var frame = _frames[depth];
            if (frame.StepIndex < 0)
            {
                throw new StoryExecutionException("Child story cursor frame step index cannot be negative.");
            }

            steps = frame.Kind switch
            {
                StoryCursorFrameKind.ChoiceOption when parentStep is ChoiceStep choice &&
                    frame.OptionOrCaseIndex >= 0 && frame.OptionOrCaseIndex < choice.Options.Count =>
                    choice.Options[frame.OptionOrCaseIndex].Steps,

                StoryCursorFrameKind.BranchCase when parentStep is BranchStep branch &&
                    frame.OptionOrCaseIndex >= 0 && frame.OptionOrCaseIndex < branch.Cases.Count =>
                    branch.Cases[frame.OptionOrCaseIndex].Steps,

                StoryCursorFrameKind.BranchFallback when parentStep is BranchStep { Fallback: not null } branch =>
                    branch.Fallback,

                StoryCursorFrameKind.InteractionOutcome when parentStep is InteractionStep interaction &&
                    frame.OutcomeKey is not null &&
                    interaction.Outcomes.TryGetValue(frame.OutcomeKey, out var outcomeSteps) =>
                    outcomeSteps,

                _ => throw new StoryExecutionException(
                    $"Story cursor frame '{frame.Kind}' cannot step into '{parentStep.GetType().Name}'."),
            };
        }

        return steps;
    }

    private StoryStep GetCurrentStep()
    {
        var steps = ResolveFrameSteps(_frames.Count - 1);
        return steps[_frames[^1].StepIndex];
    }

    private ChoiceStep GetAwaitingChoiceStep()
    {
        EnsureStatus(StoryCursorStatus.AwaitingChoice);
        return (ChoiceStep)GetCurrentStep();
    }

    private InteractionStep GetAwaitingInteractionStep()
    {
        EnsureStatus(StoryCursorStatus.AwaitingInteraction);
        return (InteractionStep)GetCurrentStep();
    }

    private void EnsureStatus(StoryCursorStatus expected)
    {
        if (_status != expected)
        {
            throw new InvalidOperationException(
                $"Expected story session status '{expected}', but was '{_status}'.");
        }
    }

    private void TransitionToSegment(string nextSegmentId)
    {
        _segmentId = nextSegmentId;
        _segmentEntered = false;
        _frames.Clear();
        _frames.Add(new StoryCursorFrame(StoryCursorFrameKind.Segment, 0));
    }

    private void AdvanceTopFrameStepIndex() =>
        _frames[^1] = _frames[^1] with { StepIndex = _frames[^1].StepIndex + 1 };

    private void PopFrameAndAdvanceParent()
    {
        _frames.RemoveAt(_frames.Count - 1);
        if (_frames.Count > 0)
        {
            AdvanceTopFrameStepIndex();
        }
    }

    private static StoryDialogue ToDialogue(DialogueStep step) =>
        new(step.Speaker, step.Text, step.Location);

    private static StoryChoice ToChoice(ChoiceStep step) =>
        new(step.Speaker, step.Text, step.Options.Select(static option => option.Text).ToArray(), step.Location);

    private static StoryInteraction ToInteraction(InteractionStep step) =>
        new(step.Kind, step.Properties, step.Outcomes.Keys.ToArray(), step.Location);

    private static ValueTask NotifyAsync(
        IStoryObserver? observer,
        StoryExecutionEvent storyEvent,
        CancellationToken cancellationToken) =>
        observer is null ? ValueTask.CompletedTask : observer.OnEventAsync(storyEvent, cancellationToken);
}
