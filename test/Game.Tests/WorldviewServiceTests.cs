using Game.Application;
using Game.Content.Loading;
using Game.Core.Model;
using Game.Core.Story;
using Game.Core.Worldview;

namespace Game.Tests;

public sealed class WorldviewServiceTests
{
    [Fact]
    public void WorldviewService_UsesContentActiveWorldviewAndProjectsStoryVariables()
    {
        var repository = TestContentFactory.CreateRepository(
            worldviewRepository: new InMemoryWorldviewRepository
            {
                ActiveWorldviewId = "xianwu",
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
                        Features =
                        [
                            WorldviewFeatureIds.JyxCore,
                            WorldviewFeatureIds.WorldEvents,
                            WorldviewFeatureIds.XianwuCultivation,
                        ],
                    },
                },
            });
        var state = new GameState();

        var session = new GameSession(
            state,
            repository,
            config: new GameConfig { WorldviewId = "jinyong" });

        Assert.Equal("xianwu", session.WorldviewService.ActiveWorldviewId);
        Assert.Equal("xianwu", state.Adventure.WorldviewId);
        Assert.Equal("仙武江湖", session.WorldviewService.ActiveWorldview?.Name);
        Assert.True(session.WorldviewService.IsFeatureEnabled(WorldviewFeatureIds.WorldEvents));
        Assert.True(session.WorldviewService.IsFeatureEnabled(WorldviewFeatureIds.XianwuCultivation));
        Assert.False(session.WorldviewService.IsFeatureEnabled(WorldviewFeatureIds.LegacyStory));
        AssertStringVariable(state, "当前世界观", "xianwu");
        AssertStringVariable(state, "当前世界观名称", "仙武江湖");
        AssertStringVariable(state, "当前世界观类型", "xianwu");
        AssertBooleanVariable(state, "世界观_xianwu", true);
        AssertBooleanVariable(state, "世界观类型_xianwu", true);
        AssertBooleanVariable(state, "功能_world_events", true);

        var loadedState = new GameState();
        session.ReplaceState(loadedState);

        Assert.Equal("xianwu", loadedState.Adventure.WorldviewId);
        AssertStringVariable(loadedState, "当前世界观", "xianwu");
        AssertBooleanVariable(loadedState, "世界观_xianwu", true);
        AssertBooleanVariable(loadedState, "功能_world_events", true);
    }

    [Fact]
    public void WorldviewService_UsesStateWorldviewBeforeContentDefault()
    {
        var repository = CreateRepository();
        var state = new GameState();
        state.Adventure.SetWorldviewId("jinyong");

        var session = new GameSession(state, repository);

        Assert.Equal("jinyong", session.WorldviewService.ActiveWorldviewId);
        Assert.Equal("金庸群侠", session.WorldviewService.ActiveWorldview?.Name);
        Assert.False(session.WorldviewService.IsFeatureEnabled(WorldviewFeatureIds.WorldEvents));
        AssertStringVariable(state, "当前世界观", "jinyong");
        AssertBooleanVariable(state, "世界观_jinyong", true);
        Assert.False(state.Story.TryGetVariable("世界观_xianwu", out _));
        Assert.False(state.Story.TryGetVariable("功能_world_events", out _));
    }

    [Fact]
    public void SetActiveWorldview_UpdatesStateAndReprojectsStoryVariables()
    {
        var repository = CreateRepository();
        var session = new GameSession(new GameState(), repository);
        var publishedEvents = new List<object>();
        var unsubscribe = session.Events.SubscribeAll(publishedEvents.Add);

        try
        {
            session.WorldviewService.SetActiveWorldview("jinyong");
        }
        finally
        {
            unsubscribe.Dispose();
        }

        Assert.Equal("jinyong", session.State.Adventure.WorldviewId);
        AssertStringVariable(session.State, "当前世界观", "jinyong");
        AssertBooleanVariable(session.State, "世界观_jinyong", true);
        Assert.False(session.State.Story.TryGetVariable("世界观_xianwu", out _));
        Assert.False(session.State.Story.TryGetVariable("功能_world_events", out _));
        Assert.Single(publishedEvents.OfType<AdventureStateChangedEvent>());
    }

    [Fact]
    public void WorldviewService_ProjectsDataDrivenTermsSettingsAndWorldData()
    {
        var repository = TestContentFactory.CreateRepository(
            worldviewRepository: new InMemoryWorldviewRepository
            {
                ActiveWorldviewId = "xianwu",
                Worldviews = new Dictionary<string, WorldviewDefinition>(StringComparer.Ordinal)
                {
                    ["xianwu"] = new()
                    {
                        Id = "xianwu",
                        Name = "Xianwu",
                        Genre = "xianwu",
                        PowerTerm = "cultivation_power",
                        CultivationTerm = "cultivation_art",
                        RealmTerm = "realm",
                        Features =
                        [
                            WorldviewFeatureIds.JyxCore,
                            WorldviewFeatureIds.WorldEvents,
                        ],
                        WorldData = new WorldviewWorldDataDefinition
                        {
                            Directory = "world",
                            Zones = "zones.json",
                            Npcs = "npcs.json",
                            Events = "events.json",
                        },
                        Terms = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["currency"] = "spirit_stone",
                            ["premiumCurrency"] = "immortal_jade",
                            ["world"] = "xianwu",
                        },
                        Settings = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["eventEffectProfile"] = "xianwu_life",
                            ["npcEncounterProfile"] = "xianwu",
                        },
                    },
                },
            });

        var session = new GameSession(new GameState(), repository);

        Assert.Equal("xianwu", session.WorldviewService.ActiveWorldviewId);
        Assert.Equal("world", session.WorldviewService.ActiveWorldview?.WorldData.Directory);
        Assert.Equal("zones.json", session.WorldviewService.ActiveWorldview?.WorldData.Zones);
        AssertStringVariable(session.State, "当前世界观_力量术语", "cultivation_power");
        AssertStringVariable(session.State, "当前世界观_修炼术语", "cultivation_art");
        AssertStringVariable(session.State, "当前世界观_境界术语", "realm");
        AssertStringVariable(session.State, "世界观术语_currency", "spirit_stone");
        AssertStringVariable(session.State, "世界观术语_premiumCurrency", "immortal_jade");
        AssertStringVariable(session.State, "世界观术语_world", "xianwu");
        AssertStringVariable(session.State, "世界观设定_eventEffectProfile", "xianwu_life");
        AssertStringVariable(session.State, "世界观设定_npcEncounterProfile", "xianwu");
    }

    private static void AssertStringVariable(GameState state, string name, string expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsString(name));
    }

    private static void AssertBooleanVariable(GameState state, string name, bool expected)
    {
        Assert.True(state.Story.TryGetVariable(name, out var value));
        Assert.Equal(expected, value.AsBoolean(name));
    }

    private static InMemoryContentRepository CreateRepository() =>
        TestContentFactory.CreateRepository(
            worldviewRepository: new InMemoryWorldviewRepository
            {
                ActiveWorldviewId = "xianwu",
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
                        Features =
                        [
                            WorldviewFeatureIds.JyxCore,
                            WorldviewFeatureIds.WorldEvents,
                            WorldviewFeatureIds.XianwuCultivation,
                        ],
                    },
                },
            });
}
