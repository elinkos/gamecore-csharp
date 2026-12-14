using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Quest;

namespace Game.Tests;

/// <summary>
/// 事件发布边界回归：纯 UI 通知必须逐个订阅者隔离，关键业务事件（ItemAcquired）必须保持 fail-fast。
/// </summary>
public sealed class SessionEventIsolationTests
{
    [Fact]
    public void Publish_FirstSubscriberThrows_StopsLaterSubscribersAndThrows()
    {
        var sessionEvents = new SessionEvents();
        var laterTypedCalls = 0;
        var allCalls = 0;
        sessionEvents.Subscribe<InventoryChangedEvent>(
            _ => throw new InvalidOperationException("injected first-subscriber failure"));
        sessionEvents.Subscribe<InventoryChangedEvent>(_ => laterTypedCalls++);
        sessionEvents.SubscribeAll(_ => allCalls++);

        var exception = Assert.Throws<InvalidOperationException>(
            () => sessionEvents.Publish(new InventoryChangedEvent()));

        Assert.Equal("injected first-subscriber failure", exception.Message);
        Assert.Equal(0, laterTypedCalls);
        Assert.Equal(0, allCalls);
    }

    [Fact]
    public void AddItem_InventoryChangedSubscriberThrows_ItemAddedAndItemAcquiredStillDelivered()
    {
        var potion = CreatePotion();
        var repository = TestContentFactory.CreateRepository(items: [potion]);
        var state = new GameState();
        var logger = new CollectingDiagnosticLogger();
        var session = new GameSession(state, repository, logger);
        var acquiredEvents = new List<ItemAcquiredEvent>();
        session.Events.SubscribeIsolated<InventoryChangedEvent>(
            _ => throw new InvalidOperationException("injected UI refresh failure"));
        session.Events.Subscribe<ItemAcquiredEvent>(acquiredEvents.Add);

        var entry = session.InventoryService.AddItem(potion, 1);

        Assert.Equal(1, entry.Quantity);
        var acquired = Assert.Single(acquiredEvents);
        Assert.Equal(potion.Id, acquired.ItemId);
        Assert.Equal(1, acquired.Quantity);
        var logEntry = Assert.Single(logger.Entries);
        Assert.Equal(DiagnosticLogLevel.Error, logEntry.Level);
        Assert.Contains("[session_event_subscriber_failed]", logEntry.Message, StringComparison.Ordinal);
        Assert.IsType<InvalidOperationException>(logEntry.Exception);
    }

    [Fact]
    public void AddItem_ItemAcquiredBusinessSubscriberThrows_ExceptionPropagates()
    {
        var potion = CreatePotion();
        var repository = TestContentFactory.CreateRepository(items: [potion]);
        var state = new GameState();
        var session = new GameSession(state, repository, new CollectingDiagnosticLogger());
        session.Events.Subscribe<ItemAcquiredEvent>(
            _ => throw new InvalidOperationException("injected business subscriber failure"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.InventoryService.AddItem(potion, 1));

        Assert.Equal("injected business subscriber failure", exception.Message);
        var entry = Assert.IsType<StackInventoryEntry>(Assert.Single(state.Inventory.Entries));
        Assert.Equal(1, entry.Quantity);
    }

    [Fact]
    public void AddItem_InventoryChangedSubscriberThrows_AcceptedCollectQuestProgressStillAdvances()
    {
        var potion = CreatePotion();
        var quest = new QuestDefinition(
            "collect_potion",
            "collect_potion",
            "",
            QuestType.Main,
            1,
            [
                new QuestObjectiveDefinition(
                    "collect_potion",
                    ObjectiveType.Collect,
                    potion.Id,
                    2,
                    "Collect potion"),
            ],
            new QuestRewardDefinition(0, 0, []));
        var repository = TestContentFactory.CreateRepository(items: [potion], quests: [quest]);
        var state = new GameState();
        var session = new GameSession(state, repository);
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.Events.SubscribeIsolated<InventoryChangedEvent>(
            _ => throw new InvalidOperationException("injected UI refresh failure"));

        session.InventoryService.AddItem(potion, 1);

        var activeQuest = Assert.Single(state.Quests.ActiveQuests.Values);
        Assert.Equal(QuestStatus.InProgress, activeQuest.Status);
        Assert.Equal(1, activeQuest.GetProgress("collect_potion"));
    }

    private static NormalItemDefinition CreatePotion() =>
        new()
        {
            Id = "potion",
            Name = "potion",
            Type = ItemType.Consumable,
        };

    private sealed class CollectingDiagnosticLogger : IDiagnosticLogger
    {
        private readonly List<(DiagnosticLogLevel Level, string Message, Exception? Exception)> _entries = [];

        public IReadOnlyList<(DiagnosticLogLevel Level, string Message, Exception? Exception)> Entries => _entries;

        public void Log(DiagnosticLogLevel level, string message, Exception? exception = null)
        {
            _entries.Add((level, message, exception));
        }
    }
}
