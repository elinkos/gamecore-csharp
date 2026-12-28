using Game.Core.Story;
using Game.Foundation.Abstractions;
using Game.Application.Composition;
using StoryDsl;

namespace Game.Application;

public sealed class StoryService
{
    private readonly GameSession _session;
    private readonly StoryRunner _runner = new();
    private readonly ApplicationStoryHost _runtimeHost;
    private readonly StoryTextInterpolator _textInterpolator;
    private readonly CompletionObserver _completionObserver;
    private readonly StoryModuleContext _context;
    private IStoryContent StoryContent => _context.Content;

    public StoryService(GameSession session, IRpgStoryHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        _session = session;
        _context = session.StoryContext;
        Host = host;
        ConditionEvaluator = new StoryConditionEvaluator(session, host);
        CommandDispatcher = new StoryCommandDispatcher(session, host);
        CommandLine = new StoryCommandLineService(CommandDispatcher);
        _textInterpolator = new StoryTextInterpolator(session);
        _completionObserver = new CompletionObserver(session);
        _runtimeHost = new ApplicationStoryHost(
            new StoryBattleContract(
                session.BattleEncounterService,
                session.BattleEncounterResultProjectionService),
            host,
            ConditionEvaluator,
            CommandDispatcher,
            _textInterpolator);
    }

    public IRpgStoryHost Host { get; }
    public StoryConditionEvaluator ConditionEvaluator { get; }
    public StoryCommandDispatcher CommandDispatcher { get; }
    public StoryCommandLineService CommandLine { get; }

    internal IStoryHost RuntimeHost => _runtimeHost;
    internal IStoryObserver CompletionObserverInstance => _completionObserver;

    internal string InterpolateText(string text) => _textInterpolator.Interpolate(text);

    internal StorySession StartSession(string storyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storyId);
        var entry = StoryContent.GetStorySegment(storyId);
        return new StorySession(entry.Program, new StoryRunRequest(entry.Segment.Id));
    }

    internal StorySession RestoreSession(string storyId, StoryCursorSnapshot snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storyId);
        ArgumentNullException.ThrowIfNull(snapshot);
        var entry = StoryContent.GetStorySegment(storyId);
        return StorySession.Restore(entry.Program, snapshot);
    }

    public async Task ExecuteAsync(
        string storyId,
        CancellationToken cancellationToken = default) =>
        await ExecuteWithResultAsync(storyId, cancellationToken);

    public async Task<StoryRunResult> ExecuteWithResultAsync(
        string storyId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storyId);
        var entry = StoryContent.GetStorySegment(storyId);
        var result = await _runner.RunAsync(
            entry.Program,
            new StoryRunRequest(entry.Segment.Id),
            _runtimeHost,
            _completionObserver,
            cancellationToken);
        if (result.Completion != StoryRunCompletion.Completed)
        {
            throw new StoryExecutionException(
                $"Story '{storyId}' did not complete successfully: {result.Completion} at " +
                $"{result.FinalLocation?.SourceId}{result.FinalLocation?.JsonPointer}.");
        }
        return result;
    }

    private sealed class CompletionObserver(GameSession session) : IStoryObserver
    {
        public ValueTask OnEventAsync(StoryExecutionEvent storyEvent, CancellationToken cancellationToken)
        {
            if (storyEvent is SegmentExitedEvent exited)
            {
                session.State.Story.MarkCompleted(exited.SegmentId);
                session.State.Story.SetLastStory(exited.SegmentId);
                session.Events.Publish(new StoryStateChangedEvent());
            }
            return ValueTask.CompletedTask;
        }
    }
}
