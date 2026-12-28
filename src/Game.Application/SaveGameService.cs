using Game.Foundation.Abstractions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Application;

public sealed class SaveGameService
{
	private readonly GameSession _session;
	private readonly IDiagnosticLogger _logger;

	public SaveGameService(GameSession session, IDiagnosticLogger? logger = null)
	{
		_session = session;
		_logger = logger ?? NullDiagnosticLogger.Instance;
	}

	private GameState State => _session.State;
	private IContentRepository ContentRepository => _session.ContentRepository;

    public SaveGame CreateSave()
    {
        var saveGame = SaveGame.Create(State, _session.GameId);
		_logger.Info($"Created save game with {saveGame.Characters.Count} character(s).");
		return saveGame;
	}

    public void LoadSave(SaveGame saveGame) => LoadSave(saveGame, migrationChain: null);

    public void LoadSave(SaveGame saveGame, SaveMigrationChain? migrationChain)
    {
        ArgumentNullException.ThrowIfNull(saveGame);
        saveGame = saveGame.UpgradeToCurrent(migrationChain);
        // 第二道防线：即便有调用方绕过 LocalSaveStore 直接塞入存档，越界字段也必须以
        // 带错误列表的 SaveGameValidationException 拒绝，而不是让 CurrencyState.Restore 之类
        // 抛裸 ArgumentOutOfRangeException，从而让存储层与恢复层对“有效存档”的判定一致。
        SaveGameValidation.EnsureValid(saveGame);
        var state = saveGame.RestoreState(
            ContentRepository,
            _session.Config,
            randomService: _session.RandomService,
            expectedGameId: _session.GameId);
        _session.ReplaceState(state);
        _session.SessionFlowService.InitializeRuntimeState();
        ResumePendingBattleSettlements();
		_session.SkillMasteryService.ReconcilePartySkillCaps();
		_session.Events.Publish(new SaveLoadedEvent());
        _logger.Info($"Loaded save game with {state.Party.GetAllCharacters().Count()} character(s).");
	}

    /// <summary>
    /// 生产读档自动恢复：任何非 Completed 的 RunId 结算日志都必须在 SaveLoadedEvent 前补齐。
    /// 恢复入口只读日志上下文，不依赖 BattleState；失败时保留 Pending 并向调用方抛出结构化诊断，
    /// 绝不把未完成的经验/货币/掉落阶段静默标记为成功。
    /// </summary>
    private void ResumePendingBattleSettlements()
    {
        var pendingEntries = State.BattleSettlementLedger.Entries
            .Where(static entry => !string.Equals(
                entry.Status,
                BattleSettlementLedgerStatuses.Completed,
                StringComparison.Ordinal))
            .ToArray();
        foreach (var entry in pendingEntries)
        {
            try
            {
                var result = _session.BattleService.ResumeBattle(entry);
                _logger.Info(
                    $"Resumed pending battle settlement '{entry.RunId}' " +
                    $"(outcome={result.Outcome}, history={result.HistoryEntry?.EntryNumber.ToString() ?? "<none>"}).");
            }
            catch (Exception exception)
            {
                _logger.Error(
                    $"Failed to resume pending battle settlement '{entry.RunId}'; entry remains {entry.Status}.",
                    exception);
                throw new InvalidOperationException(
                    $"[battle_settlement_resume_failed] Pending settlement '{entry.RunId}' could not be resumed: " +
                    exception.Message,
                    exception);
            }
        }
    }
}
