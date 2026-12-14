using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Tests;

public sealed class SessionFlowServiceTests
{
    [Fact]
    public void StartNewGame_StartsCampaignMode()
    {
        var campaignHero = TestContentFactory.CreateCharacterDefinition("campaign_hero");
        var sandboxHero = TestContentFactory.CreateCharacterDefinition("sandbox_hero");
        var config = new GameConfig
        {
            InitialPartyCharacterIds = ["sandbox_hero"],
            CampaignPartyCharacterIds = ["campaign_hero"],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [campaignHero, sandboxHero]);
        var session = new GameSession(new GameState(), repository, config: config);

        session.SessionFlowService.StartNewGame();

        Assert.Equal(AdventureRunMode.Campaign, session.State.Adventure.RunMode);
        Assert.Equal(["campaign_hero"], session.State.Party.Members.Select(static character => character.Id));
    }

    [Fact]
    public void StartNextRound_CarriesGoldAndChestButRebuildsRoundParty()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var item = new NormalItemDefinition
        {
            Id = "kept_item",
            Name = "kept_item",
            Type = ItemType.Utility,
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            items: [item]);
        var config = new GameConfig
        {
            InitialPartyCharacterIds = ["hero"],
            CampaignPartyCharacterIds = ["hero"],
        };
        var session = new GameSession(new GameState(), repository, config: config);
        session.State.Adventure.SetRound(3);
        session.State.Adventure.SetRunMode(AdventureRunMode.PostStorySandbox);
        session.State.Currency.AddGold(77);
        session.State.Chest.Inventory.AddItem(item, 2);
        var previousState = session.State;

        session.SessionFlowService.StartNextRound();

        Assert.NotSame(previousState, session.State);
        Assert.Equal(4, session.State.Adventure.Round);
        Assert.Equal(AdventureRunMode.PostStorySandbox, session.State.Adventure.RunMode);
        Assert.Equal(77, session.State.Currency.Gold);
        Assert.Equal(2, session.State.Chest.GetStoredItemCount());
        Assert.Single(session.State.Party.Members);
        Assert.Equal("hero", session.State.Party.Members[0].Id);
    }
}
