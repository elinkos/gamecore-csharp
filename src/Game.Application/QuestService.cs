using Game.Foundation.Abstractions;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Quest;

namespace Game.Application;

public sealed class QuestService
{
    private readonly GameSession _session;
    private readonly IClock _clock;
    private readonly IDisposable _itemAcquiredSubscription;

    public QuestService(GameSession session, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _clock = clock ?? SystemClock.Instance;
        _itemAcquiredSubscription = _session.Events.Subscribe<ItemAcquiredEvent>(OnItemAcquired);
    }

    private QuestState State => _session.State.Quests;

    private void OnItemAcquired(ItemAcquiredEvent itemAcquired)
    {
        RecordItemCollected(itemAcquired.ItemId, itemAcquired.Quantity);
        _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.Collect), itemAcquired.ItemId, itemAcquired.Quantity);
    }

    public IReadOnlyCollection<QuestDefinition> GetQuests() =>
        _session.ContentRepository.GetQuests()
            .OrderBy(quest => quest.Type)
            .ThenBy(quest => quest.RequiredLevel)
            .ThenBy(quest => quest.Id, StringComparer.Ordinal)
            .ToArray();

    public QuestDefinition? GetQuest(string questId) =>
        _session.ContentRepository.TryGetQuest(questId, out var quest)
            ? quest
            : null;

    public bool AcceptQuest(string questId, string? fromNpcId = null)
    {
        var definition = GetQuest(questId);
        if (definition is null)
        {
            return false;
        }

        if (State.ActiveQuests.ContainsKey(questId))
        {
            return false;
        }

        if (State.CompletedQuestIds.Contains(questId) && !definition.IsRepeatable)
        {
            return false;
        }

        if (!HasCompletedPrerequisites(definition))
        {
            return false;
        }

        State.AcceptQuest(questId, fromNpcId, _clock.UtcNow.DateTime);
        _session.Events.Publish(new ProfileChangedEvent());
        _session.Events.Publish(new ToastRequestedEvent($"接受任务：{definition.Name}"));
        return true;
    }

    public string? AcceptRepeatableQuest(string questId, int seed, string? fromNpcId = null)
    {
        var definition = GetQuest(questId);
        if (definition is null || !definition.IsRepeatable || !HasCompletedPrerequisites(definition))
        {
            return null;
        }

        var sequence = State.CompletedQuestIds.Count(id =>
            string.Equals(id, questId, StringComparison.Ordinal) ||
            id.StartsWith(questId + "#", StringComparison.Ordinal));
        var instanceId = $"{questId}#{sequence + 1:D4}-{seed:X8}";
        var objectiveSnapshots = QuestGenerator.GenerateObjectives(definition, seed);
        State.AcceptQuestInstance(
            questId,
            instanceId,
            fromNpcId,
            seed,
            _session.State.World.Location.CurrentMapId,
            definition.Reward,
            objectiveSnapshots,
            utcNow: _clock.UtcNow.DateTime);
        _session.Events.Publish(new ProfileChangedEvent());
        _session.Events.Publish(new ToastRequestedEvent($"接受任务：{definition.Name}"));
        return instanceId;
    }

    public void AdvanceQuest(string questId, string objectiveId, int amount = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectiveId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        if (!TryGetActiveInstance(questId, out var instance) ||
            instance.Status != QuestStatus.InProgress)
        {
            return;
        }

        instance.AdvanceObjective(objectiveId, amount);
        _session.Events.Publish(new ProfileChangedEvent());
        TryMarkCompleted(questId, instance);
    }

    public void AdvanceObjective(string objectiveType, string targetId, int amount = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectiveType);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);

        foreach (var (questId, instance) in State.ActiveQuests.ToArray())
        {
            if (instance.Status != QuestStatus.InProgress ||
                !_session.ContentRepository.TryGetQuest(instance.QuestId, out var definition))
            {
                continue;
            }

            foreach (var objective in GetObjectives(instance, definition))
            {
                if (MatchesObjective(objective, objectiveType, targetId))
                {
                instance.AdvanceObjective(objective.Id, amount);
                _session.Events.Publish(new ProfileChangedEvent());
            }
            }

            TryMarkCompleted(questId, instance);
        }
    }

    public void RecordItemCollected(string itemId, int amount = 1) =>
        AdvanceObjective(nameof(ObjectiveType.Collect), itemId, amount);

    public void RecordNpcTalked(string npcId) =>
        AdvanceObjective(nameof(ObjectiveType.Talk), npcId);

    public void RecordCrafted(string itemId, int amount = 1) =>
        AdvanceObjective(nameof(ObjectiveType.Craft), itemId, amount);

    public void RecordItemUsed(string itemId, int amount = 1) =>
        AdvanceObjective(nameof(ObjectiveType.UseItem), itemId, amount);

    public bool CompleteQuest(string questId)
    {
        if (!TryGetActiveInstance(questId, out var instance))
        {
            return false;
        }

        var definition = GetQuest(instance.QuestId);
        if (definition is null || !IsReadyToTurnIn(definition, instance))
        {
            return false;
        }

        // 奖励必须是只读预校验：任何无效/缺失/溢出都在创建 deferral 和写入状态前失败。
        ValidateRewardForCommit(definition);
        using var notifications = _session.Events.DeferNotifications();
        GrantReward(definition);
        State.CompleteQuest(instance.InstanceId);
        if (definition.Reward.Gold > 0)
        {
            _session.Events.Publish(new CurrencyChangedEvent());
        }

        _session.Events.Publish(new ProfileChangedEvent());
        _session.Events.Publish(new ToastRequestedEvent($"任务完成：{definition.Name}"));
        notifications.Commit();
        return true;
    }

    public string GetQuestProgress(string questId)
    {
        if (!TryGetActiveInstance(questId, out var instance))
        {
            return "未接受";
        }

        var definition = GetQuest(instance.QuestId);
        if (definition is null)
        {
            return "未知任务";
        }

        var completed = GetObjectives(instance, definition).Count(objective =>
            instance.GetProgress(objective.Id) >= objective.RequiredCount);
        return $"{completed}/{GetObjectives(instance, definition).Count}";
    }

    private bool HasCompletedPrerequisites(QuestDefinition definition)
    {
        foreach (var prerequisiteId in definition.PrerequisiteQuestIds ?? [])
        {
            if (!State.CompletedQuestIds.Contains(prerequisiteId))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryGetActiveInstance(string id, out QuestInstance instance)
    {
        if (State.ActiveQuests.TryGetValue(id, out instance!))
        {
            return true;
        }

        instance = State.ActiveQuests.Values.FirstOrDefault(candidate =>
            string.Equals(candidate.QuestId, id, StringComparison.Ordinal))!;
        return instance is not null;
    }

    private void TryMarkCompleted(string questId, QuestInstance instance)
    {
        if (!_session.ContentRepository.TryGetQuest(instance.QuestId, out var definition) ||
            !IsReadyToTurnIn(definition, instance))
        {
            return;
        }

        instance.Complete();
        _session.Events.Publish(new ToastRequestedEvent($"任务目标完成：{definition.Name}"));
    }

    private static bool IsReadyToTurnIn(QuestDefinition definition, QuestInstance instance) =>
        instance.Status is QuestStatus.Completed ||
        GetObjectives(instance, definition).All(objective => instance.GetProgress(objective.Id) >= objective.RequiredCount);

    private static IReadOnlyCollection<QuestObjectiveDefinition> GetObjectives(
        QuestInstance instance,
        QuestDefinition definition) =>
        instance.ObjectiveSnapshots.Count > 0
            ? instance.ObjectiveSnapshots.Values.ToArray()
            : definition.Objectives;

    private static bool MatchesObjective(
        QuestObjectiveDefinition objective,
        string objectiveType,
        string targetId) =>
        string.Equals(objective.TargetId, targetId, StringComparison.Ordinal) &&
        string.Equals(objective.Type.ToString(), objectiveType, StringComparison.OrdinalIgnoreCase);

    private void ValidateRewardForCommit(QuestDefinition definition)
    {
        var reward = definition.Reward;
        if (reward.Experience < 0)
        {
            throw InvalidReward(definition, "experience must be non-negative");
        }

        if (reward.Gold < 0)
        {
            throw InvalidReward(definition, "gold must be non-negative");
        }

        if (reward.UnlockAchievementId is not null &&
            string.IsNullOrWhiteSpace(reward.UnlockAchievementId))
        {
            throw InvalidReward(definition, "achievement id must not be blank");
        }

        if (reward.TitleId is not null && string.IsNullOrWhiteSpace(reward.TitleId))
        {
            throw InvalidReward(definition, "title id must not be blank");
        }

        var quantitiesByItemId = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var rewardItem in reward.Items ?? [])
        {
            if (string.IsNullOrWhiteSpace(rewardItem.ItemId))
            {
                throw InvalidReward(definition, "contains an item reward with a blank item id");
            }

            if (rewardItem.Quantity <= 0)
            {
                throw InvalidReward(
                    definition,
                    $"item '{rewardItem.ItemId}' quantity must be positive");
            }

            if (!_session.ContentRepository.TryGetItem(rewardItem.ItemId, out var item))
            {
                throw InvalidReward(
                    definition,
                    $"references missing item '{rewardItem.ItemId}'");
            }

            int totalQuantity;
            try
            {
                totalQuantity = checked(
                    quantitiesByItemId.GetValueOrDefault(item.Id) + rewardItem.Quantity);
            }
            catch (OverflowException exception)
            {
                throw InvalidReward(
                    definition,
                    $"item '{item.Id}' cumulative quantity overflows",
                    exception);
            }

            quantitiesByItemId[item.Id] = totalQuantity;
        }

        foreach (var (itemId, totalQuantity) in quantitiesByItemId)
        {
            var existingQuantity = _session.State.Inventory.Entries
                .OfType<StackInventoryEntry>()
                .FirstOrDefault(entry => string.Equals(entry.Definition.Id, itemId, StringComparison.Ordinal))
                ?.Quantity ?? 0;
            if (existingQuantity > int.MaxValue - totalQuantity)
            {
                throw InvalidReward(
                    definition,
                    $"item '{itemId}' would overflow the existing stack quantity");
            }
        }

        if (reward.Experience > 0)
        {
            var leader = _session.State.Party.GetActiveMembers().FirstOrDefault();
            if (leader is not null)
            {
                int resolvedExperience;
                try
                {
                    resolvedExperience = checked(leader.Experience + reward.Experience);
                }
                catch (OverflowException exception)
                {
                    throw InvalidReward(
                        definition,
                        "experience would overflow the party leader total",
                        exception);
                }

                int resolvedLevel;
                try
                {
                    resolvedLevel = CharacterLevelProgression.ResolveLevel(
                        resolvedExperience,
                        _session.Config.MaxLevel);
                }
                catch (OverflowException exception)
                {
                    throw InvalidReward(
                        definition,
                        "experience would overflow level progression",
                        exception);
                }

                if (resolvedLevel > leader.Level)
                {
                    var growTemplateId = leader.GrowTemplateId ?? "default";
                    if (!_session.ContentRepository.TryGetGrowTemplate(growTemplateId, out _))
                    {
                        throw InvalidReward(
                            definition,
                            $"level-up requires missing grow template '{growTemplateId}'");
                    }
                }
            }
        }

        if (reward.Gold > 0)
        {
            try
            {
                _ = checked(_session.State.Currency.Silver + reward.Gold);
            }
            catch (OverflowException exception)
            {
                throw InvalidReward(
                    definition,
                    "gold would overflow the silver total",
                    exception);
            }
        }
    }

    private static InvalidOperationException InvalidReward(
        QuestDefinition definition,
        string reason,
        Exception? innerException = null) =>
        new($"[quest_reward_invalid] Quest '{definition.Id}' reward {reason}.", innerException);

    private void GrantReward(QuestDefinition definition)
    {
        // 先解析全部奖励物品：内容缺失必须在经验/银两落地前失败，避免留下部分奖励。
        var rewardItems = definition.Reward.Items?
            .Select(rewardItem => (
                Item: _session.ContentRepository.GetItem(rewardItem.ItemId),
                rewardItem.Quantity))
            .ToArray() ?? [];

        if (definition.Reward.Experience > 0)
        {
            var leader = _session.State.Party.GetActiveMembers().FirstOrDefault();
            if (leader is not null)
            {
                _session.CharacterService.GainExperience(leader.Id, definition.Reward.Experience);
            }
        }

        if (definition.Reward.Gold > 0)
        {
            _session.State.Currency.AddSilver(definition.Reward.Gold);
        }

        foreach (var (item, quantity) in rewardItems)
        {
            _session.InventoryService.AddItem(item, quantity);
        }

        if (!string.IsNullOrWhiteSpace(definition.Reward.UnlockAchievementId))
        {
            _session.ProfileService.UnlockAchievement(definition.Reward.UnlockAchievementId);
        }

        if (!string.IsNullOrWhiteSpace(definition.Reward.TitleId))
        {
            _session.Profile.Titles.UnlockTitle(definition.Reward.TitleId);
            _session.Events.Publish(new ProfileChangedEvent());
        }
    }
}
