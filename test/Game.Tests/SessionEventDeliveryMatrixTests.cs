using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Quest;

namespace Game.Tests;

/// <summary>
/// 本批 A5：事件投递顺序矩阵——UI/logger 在首/中/末位置失败都不得中断其余订阅者；
/// ItemAcquired 的 UI 故障不得阻断 Collect；Chest all 订阅中段故障不得阻断结算通知。
/// </summary>
public sealed class SessionEventDeliveryMatrixTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Publish_TypedIsolatedUiFailureAtFirstMiddleLast_ContinuesOtherUiAndBusinessHandlers(int failingIndex)
    {
        var logger = new CollectingDiagnosticLogger();
        var sessionEvents = new SessionEvents(logger);
        var calls = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var position = index;
            if (position == failingIndex)
            {
                sessionEvents.SubscribeIsolated<InventoryChangedEvent>(
                    _ => throw new InvalidOperationException($"ui failure {position}"));
            }
            else
            {
                sessionEvents.SubscribeIsolated<InventoryChangedEvent>(_ => calls.Add($"ui-{position}"));
            }
        }

        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("business"));

        sessionEvents.Publish(new InventoryChangedEvent());

        Assert.Equal(
            Enumerable.Range(0, 3).Where(index => index != failingIndex)
                .Select(index => $"ui-{index}")
                .Append("business"),
            calls);
        var logEntry = Assert.Single(logger.Entries);
        Assert.Contains("[session_event_subscriber_failed]", logEntry.Message, StringComparison.Ordinal);
        Assert.Contains($"ui failure {failingIndex}", logEntry.Exception?.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Publish_AllIsolatedUiFailureAtFirstMiddleLast_ContinuesLaterAllAndBusinessHandlers(int failingIndex)
    {
        var logger = new CollectingDiagnosticLogger();
        var sessionEvents = new SessionEvents(logger);
        var calls = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var position = index;
            if (position == failingIndex)
            {
                sessionEvents.SubscribeAllIsolated(
                    _ => throw new InvalidOperationException($"all failure {position}"));
            }
            else
            {
                sessionEvents.SubscribeAllIsolated(_ => calls.Add($"all-{position}"));
            }
        }

        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("business"));

        sessionEvents.Publish(new InventoryChangedEvent());

        Assert.Equal(
            new[] { "business" }.Concat(
                Enumerable.Range(0, 3).Where(index => index != failingIndex)
                    .Select(index => $"all-{index}")),
            calls);
        Assert.Single(logger.Entries);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Publish_LoggerThrowsAtFirstMiddleLastUiFailure_ContinuesRemainingHandlers(int failingIndex)
    {
        var sessionEvents = new SessionEvents(new ThrowingDiagnosticLogger());
        var calls = new List<string>();
        for (var index = 0; index < 3; index++)
        {
            var position = index;
            if (position == failingIndex)
            {
                sessionEvents.SubscribeIsolated<InventoryChangedEvent>(
                    _ => throw new InvalidOperationException($"ui failure {position}"));
            }
            else
            {
                sessionEvents.SubscribeIsolated<InventoryChangedEvent>(_ => calls.Add($"ui-{position}"));
            }
        }

        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("business"));

        sessionEvents.Publish(new InventoryChangedEvent());

        Assert.Equal(
            Enumerable.Range(0, 3).Where(index => index != failingIndex)
                .Select(index => $"ui-{index}")
                .Append("business"),
            calls);
    }

    [Fact]
    public void AddItem_ItemAcquiredIsolatedUiThrows_CollectQuestStillAdvances()
    {
        var token = CreateItem("matrix_token");
        var quest = new QuestDefinition(
            "matrix_collect",
            "matrix_collect",
            "",
            QuestType.Main,
            1,
            [
                new QuestObjectiveDefinition(
                    "collect_token",
                    ObjectiveType.Collect,
                    token.Id,
                    1,
                    "Collect token"),
            ],
            new QuestRewardDefinition(0, 0, []));
        var state = new GameState();
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(items: [token], quests: [quest]));
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        var businessNotifications = 0;
        session.Events.Subscribe<ItemAcquiredEvent>(_ => businessNotifications++);
        session.Events.SubscribeIsolated<ItemAcquiredEvent>(
            _ => throw new InvalidOperationException("injected item UI failure"));

        session.InventoryService.AddItem(token, 1);

        Assert.Equal(1, businessNotifications);
        Assert.Equal(1, state.Inventory.GetStack(token).Quantity);
        var activeQuest = Assert.Single(state.Quests.ActiveQuests.Values);
        Assert.Equal(1, activeQuest.GetProgress("collect_token"));
    }

    [Fact]
    public void Deposit_MiddleAllSubscriberThrows_TransferCompletesAndChestNotificationArrives()
    {
        var potion = CreateItem("matrix_potion");
        var state = new GameState();
        var entry = state.Inventory.AddItem(potion, 1);
        var session = new GameSession(state, TestContentFactory.CreateRepository(items: [potion]));
        var allCalls = new List<string>();
        var chestNotifications = 0;
        session.Events.SubscribeAllIsolated(sessionEvent =>
        {
            if (sessionEvent is ChestChangedEvent)
            {
                allCalls.Add("all-before");
            }
        });
        session.Events.SubscribeAllIsolated(_ =>
            throw new InvalidOperationException("injected middle all failure"));
        session.Events.SubscribeAllIsolated(sessionEvent =>
        {
            if (sessionEvent is ChestChangedEvent)
            {
                allCalls.Add("all-after");
            }
        });
        session.Events.Subscribe<ChestChangedEvent>(_ => chestNotifications++);

        var result = session.ChestService.Deposit(entry, 1);

        Assert.True(result.Success);
        Assert.Empty(state.Inventory.Entries);
        Assert.Equal(1, state.Chest.Inventory.GetStack(potion).Quantity);
        Assert.Equal(1, chestNotifications);
        Assert.Equal(["all-before", "all-after"], allCalls);
    }

    [Fact]
    public void AddItem_DefaultInventoryChangedSubscriberThrows_ExceptionIsVisibleAndItemStateRemains()
    {
        var potion = CreateItem("matrix_default_business");
        var state = new GameState();
        var session = new GameSession(state, TestContentFactory.CreateRepository(items: [potion]));
        var itemAcquiredNotifications = 0;
        session.Events.Subscribe<InventoryChangedEvent>(
            _ => throw new InvalidOperationException("injected default business failure"));
        session.Events.Subscribe<ItemAcquiredEvent>(_ => itemAcquiredNotifications++);

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.InventoryService.AddItem(potion, 1));

        Assert.Equal("injected default business failure", exception.Message);
        Assert.Equal(1, state.Inventory.GetStack(potion).Quantity);
        Assert.Equal(0, itemAcquiredNotifications);
    }

    [Fact]
    public void Buy_TwoSequentialPurchases_AreIndependentWithoutRequestIdentity()
    {
        var herb = CreateItem("matrix_herb", price: 30);
        var shop = new ShopDefinition
        {
            Id = "matrix_shop",
            Name = "matrix_shop",
            Products =
            [
                new ShopProductDefinition
                {
                    ContentId = herb.Id,
                    PurchaseLimit = 5,
                    Price = 40,
                },
            ],
        };
        var state = new GameState();
        state.Currency.AddSilver(100);
        var session = new GameSession(state, TestContentFactory.CreateRepository(items: [herb], shops: [shop]));
        var acquired = new List<ItemAcquiredEvent>();
        session.Events.Subscribe<ItemAcquiredEvent>(acquired.Add);

        var first = session.ShopService.Buy(shop.Id, productIndex: 0);
        var second = session.ShopService.Buy(shop.Id, productIndex: 0);

        Assert.True(first.Success);
        Assert.True(second.Success);
        Assert.Equal(20, state.Currency.Silver);
        Assert.Equal(2, state.Inventory.GetStack(herb).Quantity);
        Assert.Equal(2, state.Shop.PurchasedQuantities.Single().Value);
        Assert.Equal(2, acquired.Count);
        Assert.All(acquired, sessionEvent => Assert.Equal(herb.Id, sessionEvent.ItemId));
    }

    private static NormalItemDefinition CreateItem(string id, int price = 0) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
            Price = price,
            CanDrop = true,
        };

    private sealed class CollectingDiagnosticLogger : IDiagnosticLogger
    {
        private readonly List<(DiagnosticLogLevel Level, string Message, Exception? Exception)> _entries = [];

        public IReadOnlyList<(DiagnosticLogLevel Level, string Message, Exception? Exception)> Entries => _entries;

        public void Log(DiagnosticLogLevel level, string message, Exception? exception = null) =>
            _entries.Add((level, message, exception));
    }

    private sealed class ThrowingDiagnosticLogger : IDiagnosticLogger
    {
        public void Log(DiagnosticLogLevel level, string message, Exception? exception = null) =>
            throw new InvalidOperationException("injected logger failure");
    }
}
