using Game.Application;
using Game.Content.Loading;
using Game.Core.Definitions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Worldview;

namespace Game.Tests;

public sealed class EventEngineServiceTests
{
    [Fact]
    public void TriggerRequired_AppliesStructuredLifeEffectsToGameState()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(
            eventEffectProfiles: [CreateXianwuLifeProfile()],
            worldviewRepository: CreateWorldviewRepository("xianwu_life")));
        session.State.Currency.AddSilver(2);
        session.EventEngineService.EventPool.Add(new EventDefinition(
            Id: "life_10003",
            Name: "Illness",
            Description: "You became ill.",
            Trigger: EventTrigger.OnTravel,
            Effects: new EventEffect(LifeAttributeChanges: new Dictionary<string, int>
            {
                ["MNY"] = -3,
                ["SPR"] = -1,
                ["LIF"] = -1,
                ["STR"] = 2,
            }),
            PostDescription: "Medicine was expensive."));

        var triggered = session.EventEngineService.TriggerRequired("life_10003");

        Assert.Equal("life_10003", triggered.Id);
        Assert.True(session.EventEngineService.HasTriggered("life_10003"));
        Assert.Equal(1, session.EventEngineService.GetTriggerCount("life_10003"));
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(-3, session.State.LifeOrigin.GetAttribute("MNY"));
        Assert.Equal(-1, session.State.LifeOrigin.GetAttribute("SPR"));
        Assert.Equal(-1, session.State.LifeOrigin.GetAttribute("LIF"));
        Assert.Equal(2, session.State.LifeOrigin.GetAttribute("STR"));
        Assert.Equal(49, session.State.Adventure.Favorability);
        Assert.Equal(1, session.Profile.DeathCount);
        Assert.Contains("life_10003", session.State.LifeOrigin.HistoryEventIds);
        var entry = Assert.Single(session.State.Journal.Entries);
        Assert.Contains("You became ill.", entry.Text, StringComparison.Ordinal);
        Assert.Contains("Medicine was expensive.", entry.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TriggerRequired_UsesProfileMappingForLifeEffects()
    {
        var profile = new EventEffectProfileDefinition
        {
            Id = "custom_life",
            Rules =
            [
                new EventEffectRuleDefinition
                {
                    Source = "MNY",
                    Actions =
                    [
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.LifeAttribute,
                            TargetId = "MNY",
                        },
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.Gold,
                            Scale = 2,
                        },
                    ],
                },
            ],
        };
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(
            eventEffectProfiles: [profile],
            worldviewRepository: CreateWorldviewRepository("custom_life")));
        session.EventEngineService.EventPool.Add(new EventDefinition(
            Id: "life_gain",
            Name: "Gain",
            Description: "Gain.",
            Trigger: EventTrigger.OnTravel,
            Effects: new EventEffect(LifeAttributeChanges: new Dictionary<string, int>
            {
                ["MNY"] = 3,
            })));

        session.EventEngineService.TriggerRequired("life_gain");

        Assert.Equal(3, session.State.LifeOrigin.GetAttribute("MNY"));
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Equal(6, session.State.Currency.Gold);
    }

    [Fact]
    public void Constructor_LoadsWorldEventsFromRepositoryWhenWorldviewFeatureEnabled()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(
            worldEvents:
            [
                new EventDefinition(
                    Id: "event_repo",
                    Name: "Repository Event",
                    Description: "Loaded from content.",
                    Trigger: EventTrigger.OnTravel),
            ],
            worldviewRepository: CreateWorldviewRepository(
                eventEffectProfileId: "xianwu_life",
                features: [WorldviewFeatureIds.WorldEvents])));

        var definition = Assert.Single(session.EventEngineService.EventPool);
        Assert.Equal("event_repo", definition.Id);
    }

    [Fact]
    public void Constructor_DoesNotLoadWorldEventsWhenWorldviewFeatureDisabled()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository(
            worldEvents:
            [
                new EventDefinition(
                    Id: "event_repo",
                    Name: "Repository Event",
                    Description: "Loaded from content.",
                    Trigger: EventTrigger.OnTravel),
            ],
            worldviewRepository: CreateWorldviewRepository("xianwu_life")));

        Assert.Empty(session.EventEngineService.EventPool);
    }

    [Fact]
    public void TryTrigger_UsesGameStateEventProgressInsteadOfProfile()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.EventEngineService.EventPool.Add(new EventDefinition(
            Id: "event_once",
            Name: "Once",
            Description: "Only once.",
            Trigger: EventTrigger.OnTravel,
            Weight: 100,
            Once: true));

        Assert.NotNull(session.EventEngineService.TryTrigger(EventTrigger.OnTravel));
        Assert.Null(session.EventEngineService.TryTrigger(EventTrigger.OnTravel));
        Assert.True(session.State.Events.HasSeen("event_once"));
        Assert.DoesNotContain(
            typeof(GameProfile).GetProperties(),
            static property => property.Name == "Events");
    }

    [Fact]
    public void SetActiveWorldview_And_ReplaceState_SyncEventPool()
    {
        var repoEvent = new EventDefinition(
            Id: "event_repo",
            Name: "Repository Event",
            Description: "Loaded from content.",
            Trigger: EventTrigger.OnTravel);
        var worldviewRepo = new InMemoryWorldviewRepository
        {
            ActiveWorldviewId = "jinyong",
            Worldviews = new Dictionary<string, WorldviewDefinition>(StringComparer.Ordinal)
            {
                ["jinyong"] = new()
                {
                    Id = "jinyong",
                    Name = "金庸群侠",
                    Genre = "wuxia",
                    Features = [WorldviewFeatureIds.JyxCore],
                },
                ["xianwu"] = new()
                {
                    Id = "xianwu",
                    Name = "仙武江湖",
                    Genre = "xianwu",
                    Features = [WorldviewFeatureIds.JyxCore, WorldviewFeatureIds.WorldEvents],
                },
            },
        };
        var repository = TestContentFactory.CreateRepository(
            worldEvents: [repoEvent],
            worldviewRepository: worldviewRepo);
        var session = new GameSession(new GameState(), repository);

        Assert.Empty(session.EventEngineService.EventPool);

        session.WorldviewService.SetActiveWorldview("xianwu");
        Assert.Contains(session.EventEngineService.EventPool, item => item.Id == "event_repo");

        session.WorldviewService.SetActiveWorldview("jinyong");
        Assert.DoesNotContain(session.EventEngineService.EventPool, item => item.Id == "event_repo");

        var loadedXianwuState = new GameState();
        loadedXianwuState.Adventure.SetWorldviewId("xianwu");
        session.ReplaceState(loadedXianwuState);
        Assert.Contains(session.EventEngineService.EventPool, item => item.Id == "event_repo");
    }

    [Fact]
    public void TriggerRequired_CyclicBranches_ThrowsInvalidOperationException()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        session.EventEngineService.EventPool.Add(new EventDefinition(
            Id: "event_a",
            Name: "A",
            Description: "A",
            Trigger: EventTrigger.OnTravel,
            Branches: [new EventBranchDefinition(new EventConditionAlways(), "event_b")]));
        session.EventEngineService.EventPool.Add(new EventDefinition(
            Id: "event_b",
            Name: "B",
            Description: "B",
            Trigger: EventTrigger.OnTravel,
            Branches: [new EventBranchDefinition(new EventConditionAlways(), "event_a")]));

        var error = Assert.Throws<InvalidOperationException>(() =>
            session.EventEngineService.TriggerRequired("event_a"));

        Assert.Contains("Cyclic world event branch", error.Message, StringComparison.Ordinal);
    }

    private static EventEffectProfileDefinition CreateXianwuLifeProfile() =>
        new()
        {
            Id = "xianwu_life",
            Rules =
            [
                new EventEffectRuleDefinition
                {
                    Source = "MNY",
                    Actions =
                    [
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.LifeAttribute,
                            TargetId = "MNY",
                        },
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.Silver,
                            ClampSpendToAvailable = true,
                        },
                    ],
                },
                new EventEffectRuleDefinition
                {
                    Source = "SPR",
                    Actions =
                    [
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.LifeAttribute,
                            TargetId = "SPR",
                        },
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.Favorability,
                        },
                    ],
                },
                new EventEffectRuleDefinition
                {
                    Source = "LIF",
                    Actions =
                    [
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.LifeAttribute,
                            TargetId = "LIF",
                        },
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.DeathCount,
                            Scale = -1,
                            When = EventEffectActionWhen.Negative,
                        },
                    ],
                },
                new EventEffectRuleDefinition
                {
                    Source = "STR",
                    Actions =
                    [
                        new EventEffectActionDefinition
                        {
                            Type = EventEffectActionTypes.LifeAttribute,
                            TargetId = "STR",
                        },
                    ],
                },
            ],
        };

    private static InMemoryWorldviewRepository CreateWorldviewRepository(
        string eventEffectProfileId,
        IReadOnlyList<string>? features = null) =>
        new()
        {
            ActiveWorldviewId = "xianwu",
            Worldviews = new Dictionary<string, WorldviewDefinition>(StringComparer.Ordinal)
            {
                ["xianwu"] = new()
                {
                    Id = "xianwu",
                    Name = "Xianwu",
                    Genre = "xianwu",
                    Features = features?.ToList() ?? [],
                    Settings = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["eventEffectProfile"] = eventEffectProfileId,
                    },
                },
            },
        };
}
