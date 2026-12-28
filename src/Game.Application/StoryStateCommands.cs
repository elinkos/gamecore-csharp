using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryStateCommands
{
    private const string AchievementResourceGroup = "nick";
    private const string AchievementResourcePrefix = AchievementResourceGroup + ".";
    private readonly GameSession _session;
    private readonly IRpgStoryHost _host;

    public StoryStateCommands(GameSession session, IRpgStoryHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        _session = session;
        _host = host;
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;

    [StoryCommand("item")]
    private ValueTask ExecuteItemAsync(string itemId, int quantity = 1)
    {
        _session.InventoryService.AddItem(itemId, quantity);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("cost_item")]
    private ValueTask ExecuteCostItemAsync(string itemId, int quantity = 1)
    {
        _session.InventoryService.RemoveItem(itemId, quantity);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("get_money")]
    private ValueTask ExecuteGetMoneyAsync(int amount) => ExecuteChangeSilverAsync(amount);

    [StoryCommand("cost_money")]
    private ValueTask ExecuteCostMoneyAsync(int amount) => ExecuteChangeSilverAsync(-amount);

    private ValueTask ExecuteChangeSilverAsync(int delta)
    {
        State.Currency.ChangeSilver(delta);
        _session.Events.Publish(new CurrencyChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("yuanbao")]
    private ValueTask ExecuteChangeGoldAsync(int amount)
    {
        State.Currency.ChangeGold(amount);
        _session.Events.Publish(new CurrencyChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("cost_day")]
    private ValueTask ExecuteCostDayAsync(int days)
    {
        State.Clock.AdvanceDays(days);
        _session.Events.Publish(new ClockChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("set_round")]
    private ValueTask ExecuteSetRoundAsync(int round)
    {
        State.Adventure.SetRound(round);
        _session.Events.Publish(new AdventureStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("set_game_mode")]
    private ValueTask ExecuteSetGameModeAsync(string mode)
    {
        State.Adventure.SetDifficulty(ParseGameDifficulty(mode));
        _session.Events.Publish(new AdventureStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("life_origin")]
    private ValueTask ExecuteLifeOriginAsync(string slot, string id)
    {
        var normalizedSlot = LifeOriginState.NormalizeSlot(slot);
        var previousId = State.LifeOrigin.GetChoice(normalizedSlot);
        State.LifeOrigin.SetEntry(normalizedSlot, id);
        ProjectLifeOriginStoryVariables(normalizedSlot, previousId, id);
        _session.Events.Publish(new LifeOriginChangedEvent());
        _session.Events.Publish(new StoryStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("log")]
    private ValueTask ExecuteLogAsync(string text)
    {
        State.Journal.Append(State.Clock, text);
        _session.Events.Publish(new JournalChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("quest_accept", "accept_quest")]
    private ValueTask ExecuteAcceptQuestAsync(string questId, string fromNpcId = "")
    {
        if (!_session.QuestService.AcceptQuest(questId, string.IsNullOrWhiteSpace(fromNpcId) ? null : fromNpcId))
        {
            ContentRepository.GetQuest(questId);
        }

        return ValueTask.CompletedTask;
    }

    [StoryCommand("quest_advance", "advance_quest")]
    private ValueTask ExecuteAdvanceQuestAsync(string questId, string objectiveId, int amount = 1)
    {
        ContentRepository.GetQuest(questId);
        _session.QuestService.AdvanceQuest(questId, objectiveId, amount);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("quest_complete", "complete_quest")]
    private ValueTask ExecuteCompleteQuestAsync(string questId)
    {
        if (!_session.QuestService.CompleteQuest(questId))
        {
            ContentRepository.GetQuest(questId);
        }

        return ValueTask.CompletedTask;
    }

    [StoryCommand("complete_beat", "complete_story_beat")]
    private async ValueTask ExecuteCompleteStoryBeatAsync(
        string beatId,
        CancellationToken cancellationToken)
    {
        var beat = ContentRepository.GetStoryBeat(beatId);
        var completedFlag = StoryBeatStateKeys.CompletedFlag(beat.Id);
        if (HasTrueStoryFlag(completedFlag))
        {
            return;
        }

        foreach (var prerequisiteBeatId in beat.PrerequisiteBeatIds)
        {
            if (!HasTrueStoryFlag(StoryBeatStateKeys.CompletedFlag(prerequisiteBeatId)))
            {
                throw new InvalidOperationException(
                    $"Story beat '{beat.Id}' requires completed prerequisite beat '{prerequisiteBeatId}'.");
            }
        }

        if (beat.Quest is { } quest)
        {
            ExecuteBeatQuest(beat, quest);
        }

        foreach (var flag in beat.SetFlags)
        {
            State.Story.SetVariable(flag, ExprValue.FromBoolean(true));
        }

        State.Story.SetVariable(completedFlag, ExprValue.FromBoolean(true));
        _session.Events.Publish(new StoryStateChangedEvent());

        if (!string.IsNullOrWhiteSpace(beat.Log))
        {
            State.Journal.Append(State.Clock, beat.Log);
            _session.Events.Publish(new JournalChangedEvent());
        }

        if (!string.IsNullOrWhiteSpace(beat.Suggest))
        {
            await ExecuteBeatSuggestionAsync(beat.Suggest, cancellationToken);
        }
    }

    [StoryCommand("set_flag")]
    private ValueTask ExecuteSetStoryBooleanAsync(string variableName)
    {
        State.Story.SetVariable(variableName, ExprValue.FromBoolean(true));
        _session.Events.Publish(new StoryStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("set_time_key")]
    private ValueTask ExecuteSetTimeKeyAsync(string key, int limitDays, string targetStoryId = "")
    {
        if (!string.IsNullOrWhiteSpace(targetStoryId))
        {
            ContentRepository.GetStorySegment(targetStoryId);
        }

        State.Story.SetTimeKey(key, State.Clock, limitDays, targetStoryId);
        _session.Events.Publish(new StoryStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("clear_flag")]
    private ValueTask ExecuteClearFlagAsync(string variableName)
    {
        if (State.Story.RemoveVariable(variableName))
        {
            _session.Events.Publish(new StoryStateChangedEvent());
        }

        return ValueTask.CompletedTask;
    }

    [StoryCommand("world_trigger")]
    private ValueTask ExecuteWorldTriggerAsync(string mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);

        switch (mode.Trim())
        {
            case "on":
                _session.WorldTriggerService.Unblock();
                break;
            case "off":
                _session.WorldTriggerService.Block();
                break;
            default:
                throw new InvalidOperationException($"Unsupported world_trigger mode '{mode}'.");
        }

        return ValueTask.CompletedTask;
    }

    [StoryCommand("daode")]
    private ValueTask ExecuteChangeDaodeAsync(int delta)
    {
        State.Adventure.ChangeMorality(delta);
        _session.Events.Publish(new AdventureStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("clear_time_key")]
    private ValueTask ExecuteClearTimeKeyAsync(string key)
    {
        if (State.Story.RemoveTimeKey(key))
        {
            _session.Events.Publish(new StoryStateChangedEvent());
        }

        return ValueTask.CompletedTask;
    }

    [StoryCommand("haogan")]
    private ValueTask ExecuteChangeHaoganAsync(params ExprValue[] args)
    {
        var (targetId, delta) = BindFavorabilityCommandArgs(args);
        State.Adventure.ChangeFavorability(targetId, delta);
        _session.Events.Publish(new AdventureStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("rank")]
    private ValueTask IgnoreRankAsync(params ExprValue[] _) => ValueTask.CompletedTask;

    [StoryCommand("touch")]
    private ValueTask IgnoreTouchAsync(params ExprValue[] _) => ValueTask.CompletedTask;

    [StoryCommand("menpai")]
    private ValueTask ExecuteSetMenpaiAsync(string value)
    {
        State.Adventure.SetSect(value);
        _session.Events.Publish(new AdventureStateChangedEvent());
        return ValueTask.CompletedTask;
    }

    [StoryCommand("nick")]
    private ValueTask ExecuteUnlockAchievementAsync(string rawAchievementId)
    {
        var resourceId = ResolveAchievementResourceId(rawAchievementId);
        var achievement = ContentRepository.GetResource(resourceId);
        if (!string.Equals(achievement.Group, AchievementResourceGroup, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Command 'nick' references non-achievement resource '{resourceId}'.");
        }

        _session.ProfileService.UnlockAchievement(rawAchievementId);
        return ValueTask.CompletedTask;
    }

    private void ExecuteBeatQuest(StoryBeatDefinition beat, StoryBeatQuestDefinition quest)
    {
        var questDefinition = ContentRepository.GetQuest(quest.QuestId);
        if (quest.Accept)
        {
            _session.QuestService.AcceptQuest(
                quest.QuestId,
                string.IsNullOrWhiteSpace(quest.GiverNpcId) ? null : quest.GiverNpcId);
        }

        foreach (var advance in quest.Advances)
        {
            _session.QuestService.AdvanceQuest(quest.QuestId, advance.ObjectiveId, advance.Amount);
        }

        if (!quest.Complete)
        {
            return;
        }

        if (!_session.QuestService.CompleteQuest(quest.QuestId) &&
            !State.Quests.CompletedQuestIds.Contains(quest.QuestId))
        {
            throw new InvalidOperationException(
                $"Story beat '{beat.Id}' could not complete quest '{questDefinition.Id}'.");
        }
    }

    private async ValueTask ExecuteBeatSuggestionAsync(
        string text,
        CancellationToken cancellationToken)
    {
        try
        {
            await _host.ExecuteCommandAsync(
                "suggest",
                [ExprValue.FromString(text)],
                cancellationToken);
        }
        catch (InvalidOperationException) when (_host is NullRpgStoryHost)
        {
            _session.Events.Publish(new ToastRequestedEvent(text));
        }
    }

    private bool HasTrueStoryFlag(string flagName) =>
        State.Story.TryGetVariable(flagName, out var value) &&
        value.Kind == ExprValueKind.Boolean &&
        value.Boolean;

    private void ProjectLifeOriginStoryVariables(string slot, string? previousId, string id)
    {
        var variablePrefix = $"人生_{slot}";
        if (!string.Equals(slot, LifeOriginState.TraitSlot, StringComparison.Ordinal) &&
            !string.Equals(slot, LifeOriginState.HistorySlot, StringComparison.Ordinal))
        {
            State.Story.SetVariable(variablePrefix, ExprValue.FromString(id));
        }

        if (!string.IsNullOrWhiteSpace(previousId) &&
            !string.Equals(previousId, id, StringComparison.Ordinal))
        {
            State.Story.RemoveVariable($"{variablePrefix}_{previousId}");
        }

        State.Story.SetVariable($"{variablePrefix}_{id}", ExprValue.FromBoolean(true));
    }

    private static (string TargetId, int Delta) BindFavorabilityCommandArgs(IReadOnlyList<ExprValue> args)
    {
        return args.Count switch
        {
            1 => (
                AdventureState.DefaultFavorabilityTargetId,
                args[0].AsInt32("Invocation 'haogan' argument 'delta'")),
            2 => (
                args[0].AsString("Invocation 'haogan' argument 'targetId'"),
                args[1].AsInt32("Invocation 'haogan' argument 'delta'")),
            _ => throw new InvalidOperationException("Invocation 'haogan' requires either 'delta' or 'targetId, delta'."),
        };
    }

    private static GameDifficulty ParseGameDifficulty(string mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);

        return mode.Trim() switch
        {
            "normal" => GameDifficulty.Normal,
            "hard" => GameDifficulty.Hard,
            "crazy" => GameDifficulty.Crazy,
            _ => throw new InvalidOperationException($"Unsupported game mode '{mode}'."),
        };
    }

    private static string ResolveAchievementResourceId(string achievementId) =>
        AchievementResourcePrefix + achievementId;

    internal void RegisterCommands(StoryCommandBinder binder)
    {
        var owner = typeof(StoryStateCommands).FullName!;
        binder
            .RegisterStringOptionalInt32Command(["item"], owner, nameof(ExecuteItemAsync), "itemId", "quantity", 1, ExecuteItemAsync)
            .RegisterStringOptionalInt32Command(["cost_item"], owner, nameof(ExecuteCostItemAsync), "itemId", "quantity", 1, ExecuteCostItemAsync)
            .RegisterInt32Command(["get_money"], owner, nameof(ExecuteGetMoneyAsync), "amount", ExecuteGetMoneyAsync)
            .RegisterInt32Command(["cost_money"], owner, nameof(ExecuteCostMoneyAsync), "amount", ExecuteCostMoneyAsync)
            .RegisterInt32Command(["yuanbao"], owner, nameof(ExecuteChangeGoldAsync), "amount", ExecuteChangeGoldAsync)
            .RegisterInt32Command(["cost_day"], owner, nameof(ExecuteCostDayAsync), "days", ExecuteCostDayAsync)
            .RegisterInt32Command(["set_round"], owner, nameof(ExecuteSetRoundAsync), "round", ExecuteSetRoundAsync)
            .RegisterStringCommand(["set_game_mode"], owner, nameof(ExecuteSetGameModeAsync), "mode", ExecuteSetGameModeAsync)
            .RegisterStringStringCommand(["life_origin"], owner, nameof(ExecuteLifeOriginAsync), "slot", "id", ExecuteLifeOriginAsync)
            .RegisterStringCommand(["log"], owner, nameof(ExecuteLogAsync), "text", ExecuteLogAsync)
            .Register(
                ["quest_accept", "accept_quest"],
                owner,
                nameof(ExecuteAcceptQuestAsync),
                [
                    StoryInvocationParameterDescriptor.Required("questId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.OptionalValue("fromNpcId", StoryInvocationParameterType.String),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var questId = reader.NextString("questId");
                    var fromNpcId = reader.NextOptionalString("fromNpcId", "");
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteAcceptQuestAsync(questId, fromNpcId));
                })
            .Register(
                ["quest_advance", "advance_quest"],
                owner,
                nameof(ExecuteAdvanceQuestAsync),
                [
                    StoryInvocationParameterDescriptor.Required("questId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("objectiveId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.OptionalValue("amount", StoryInvocationParameterType.Int32),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var questId = reader.NextString("questId");
                    var objectiveId = reader.NextString("objectiveId");
                    var amount = reader.NextOptionalInt32("amount", 1);
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteAdvanceQuestAsync(questId, objectiveId, amount));
                })
            .RegisterStringCommand(["quest_complete", "complete_quest"], owner, nameof(ExecuteCompleteQuestAsync), "questId", ExecuteCompleteQuestAsync)
            .Register(
                ["complete_beat", "complete_story_beat"],
                owner,
                nameof(ExecuteCompleteStoryBeatAsync),
                [StoryInvocationParameterDescriptor.Required("beatId", StoryInvocationParameterType.String)],
                (name, args, cancellationToken) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var beatId = reader.NextString("beatId");
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteCompleteStoryBeatAsync(beatId, cancellationToken));
                })
            .RegisterStringCommand(["set_flag"], owner, nameof(ExecuteSetStoryBooleanAsync), "variableName", ExecuteSetStoryBooleanAsync)
            .Register(
                "set_time_key",
                owner,
                nameof(ExecuteSetTimeKeyAsync),
                [
                    StoryInvocationParameterDescriptor.Required("key", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("limitDays", StoryInvocationParameterType.Int32),
                    StoryInvocationParameterDescriptor.OptionalValue("targetStoryId", StoryInvocationParameterType.String),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var key = reader.NextString("key");
                    var limitDays = reader.NextInt32("limitDays");
                    var targetStoryId = reader.NextOptionalString("targetStoryId", "");
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteSetTimeKeyAsync(key, limitDays, targetStoryId));
                })
            .RegisterStringCommand(["clear_flag"], owner, nameof(ExecuteClearFlagAsync), "variableName", ExecuteClearFlagAsync)
            .RegisterStringCommand(["world_trigger"], owner, nameof(ExecuteWorldTriggerAsync), "mode", ExecuteWorldTriggerAsync)
            .RegisterInt32Command(["daode"], owner, nameof(ExecuteChangeDaodeAsync), "delta", ExecuteChangeDaodeAsync)
            .RegisterStringCommand(["clear_time_key"], owner, nameof(ExecuteClearTimeKeyAsync), "key", ExecuteClearTimeKeyAsync)
            .RegisterVariadicUnit(["haogan"], owner, nameof(ExecuteChangeHaoganAsync), "args", ExecuteChangeHaoganAsync)
            .RegisterVariadicUnit(["rank"], owner, nameof(IgnoreRankAsync), "_", IgnoreRankAsync)
            .RegisterVariadicUnit(["touch"], owner, nameof(IgnoreTouchAsync), "_", IgnoreTouchAsync)
            .RegisterStringCommand(["menpai"], owner, nameof(ExecuteSetMenpaiAsync), "value", ExecuteSetMenpaiAsync)
            .RegisterStringCommand(["nick"], owner, nameof(ExecuteUnlockAchievementAsync), "rawAchievementId", ExecuteUnlockAchievementAsync);
    }
}
