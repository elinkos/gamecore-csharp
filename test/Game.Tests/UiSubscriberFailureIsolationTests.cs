using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Quest;

namespace Game.Tests;

/// <summary>
/// 首个阻断缺陷的聚焦回归：UI 表现订阅者异常不得中断本地商店、任务奖励和储物箱的
/// 状态落地；关键业务订阅者（QuestService.ItemAcquired）仍必须 fail-fast。
/// </summary>
public sealed class UiSubscriberFailureIsolationTests
{
    [Fact]
    public void Publish_IsolatedUiFailures_DoNotStopTypedOrAllHandlers()
    {
        var logger = new CollectingDiagnosticLogger();
        var sessionEvents = new SessionEvents(logger);
        var calls = new List<string>();
        sessionEvents.SubscribeIsolated<InventoryChangedEvent>(ThrowInventoryUiFailure);
        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("typed-business"));
        sessionEvents.SubscribeAllIsolated(ThrowAllUiFailure);
        sessionEvents.SubscribeAll(_ => calls.Add("all-business"));

        sessionEvents.Publish(new InventoryChangedEvent());

        Assert.Equal(["typed-business", "all-business"], calls);
        Assert.Equal(2, logger.Entries.Count);
        Assert.Contains(nameof(ThrowInventoryUiFailure), logger.Entries[0].Message, StringComparison.Ordinal);
        Assert.Contains(nameof(ThrowAllUiFailure), logger.Entries[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Publish_IsolatedUiFailureThenBusinessFailure_BusinessExceptionPropagates()
    {
        var logger = new CollectingDiagnosticLogger();
        var sessionEvents = new SessionEvents(logger);
        sessionEvents.SubscribeIsolated<InventoryChangedEvent>(ThrowInventoryUiFailure);
        sessionEvents.Subscribe<InventoryChangedEvent>(_ =>
            throw new InvalidOperationException("injected business failure"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => sessionEvents.Publish(new InventoryChangedEvent()));

        Assert.Equal("injected business failure", exception.Message);
        Assert.Single(logger.Entries);
    }

    [Fact]
    public void Publish_LoggerThrowsWhileHandlingUiFailure_RemainingHandlersStillReceive()
    {
        var sessionEvents = new SessionEvents(new ThrowingDiagnosticLogger());
        var calls = new List<string>();
        sessionEvents.SubscribeIsolated<InventoryChangedEvent>(ThrowInventoryUiFailure);
        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("typed-after-logger"));
        sessionEvents.SubscribeAll(_ => calls.Add("all-after-logger"));

        sessionEvents.Publish(new InventoryChangedEvent());

        Assert.Equal(["typed-after-logger", "all-after-logger"], calls);
    }

    [Fact]
    public void Publish_LoggerThrowsAndBusinessThrows_LoggerDoesNotMaskBusinessFailure()
    {
        var sessionEvents = new SessionEvents(new ThrowingDiagnosticLogger());
        sessionEvents.SubscribeIsolated<InventoryChangedEvent>(ThrowInventoryUiFailure);
        sessionEvents.Subscribe<InventoryChangedEvent>(_ =>
            throw new InvalidOperationException("injected business failure"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => sessionEvents.Publish(new InventoryChangedEvent()));

        Assert.Equal("injected business failure", exception.Message);
    }

    [Fact]
    public void DeferNotifications_CommitPublishesQueuedEventsInOrder()
    {
        var sessionEvents = new SessionEvents();
        var calls = new List<string>();
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls.Add("currency"));
        sessionEvents.Subscribe<InventoryChangedEvent>(_ => calls.Add("inventory"));

        using (var deferral = sessionEvents.DeferNotifications())
        {
            sessionEvents.Publish(new CurrencyChangedEvent());
            sessionEvents.Publish(new InventoryChangedEvent());
            Assert.Empty(calls);
            deferral.Commit();
        }

        Assert.Equal(["currency", "inventory"], calls);
    }

    [Fact]
    public async Task DeferNotifications_PublishFromAsyncContinuationAfterCommit_DoesNotThrow()
    {
        var sessionEvents = new SessionEvents();
        var calls = 0;
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls++);
        var deferral = sessionEvents.DeferNotifications();
        var publishAfterYield = PublishAfterYieldAsync(sessionEvents);

        deferral.Commit();
        await publishAfterYield;

        Assert.Equal(1, calls);
    }

    private static async Task PublishAfterYieldAsync(SessionEvents sessionEvents)
    {
        await Task.Yield();
        sessionEvents.Publish(new CurrencyChangedEvent());
    }

    [Fact]
    public void DeferNotifications_DisposeWithoutCommitDiscardsQueuedEvents()
    {
        var sessionEvents = new SessionEvents();
        var calls = 0;
        sessionEvents.Subscribe<CurrencyChangedEvent>(_ => calls++);

        using (sessionEvents.DeferNotifications())
        {
            sessionEvents.Publish(new CurrencyChangedEvent());
        }

        Assert.Equal(0, calls);
    }

    [Fact]
    public void Buy_UiSubscriberFailures_LeaveCompletePurchaseAndContinueNotifications()
    {
        var herb = CreateItem("herb", price: 30);
        var shop = CreateShop("village_shop", new ShopProductDefinition
        {
            ContentId = herb.Id,
            PurchaseLimit = 2,
            Price = 40,
        });
        var session = CreateShopSession([herb], [shop], silver: 100);
        var observed = new List<ISessionEvent>();
        session.Events.SubscribeIsolated<CurrencyChangedEvent>(_ => throw new InvalidOperationException("currency ui"));
        session.Events.SubscribeIsolated<InventoryChangedEvent>(_ => throw new InvalidOperationException("inventory ui"));
        session.Events.Subscribe<ItemAcquiredEvent>(observed.Add);
        session.Events.Subscribe<CurrencyChangedEvent>(observed.Add);

        var result = session.ShopService.Buy(shop.Id, productIndex: 0);

        Assert.True(result.Success);
        Assert.Equal(60, session.State.Currency.Silver);
        Assert.Equal(1, session.State.Inventory.GetStack(herb).Quantity);
        Assert.Equal(1, session.State.Shop.PurchasedQuantities.Single().Value);
        Assert.Contains(observed, static sessionEvent => sessionEvent is ItemAcquiredEvent { ItemId: "herb", Quantity: 1 });
        Assert.Contains(observed, static sessionEvent => sessionEvent is CurrencyChangedEvent);
    }

    [Fact]
    public void Buy_DefaultCurrencySubscriberThrows_PurchaseStateIsComplete()
    {
        var herb = CreateItem("herb", price: 30);
        var shop = CreateShop("village_shop", new ShopProductDefinition
        {
            ContentId = herb.Id,
            PurchaseLimit = 2,
            Price = 40,
        });
        var session = CreateShopSession([herb], [shop], silver: 100);
        session.Events.Subscribe<CurrencyChangedEvent>(_ =>
            throw new InvalidOperationException("injected business failure"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.ShopService.Buy(shop.Id, productIndex: 0));

        Assert.Equal("injected business failure", exception.Message);
        Assert.Equal(60, session.State.Currency.Silver);
        Assert.Equal(1, session.State.Inventory.GetStack(herb).Quantity);
        Assert.Equal(1, session.State.Shop.PurchasedQuantities.Single().Value);
    }

    [Fact]
    public void CompleteQuest_UiSubscriberFailures_ApplyFullRewardAndCannotRepeat()
    {
        var token = CreateItem("quest_token", price: 0);
        var rewardItem = CreateItem("quest_reward", price: 0);
        var quest = new QuestDefinition(
            "quest_reward",
            "quest_reward",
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
            new QuestRewardDefinition(
                Experience: 20,
                Gold: 80,
                Items: [new QuestRewardItemDefinition(rewardItem.Id, 1)],
                UnlockAchievementId: "achievement_reward",
                TitleId: "title_reward"));
        var defaultGrowth = TestContentFactory.CreateGrowTemplate("default");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", growTemplate: "default");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            growTemplates: [defaultGrowth],
            items: [token, rewardItem],
            quests: [quest]);
        var session = new GameSession(state, repository);
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        var initialExperience = hero.Experience;
        session.Events.SubscribeIsolated<CurrencyChangedEvent>(_ => throw new InvalidOperationException("currency ui"));
        session.Events.SubscribeIsolated<ItemAcquiredEvent>(_ => throw new InvalidOperationException("item ui"));
        session.Events.SubscribeIsolated<AchievementUnlockedEvent>(_ => throw new InvalidOperationException("achievement ui"));
        session.Events.SubscribeIsolated<ProfileChangedEvent>(_ => throw new InvalidOperationException("profile ui"));
        session.Events.SubscribeIsolated<ToastRequestedEvent>(_ => throw new InvalidOperationException("toast ui"));

        Assert.True(session.QuestService.CompleteQuest(quest.Id));
        Assert.Equal(initialExperience + 20, hero.Experience);
        Assert.Equal(80, session.State.Currency.Silver);
        Assert.Equal(1, session.State.Inventory.GetStack(rewardItem).Quantity);
        Assert.True(session.Profile.IsAchievementUnlocked("achievement_reward"));
        Assert.Contains("title_reward", session.Profile.Titles.UnlockedTitleIds);
        Assert.Contains(quest.Id, session.State.Quests.CompletedQuestIds);
        Assert.Empty(session.State.Quests.ActiveQuests);

        Assert.False(session.QuestService.CompleteQuest(quest.Id));
        Assert.Equal(initialExperience + 20, hero.Experience);
        Assert.Equal(80, session.State.Currency.Silver);
        Assert.Equal(1, session.State.Inventory.GetStack(rewardItem).Quantity);
        Assert.Single(session.State.Inventory.Entries);
        Assert.Single(session.Profile.UnlockedAchievementIds);
        Assert.Single(session.Profile.Titles.UnlockedTitleIds);
    }

    [Fact]
    public void CompleteQuest_DefaultCurrencySubscriberThrows_QuestStateAlreadyCommitted()
    {
        var token = CreateItem("quest_token", price: 0);
        var quest = new QuestDefinition(
            "quest_currency_business",
            "quest_currency_business",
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
            new QuestRewardDefinition(Experience: 0, Gold: 80, Items: []));
        var state = new GameState();
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(items: [token], quests: [quest]));
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        session.Events.Subscribe<CurrencyChangedEvent>(_ =>
            throw new InvalidOperationException("injected business failure"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.QuestService.CompleteQuest(quest.Id));

        Assert.Equal("injected business failure", exception.Message);
        Assert.Contains(quest.Id, state.Quests.CompletedQuestIds);
        Assert.Empty(state.Quests.ActiveQuests);
        Assert.Equal(80, state.Currency.Silver);
        Assert.False(session.QuestService.CompleteQuest(quest.Id));
        Assert.Equal(80, state.Currency.Silver);
    }

    [Fact]
    public void CompleteQuest_ProfileLoggerThrows_QuestCompletedAndRewardsNotDuplicated()
    {
        var token = CreateItem("quest_token", price: 0);
        var rewardItem = CreateItem("quest_reward", price: 0);
        var quest = new QuestDefinition(
            "quest_profile_logger",
            "quest_profile_logger",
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
            new QuestRewardDefinition(
                Experience: 20,
                Gold: 80,
                Items: [new QuestRewardItemDefinition(rewardItem.Id, 1)],
                UnlockAchievementId: "achievement_reward",
                TitleId: "title_reward"));
        var defaultGrowth = TestContentFactory.CreateGrowTemplate("default");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", growTemplate: "default");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(
                characters: [heroDefinition],
                growTemplates: [defaultGrowth],
                items: [token, rewardItem],
                quests: [quest]),
            logger: new ThrowingOnMessageDiagnosticLogger("Unlocked achievement"));
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        var initialExperience = hero.Experience;

        Assert.True(session.QuestService.CompleteQuest(quest.Id));

        Assert.Contains(quest.Id, state.Quests.CompletedQuestIds);
        Assert.Empty(state.Quests.ActiveQuests);
        Assert.Equal(initialExperience + 20, hero.Experience);
        Assert.Equal(80, state.Currency.Silver);
        Assert.Equal(1, state.Inventory.GetStack(rewardItem).Quantity);
        Assert.True(session.Profile.IsAchievementUnlocked("achievement_reward"));
        Assert.Contains("title_reward", session.Profile.Titles.UnlockedTitleIds);
        Assert.False(session.QuestService.CompleteQuest(quest.Id));
    }

    [Fact]
    public void CompleteQuest_MissingRewardItem_DoesNotApplyPartialRewardOrCompleteQuest()
    {
        var token = CreateItem("quest_token", price: 0);
        var quest = new QuestDefinition(
            "quest_missing_reward",
            "quest_missing_reward",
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
            new QuestRewardDefinition(
                Experience: 20,
                Gold: 80,
                Items: [new QuestRewardItemDefinition("missing_reward", 1)]));
        var defaultGrowth = TestContentFactory.CreateGrowTemplate("default");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", growTemplate: "default");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(
                characters: [heroDefinition],
                growTemplates: [defaultGrowth],
                items: [token],
                quests: [quest]));
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        var initialExperience = hero.Experience;

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.QuestService.CompleteQuest(quest.Id));
        Assert.Contains("[quest_reward_invalid]", exception.Message, StringComparison.Ordinal);

        Assert.Empty(state.Quests.CompletedQuestIds);
        Assert.Contains(quest.Id, state.Quests.ActiveQuests.Keys);
        Assert.Equal(initialExperience, hero.Experience);
        Assert.Equal(0, state.Currency.Silver);
        Assert.Empty(state.Inventory.Entries);
    }

    [Theory]
    [InlineData("item")]
    [InlineData("achievement")]
    [InlineData("profile")]
    public void CompleteQuest_DefaultBusinessNotificationThrows_QuestCompletedAndRewardsNotDuplicated(
        string eventKind)
    {
        var token = CreateItem("quest_token", price: 0);
        var rewardItem = CreateItem("quest_reward", price: 0);
        var quest = new QuestDefinition(
            "quest_business_failure",
            "quest_business_failure",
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
            new QuestRewardDefinition(
                Experience: 20,
                Gold: 80,
                Items: [new QuestRewardItemDefinition(rewardItem.Id, 1)],
                UnlockAchievementId: "achievement_reward",
                TitleId: "title_reward"));
        var defaultGrowth = TestContentFactory.CreateGrowTemplate("default");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", growTemplate: "default");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            growTemplates: [defaultGrowth],
            items: [token, rewardItem],
            quests: [quest]);
        var session = new GameSession(state, repository);
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        var initialExperience = hero.Experience;
        switch (eventKind)
        {
            case "item":
                session.Events.Subscribe<ItemAcquiredEvent>(_ =>
                    throw new InvalidOperationException("injected item business failure"));
                break;
            case "achievement":
                session.Events.Subscribe<AchievementUnlockedEvent>(_ =>
                    throw new InvalidOperationException("injected achievement business failure"));
                break;
            case "profile":
                session.Events.Subscribe<ProfileChangedEvent>(_ =>
                    throw new InvalidOperationException("injected profile business failure"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(eventKind));
        }

        var exception = Assert.Throws<InvalidOperationException>(
            () => session.QuestService.CompleteQuest(quest.Id));

        Assert.Contains("injected", exception.Message, StringComparison.Ordinal);
        Assert.Contains(quest.Id, state.Quests.CompletedQuestIds);
        Assert.Empty(state.Quests.ActiveQuests);
        Assert.Equal(initialExperience + 20, hero.Experience);
        Assert.Equal(80, state.Currency.Silver);
        Assert.Equal(1, state.Inventory.GetStack(rewardItem).Quantity);
        Assert.True(session.Profile.IsAchievementUnlocked("achievement_reward"));
        Assert.Contains("title_reward", session.Profile.Titles.UnlockedTitleIds);

        Assert.False(session.QuestService.CompleteQuest(quest.Id));
        Assert.Equal(initialExperience + 20, hero.Experience);
        Assert.Equal(80, state.Currency.Silver);
        Assert.Single(session.State.Inventory.Entries);
        Assert.Equal(1, session.State.Inventory.GetStack(rewardItem).Quantity);
        Assert.Single(session.Profile.UnlockedAchievementIds);
        Assert.Single(session.Profile.Titles.UnlockedTitleIds);
    }

    [Fact]
    public void Deposit_UiSubscriberFailures_TransferCompletesAndChestChangedStillArrives()
    {
        var potion = CreateItem("potion", price: 0);
        var state = new GameState();
        var entry = state.Inventory.AddItem(potion, 1);
        var session = new GameSession(state, TestContentFactory.CreateRepository(items: [potion]));
        var chestNotifications = 0;
        session.Events.SubscribeIsolated<InventoryChangedEvent>(_ => throw new InvalidOperationException("inventory ui"));
        session.Events.SubscribeIsolated<ChestChangedEvent>(_ => throw new InvalidOperationException("chest ui"));
        session.Events.Subscribe<ChestChangedEvent>(_ => chestNotifications++);

        var result = session.ChestService.Deposit(entry, 1);

        Assert.True(result.Success);
        Assert.Empty(state.Inventory.Entries);
        Assert.Equal(1, state.Chest.Inventory.GetStack(potion).Quantity);
        Assert.Equal(1, chestNotifications);
    }

    [Fact]
    public void Withdraw_UiSubscriberFailures_TransferCompletesAndInventoryChangedStillArrives()
    {
        var potion = CreateItem("potion", price: 0);
        var state = new GameState();
        var chestEntry = state.Chest.Inventory.AddItem(potion, 1);
        var session = new GameSession(state, TestContentFactory.CreateRepository(items: [potion]));
        var inventoryNotifications = 0;
        session.Events.SubscribeIsolated<InventoryChangedEvent>(_ => throw new InvalidOperationException("inventory ui"));
        session.Events.SubscribeIsolated<ChestChangedEvent>(_ => throw new InvalidOperationException("chest ui"));
        session.Events.Subscribe<InventoryChangedEvent>(_ => inventoryNotifications++);

        var result = session.ChestService.Withdraw(chestEntry, 1);

        Assert.True(result.Success);
        Assert.Empty(state.Chest.Inventory.Entries);
        Assert.Equal(1, state.Inventory.GetStack(potion).Quantity);
        Assert.Equal(1, inventoryNotifications);
    }

    private static void ThrowInventoryUiFailure(InventoryChangedEvent _) =>
        throw new InvalidOperationException("inventory ui failure");

    private static void ThrowAllUiFailure(ISessionEvent _) =>
        throw new InvalidOperationException("all ui failure");

    private static GameSession CreateShopSession(
        IReadOnlyList<ItemDefinition> items,
        IReadOnlyList<ShopDefinition> shops,
        int silver)
    {
        var state = new GameState();
        state.Currency.AddSilver(silver);
        return new GameSession(state, TestContentFactory.CreateRepository(items: items, shops: shops));
    }

    private static NormalItemDefinition CreateItem(string id, int price) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
            Price = price,
            CanDrop = true,
        };

    private static ShopDefinition CreateShop(string id, params ShopProductDefinition[] products) =>
        new()
        {
            Id = id,
            Name = id,
            Products = products,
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

    private sealed class ThrowingOnMessageDiagnosticLogger(string fragment) : IDiagnosticLogger
    {
        public void Log(DiagnosticLogLevel level, string message, Exception? exception = null)
        {
            if (message.Contains(fragment, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"injected logger failure: {message}");
            }
        }
    }
}
