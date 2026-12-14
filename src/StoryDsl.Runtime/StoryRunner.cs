namespace StoryDsl;

public interface IStoryHost
{
    ValueTask PresentDialogueAsync(StoryDialogue dialogue, CancellationToken cancellationToken);
    ValueTask<int> SelectOptionAsync(StoryChoice choice, CancellationToken cancellationToken);
    ValueTask<StoryValue> GetVariableAsync(string name, CancellationToken cancellationToken);
    ValueTask<bool> EvaluatePredicateAsync(string name, IReadOnlyList<StoryValue> arguments, CancellationToken cancellationToken);
    ValueTask<StoryCommandResult> ExecuteCommandAsync(StoryCommand command, CancellationToken cancellationToken);
    ValueTask<StoryInteractionResult> ExecuteInteractionAsync(StoryInteraction interaction, CancellationToken cancellationToken);
}

public interface IStoryObserver
{
    ValueTask OnEventAsync(StoryExecutionEvent storyEvent, CancellationToken cancellationToken);
}

public sealed record StoryRunRequest(string EntrySegment, int MaxExecutedSteps = 100_000);

public enum StoryRunCompletion
{
    Completed,
    JumpedToMissingSegment,
    StepBudgetExceeded,
}

public sealed record StoryRunResult(
    StoryRunCompletion Completion,
    string FinalSegment,
    StoryLocation? FinalLocation,
    int ExecutedSteps);

public readonly record struct StoryCommandResult(string? JumpTarget)
{
    public static StoryCommandResult Continue { get; } = new(null);
    public static StoryCommandResult Jump(string target) => new(target);
}

public sealed record StoryDialogue(string Speaker, string Text, StoryLocation Location);
public sealed record StoryChoice(string Speaker, string Text, IReadOnlyList<string> Options, StoryLocation Location);
public sealed record StoryCommand(string Name, IReadOnlyList<StoryValue> Arguments, StoryLocation Location);
public sealed record StoryInteraction(
    string Kind,
    IReadOnlyDictionary<string, StoryValue> Properties,
    IReadOnlyCollection<string> AvailableOutcomes,
    StoryLocation Location);

public sealed record StoryInteractionResult(
    string Outcome,
    IReadOnlyDictionary<string, StoryValue>? Metadata = null);

public abstract record StoryExecutionEvent(StoryLocation? Location);
public sealed record SegmentEnteredEvent(string SegmentId) : StoryExecutionEvent((StoryLocation?)null);
public sealed record SegmentExitedEvent(string SegmentId, bool ExitedByJump) : StoryExecutionEvent((StoryLocation?)null);
public sealed record DialoguePresentedEvent(StoryDialogue Dialogue) : StoryExecutionEvent(Dialogue.Location);
public sealed record ChoiceSelectedEvent(StoryChoice Choice, int SelectedIndex) : StoryExecutionEvent(Choice.Location);
public sealed record CommandCompletedEvent(StoryCommand Command) : StoryExecutionEvent(Command.Location);
public sealed record InteractionCompletedEvent(StoryInteraction Interaction, string Outcome) : StoryExecutionEvent(Interaction.Location);
public sealed record JumpedEvent(string Target, StoryLocation Source) : StoryExecutionEvent(Source);

public sealed class StoryRunner
{
    public async ValueTask<StoryRunResult> RunAsync(
        StoryProgram program,
        StoryRunRequest request,
        IStoryHost host,
        IStoryObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(host);

        var session = new StorySession(program, request);
        while (true)
        {
            var step = await session.AdvanceAsync(host, observer, cancellationToken);
            if (step.IsFinished)
            {
                return session.ToRunResult();
            }

            try
            {
                switch (step.Status)
                {
                    case StoryCursorStatus.AwaitingDialogue:
                        await host.PresentDialogueAsync(step.Dialogue!, cancellationToken);
                        await session.ContinueDialogueAsync(observer, cancellationToken);
                        break;

                    case StoryCursorStatus.AwaitingChoice:
                        var selectedIndex = await host.SelectOptionAsync(step.Choice!, cancellationToken);
                        await session.SubmitChoiceAsync(selectedIndex, observer, cancellationToken);
                        break;

                    case StoryCursorStatus.AwaitingInteraction:
                        var outcome = await host.ExecuteInteractionAsync(step.Interaction!, cancellationToken);
                        await session.SubmitInteractionResultAsync(outcome, observer, cancellationToken);
                        break;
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
                var location = step.Location ?? session.LastLocation;
                var locationText = location is null
                    ? session.SegmentId
                    : $"{location.SourceId}{location.JsonPointer}";
                throw new StoryExecutionException($"Story execution failed at {locationText}.", exception);
            }
        }
    }
}
