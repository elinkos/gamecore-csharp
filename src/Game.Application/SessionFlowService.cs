using Game.Foundation.Abstractions;
using Game.Core.Model;

namespace Game.Application;

public sealed class SessionFlowService
{
    private readonly GameSession _session;
    private readonly NewGameStateFactory _newGameStateFactory;

    public SessionFlowService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _newGameStateFactory = new NewGameStateFactory(session.ContentRepository, session.Config);
    }

    private GameConfig Config => _session.Config;
    private IContentRepository ContentRepository => _session.ContentRepository;
    private GameState State => _session.State;

    public void StartNewGame() => StartCampaign();

	public void StartCampaign() =>
		ReplaceState(_newGameStateFactory.Create(
			Config.CampaignPartyCharacterIds,
			runMode: AdventureRunMode.Campaign));

	public void StartPostStorySandbox() =>
		ReplaceState(_newGameStateFactory.Create(
			Config.InitialPartyCharacterIds,
			runMode: AdventureRunMode.PostStorySandbox,
			elapsedYears: Config.PostStorySandboxElapsedYears,
			initialMudRoomId: Config.PostStorySandboxMudRoomId));

    public void StartNextRound()
    {
        var nextRound = checked(State.Adventure.Round + 1);
        var carriedGold = State.Currency.Gold;
        var carriedChest = State.Chest.Clone(ContentRepository);

        ReplaceState(_newGameStateFactory.Create(
            Config.InitialPartyCharacterIds,
            nextRound,
            carriedGold,
            carriedChest,
			State.Adventure.RunMode));
    }

    /// <summary>
    /// 显式运行时状态接线：活动周期重置与初始 MUD 房间只能在会话开始/替换/读档流程中执行，
    /// 不得由 UI Refresh 等表现回调触发状态写入。
    /// </summary>
    public void InitializeRuntimeState()
    {
        _session.ActivityService.EnsurePeriodReset();
        _session.MudCommandService.EnsureInitialRoom();
    }

    private void ReplaceState(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _session.ReplaceState(state);
        InitializeRuntimeState();
        _session.Events.Publish(new SaveLoadedEvent());
    }
}
