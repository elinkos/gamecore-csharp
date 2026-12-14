using Game.Application;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Tests;

/// <summary>
/// 本批 A2：运行时初始化（活动周期重置 + 初始 MUD 房间）属于会话流程，
/// 必须在 Start/Replace/Load 显式执行，而不是由 UI Refresh 触发。
/// </summary>
public sealed class SessionFlowRuntimeStateTests
{
    [Fact]
    public void InitializeRuntimeState_ResetsActivityPeriodAndEntersConfiguredMudRoomOnce()
    {
        var room = new MudRoomDefinition
        {
            Id = "runtime_start",
            Name = "Runtime Start",
            Description = "start",
        };
        var state = new GameState();
        state.Activities.DailyActivityPoints = 25;
        state.Activities.LastDailyReset = DateTime.MinValue;
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(mudRooms: [room]),
            config: new GameConfig { InitialMudRoomId = room.Id });

        session.SessionFlowService.InitializeRuntimeState();
        var outputCount = state.MudSession.OutputBuffer.Count;

        Assert.Equal(0, state.Activities.DailyActivityPoints);
        Assert.NotEqual(DateTime.MinValue, state.Activities.LastDailyReset);
        Assert.Equal(room.Id, state.MudSession.CurrentRoomId);
        Assert.Contains(room.Id, state.MudSession.VisitedRoomIds);

        session.SessionFlowService.InitializeRuntimeState();

        Assert.Equal(room.Id, state.MudSession.CurrentRoomId);
        Assert.Equal(outputCount, state.MudSession.OutputBuffer.Count);
    }

    [Fact]
    public void StartCampaign_ReplaceState_InitializesMudRoom()
    {
        var room = new MudRoomDefinition
        {
            Id = "runtime_campaign",
            Name = "Runtime Campaign",
            Description = "campaign",
        };
        var hero = TestContentFactory.CreateCharacterDefinition("hero");
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(characters: [hero], mudRooms: [room]),
            config: new GameConfig
            {
                CampaignPartyCharacterIds = ["hero"],
                InitialMudRoomId = room.Id,
            });

        session.SessionFlowService.StartCampaign();

        Assert.Equal(room.Id, session.State.MudSession.CurrentRoomId);
        Assert.Contains(room.Id, session.State.MudSession.VisitedRoomIds);
    }

    [Fact]
    public void LoadSave_InitializesMudRoomFromTargetSessionConfig()
    {
        var room = new MudRoomDefinition
        {
            Id = "runtime_load",
            Name = "Runtime Load",
            Description = "load",
        };
        var repository = TestContentFactory.CreateRepository(mudRooms: [room]);
        var sourceSession = new GameSession(new GameState(), repository);
        var save = sourceSession.SaveGameService.CreateSave();
        var targetState = new GameState();
        var targetSession = new GameSession(
            targetState,
            repository,
            config: new GameConfig { InitialMudRoomId = room.Id });

        targetSession.SaveGameService.LoadSave(save);

        Assert.Equal(room.Id, targetSession.State.MudSession.CurrentRoomId);
        Assert.Contains(room.Id, targetSession.State.MudSession.VisitedRoomIds);
    }
}
