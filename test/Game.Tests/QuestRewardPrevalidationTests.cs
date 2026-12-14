using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Quest;

namespace Game.Tests;

/// <summary>
/// 本批 A4：任务奖励必须在创建 deferral 前完成只读预校验。
/// 预校验失败只能抛出 [quest_reward_invalid]，不得写入经验/银两/物品/成就/称号或完成任务。
/// </summary>
public sealed class QuestRewardPrevalidationTests
{
    [Theory]
    [InlineData("experience", -1)]
    [InlineData("gold", -1)]
    [InlineData("item-zero", 0)]
    [InlineData("item-negative", -1)]
    public void CompleteQuest_InvalidRewardValues_RejectedBeforeAnyWrite(string kind, int value)
    {
        var reward = kind switch
        {
            "experience" => new QuestRewardDefinition(Experience: value, Gold: 0, Items: []),
            "gold" => new QuestRewardDefinition(Experience: 0, Gold: value, Items: []),
            "item-zero" or "item-negative" => new QuestRewardDefinition(
                Experience: 0,
                Gold: 0,
                Items: [new QuestRewardItemDefinition("quest_reward", value)]),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var context = CreateReadySession(reward);

        AssertRejectedWithoutWrites(
            context,
            kind switch
            {
                "experience" => "experience",
                "gold" => "gold",
                _ => "quantity",
            });
    }

    [Fact]
    public void CompleteQuest_MissingRewardItem_RejectedBeforeAnyWrite()
    {
        var context = CreateReadySession(new QuestRewardDefinition(
            Experience: 20,
            Gold: 80,
            Items: [new QuestRewardItemDefinition("missing_reward", 1)]));

        AssertRejectedWithoutWrites(context, "missing");
    }

    [Fact]
    public void CompleteQuest_CumulativeStackOverflow_RejectedBeforeAnyWrite()
    {
        var context = CreateReadySession(new QuestRewardDefinition(
            Experience: 0,
            Gold: 0,
            Items: [new QuestRewardItemDefinition("quest_reward", 2)]));
        context.State.Inventory.AddItem(context.RewardItem, int.MaxValue - 1);
        var initialQuantity = context.State.Inventory.GetStack(context.RewardItem).Quantity;

        AssertRejectedWithoutWrites(context, "stack", expectedRewardQuantity: initialQuantity);
    }

    [Fact]
    public void CompleteQuest_ExperienceOverflow_RejectedBeforeAnyWrite()
    {
        var context = CreateReadySession(new QuestRewardDefinition(Experience: 20, Gold: 0, Items: []));
        context.Hero.GrantExperience(int.MaxValue - 10);
        var initialExperience = context.Hero.Experience;

        AssertRejectedWithoutWrites(context, "experience", expectedExperience: initialExperience);
    }

    [Fact]
    public void CompleteQuest_SilverOverflow_RejectedBeforeAnyWrite()
    {
        var context = CreateReadySession(new QuestRewardDefinition(Experience: 0, Gold: 20, Items: []));
        context.State.Currency.AddSilver(int.MaxValue - 10);
        var initialSilver = context.State.Currency.Silver;

        AssertRejectedWithoutWrites(context, "silver", expectedSilver: initialSilver);
    }

    [Fact]
    public void CompleteQuest_MissingGrowTemplate_RejectedBeforeAnyWrite()
    {
        var context = CreateReadySession(
            new QuestRewardDefinition(Experience: 20, Gold: 0, Items: []),
            includeGrowTemplate: false,
            growTemplateId: "missing");

        AssertRejectedWithoutWrites(context, "grow template");
        Assert.Equal(1, context.Hero.Level);
        Assert.Equal(0, context.Hero.Experience);
    }

    [Theory]
    [InlineData("achievement")]
    [InlineData("title")]
    public void CompleteQuest_BlankAchievementOrTitleId_RejectedBeforeAnyWrite(string kind)
    {
        var reward = kind == "achievement"
            ? new QuestRewardDefinition(0, 0, [], UnlockAchievementId: "   ")
            : new QuestRewardDefinition(0, 0, [], TitleId: "   ");
        var context = CreateReadySession(reward);

        AssertRejectedWithoutWrites(context, kind);
        Assert.Empty(context.Session.Profile.UnlockedAchievementIds);
        Assert.Empty(context.Session.Profile.Titles.UnlockedTitleIds);
    }

    [Fact]
    public void CompleteQuest_RejectedReward_DoesNotLeaveAnActiveDeferral()
    {
        var context = CreateReadySession(new QuestRewardDefinition(Experience: -1, Gold: 0, Items: []));

        Assert.Throws<InvalidOperationException>(() => context.Session.QuestService.CompleteQuest(context.Quest.Id));

        context.Notifications.Clear();
        context.Session.Events.Publish(new CurrencyChangedEvent());
        var notification = Assert.Single(context.Notifications);
        Assert.IsType<CurrencyChangedEvent>(notification);
    }

    private static void AssertRejectedWithoutWrites(
        ReadySession context,
        string reasonFragment,
        int? expectedExperience = null,
        int? expectedSilver = null,
        int? expectedRewardQuantity = null)
    {
        var initialExperience = expectedExperience ?? context.Hero.Experience;
        var initialSilver = expectedSilver ?? context.State.Currency.Silver;
        var initialCompleted = context.State.Quests.CompletedQuestIds.Count;

        var exception = Assert.Throws<InvalidOperationException>(
            () => context.Session.QuestService.CompleteQuest(context.Quest.Id));

        Assert.Contains("[quest_reward_invalid]", exception.Message, StringComparison.Ordinal);
        if (!string.IsNullOrWhiteSpace(reasonFragment))
        {
            Assert.Contains(reasonFragment, exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(initialExperience, context.Hero.Experience);
        Assert.Equal(initialSilver, context.State.Currency.Silver);
        Assert.Equal(initialCompleted, context.State.Quests.CompletedQuestIds.Count);
        Assert.Contains(context.Quest.Id, context.State.Quests.ActiveQuests.Keys);
        Assert.Empty(context.Session.Profile.UnlockedAchievementIds);
        Assert.Empty(context.Session.Profile.Titles.UnlockedTitleIds);
        if (expectedRewardQuantity is { } quantity)
        {
            Assert.Equal(quantity, context.State.Inventory.GetStack(context.RewardItem).Quantity);
        }
        else
        {
            Assert.DoesNotContain(
                context.State.Inventory.Entries,
                entry => entry.Definition.Id == context.RewardItem.Id);
        }
    }

    private static ReadySession CreateReadySession(
        QuestRewardDefinition reward,
        bool includeGrowTemplate = true,
        string? growTemplateId = "default")
    {
        var token = CreateItem("quest_token");
        var rewardItem = CreateItem("quest_reward");
        var quest = new QuestDefinition(
            "quest_prevalidation",
            "quest_prevalidation",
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
            reward);
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", growTemplate: growTemplateId);
        var growTemplates = includeGrowTemplate
            ? new[] { TestContentFactory.CreateGrowTemplate("default") }
            : [];
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(
                characters: [heroDefinition],
                growTemplates: growTemplates,
                items: [token, rewardItem],
                quests: [quest]));
        var notifications = new List<ISessionEvent>();
        session.Events.SubscribeAll(notifications.Add);
        Assert.True(session.QuestService.AcceptQuest(quest.Id));
        session.QuestService.RecordItemCollected(token.Id);
        notifications.Clear();
        return new ReadySession(session, state, hero, quest, rewardItem, notifications);
    }

    private static NormalItemDefinition CreateItem(string id) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Consumable,
            Price = 0,
            CanDrop = true,
        };

    private sealed record ReadySession(
        GameSession Session,
        GameState State,
        CharacterInstance Hero,
        QuestDefinition Quest,
        ItemDefinition RewardItem,
        List<ISessionEvent> Notifications);
}
