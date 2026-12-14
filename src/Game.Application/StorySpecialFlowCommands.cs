using Game.Core.Story;

namespace Game.Application;

internal sealed class StorySpecialFlowCommands
{
    private readonly GameSession _session;
    private readonly IRpgStoryHost _host;

    public StorySpecialFlowCommands(GameSession session, IRpgStoryHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        _session = session;
        _host = host;
    }

    [StoryCommand("game")]
    private ValueTask ExecuteGamePlaceholderAsync(params ExprValue[] _)
    {
        _session.Events.Publish(new ToastRequestedEvent("game指令暂未实现"));
        return ValueTask.CompletedTask;
    }

    [StoryCommand("newbie")]
    private ValueTask ExecuteNewbiePlaceholderAsync(params ExprValue[] _)
    {
        _session.Events.Publish(new ToastRequestedEvent("newbie指令暂未实现"));
        return ValueTask.CompletedTask;
    }

    [StoryCommand("xilian")]
    private ValueTask<StoryCommandResult> ExecuteXilianAsync(
        CancellationToken cancellationToken,
        params ExprValue[] _) =>
        _session.EquipmentRefinementService.RunAsync(_host, cancellationToken);

    [StoryCommand("tower")]
    private ValueTask<StoryCommandResult> ExecuteTowerAsync(
        CancellationToken cancellationToken,
        params ExprValue[] _) =>
        _session.SpecialBattleService.RunTowerAsync(_host, cancellationToken);

    [StoryCommand("huashan")]
    private ValueTask<StoryCommandResult> ExecuteHuashanAsync(
        CancellationToken cancellationToken,
        params ExprValue[] _) =>
        _session.SpecialBattleService.RunHuashanAsync(_host, cancellationToken);

    [StoryCommand("trial")]
    private ValueTask<StoryCommandResult> ExecuteTrialAsync(
        CancellationToken cancellationToken,
        params ExprValue[] _) =>
        _session.SpecialBattleService.RunTrialAsync(_host, cancellationToken);

    [StoryCommand("zhenlongqiju")]
    private ValueTask<StoryCommandResult> ExecuteZhenlongqijuAsync(
        CancellationToken cancellationToken,
        params ExprValue[] _) =>
        _session.SpecialBattleService.RunZhenlongqijuAsync(_host, cancellationToken);

    [StoryCommand("arena")]
    private ValueTask<StoryCommandResult> ExecuteArenaAsync(
        string? callbackStoryId = null,
        CancellationToken cancellationToken = default) =>
        _session.SpecialBattleService.RunArenaAsync(_host, callbackStoryId, cancellationToken);

    internal void RegisterCommands(StoryCommandBinder binder)
    {
        var owner = typeof(StorySpecialFlowCommands).FullName!;
        binder
            .RegisterVariadicUnit(["game"], owner, nameof(ExecuteGamePlaceholderAsync), "_", ExecuteGamePlaceholderAsync)
            .RegisterVariadicUnit(["newbie"], owner, nameof(ExecuteNewbiePlaceholderAsync), "_", ExecuteNewbiePlaceholderAsync)
            .RegisterVariadicResultCommand(["xilian"], owner, nameof(ExecuteXilianAsync), "_", ExecuteXilianAsync)
            .RegisterVariadicResultCommand(["tower"], owner, nameof(ExecuteTowerAsync), "_", ExecuteTowerAsync)
            .RegisterVariadicResultCommand(["huashan"], owner, nameof(ExecuteHuashanAsync), "_", ExecuteHuashanAsync)
            .RegisterVariadicResultCommand(["trial"], owner, nameof(ExecuteTrialAsync), "_", ExecuteTrialAsync)
            .RegisterVariadicResultCommand(["zhenlongqiju"], owner, nameof(ExecuteZhenlongqijuAsync), "_", ExecuteZhenlongqijuAsync)
            .Register(
                "arena",
                owner,
                nameof(ExecuteArenaAsync),
                [StoryInvocationParameterDescriptor.OptionalValue("callbackStoryId", StoryInvocationParameterType.String)],
                (name, args, cancellationToken) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var callbackStoryId = reader.NextNullableString("callbackStoryId", null);
                    reader.EnsureConsumed();
                    return ExecuteArenaAsync(callbackStoryId, cancellationToken);
                });
    }
}
