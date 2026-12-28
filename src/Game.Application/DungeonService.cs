using Game.Foundation.Abstractions;
using Game.Core.Dungeon;
using Game.Core.Model;

namespace Game.Application;

public sealed class DungeonService
{
    private readonly GameSession _session;
    private readonly IClock _clock;

    public DungeonService(GameSession session, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _clock = clock ?? SystemClock.Instance;
    }

    private DungeonState State => _session.State.Dungeons;

    public IReadOnlyCollection<DungeonDefinition> GetDungeons() =>
        _session.ContentRepository.GetDungeons()
            .OrderBy(dungeon => dungeon.RequiredLevel)
            .ThenBy(dungeon => dungeon.Difficulty)
            .ThenBy(dungeon => dungeon.Id, StringComparer.Ordinal)
            .ToArray();

    public DungeonDefinition? GetDungeon(string dungeonId) =>
        _session.ContentRepository.TryGetDungeon(dungeonId, out var dungeon)
            ? dungeon
            : null;

    public DungeonInstance? EnterDungeon(string dungeonId)
    {
        var definition = GetDungeon(dungeonId);
        if (definition is null)
        {
            return null;
        }

        // 与活动每日重置共用同一个“重置日”入口（UTC 日），杜绝各模块按不同时区口径判定跨天。
        var todayUtc = DailyResetCalendar.ResetDayFor(_clock);
        if (!State.CanEnter(dungeonId, definition.MaxAttemptsPerDay, todayUtc))
        {
            _session.Events.Publish(new ToastRequestedEvent("今日秘境次数已用完。"));
            return null;
        }

        var instance = new DungeonInstance(definition);
        State.RecordEntry(dungeonId, todayUtc);
        _session.Events.Publish(new ToastRequestedEvent($"进入秘境：{definition.Name}"));
        return instance;
    }

    public void OnRoomCleared(DungeonInstance instance, bool victory)
    {
        ArgumentNullException.ThrowIfNull(instance);

        if (!victory)
        {
            instance.Fail();
            _session.Events.Publish(new ToastRequestedEvent($"秘境挑战失败：{instance.Definition.Name}"));
            return;
        }

        var room = instance.CurrentRoom;
        instance.AddRoomReward(room.ExpReward, room.RewardItemIds?.FirstOrDefault());

        var hasNext = instance.Advance();
        if (hasNext || !instance.IsCompleted)
        {
            return;
        }

        foreach (var itemId in instance.ItemsCollected)
        {
            _session.InventoryService.AddItem(itemId, 1);
        }

        var leader = _session.State.Party.GetActiveMembers().FirstOrDefault();
        if (leader is not null && instance.TotalExpEarned > 0)
        {
            _session.CharacterService.GainExperience(leader.Id, instance.TotalExpEarned);
        }

        _session.Events.Publish(new ToastRequestedEvent($"通关秘境：{instance.Definition.Name}"));
    }
}
