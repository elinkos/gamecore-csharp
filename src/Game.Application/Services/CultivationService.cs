using Game.Core.Cultivation;
using Game.Core.Model;
using Game.Core.Model.Character;

namespace Game.Application;

/// <summary>
/// 修炼系统应用层服务。
/// 管理角色的修炼状态、修炼进度推进、突破尝试等操作。
/// </summary>
public sealed class CultivationService
{
    private readonly GameSession _session;

    public CultivationService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;
    private GameConfig Config => _session.Config;
    private ICultivationRepository CultivationRepository
    {
        get
        {
            // 通过 ContentRepository 向下转型获取修炼仓储
            // 运行时 InMemoryContentRepository 一定含有 CultivationRepository
            if (_session.ContentRepository is IHasCultivationRepository hasRepo && hasRepo.CultivationRepository is { } repo)
                return repo;

            throw new InvalidOperationException("Cultivation repository is not available.");
        }
    }

    /// <summary>
    /// 获取角色指定路线的修炼状态。
    /// 如果还没有修炼记录，初始化为第一境一重。
    /// </summary>
    public CharacterCultivationState GetOrCreateState(CharacterInstance character, string pathId = "tong")
    {
        if (character.CultivationStates.TryGetValue(pathId, out var state))
            return state;

        // 初始化：从路线的第一境开始
        var path = CultivationRepository.GetPath(pathId);
        if (path.Realms.Count == 0)
            throw new InvalidOperationException($"Cultivation path '{pathId}' has no realms.");

        var initialState = new CharacterCultivationState(pathId, path.Realms[0].Id);
        character.CultivationStates[pathId] = initialState;
        RefreshCachedBonuses(character);
        return initialState;
    }

    /// <summary>
    /// 获取角色当前境界的定义。
    /// </summary>
    public CultivationRealmDefinition GetCurrentRealm(CharacterCultivationState state)
    {
        return CultivationRepository.GetRealm(state.RealmId);
    }

    /// <summary>
    /// 获取下一境界的定义（如果存在）。
    /// </summary>
    public CultivationRealmDefinition? GetNextRealm(CharacterCultivationState state)
    {
        var current = GetCurrentRealm(state);
        var path = CultivationRepository.GetPath(state.PathId);
        var nextOrder = current.Order + 1;
        return path.Realms.FirstOrDefault(r => r.Order == nextOrder);
    }

    /// <summary>
    /// 推进角色的修炼进度一次（一个 tick）。
    /// 自动计算多道同修效率。
    /// </summary>
    /// <param name="character">角色实例。</param>
    /// <param name="pathId">要推进的路线 ID。</param>
    /// <param name="activePathIds">所有正在活跃修炼的路线列表。
    /// 如果为 null，则使用角色当前已激活的所有路线。</param>
    public CultivationTickService.TickResult Tick(
        CharacterInstance character,
        string pathId = "tong",
        IReadOnlyList<string>? activePathIds = null)
    {
        var state = GetOrCreateState(character, pathId);
        var realm = GetCurrentRealm(state);
        var pathDef = CultivationRepository.GetPath(pathId);
        var baseStats = character.GetBaseStats();

        // 计算多道效率
        var effectivePaths = activePathIds ?? character.CultivationStates.Keys.ToList();
        var efficiency = PathConflictResolver.CalculateEfficiency(effectivePaths, CultivationRepository, pathId);

        var (newState, result) = CultivationTickService.Tick(
            state, realm, baseStats, efficiency, pathDef.SpeedModifier);
        character.CultivationStates[pathId] = newState;

        // 魔道修炼每日积累心魔
        if (string.Equals(pathId, "moxiu", StringComparison.Ordinal))
        {
            AdjustHeartDemon(character, HeartDemonCalculator.PracticeDemonicArtDaily);
        }

        _session.Events.Publish(new CultivationTickEvent(
            character.Id, pathId, result.Type, result.FromRealmId, result.ToRealmId, result.ToRank));

        return result;
    }

    /// <summary>
    /// 推进角色所有活跃路线的修炼进度。
    /// </summary>
    /// <returns>每条路线的 tick 结果。</returns>
    public IReadOnlyDictionary<string, CultivationTickService.TickResult> TickAll(
        CharacterInstance character)
    {
        var activePaths = character.CultivationStates.Keys.ToList();
        var results = new Dictionary<string, CultivationTickService.TickResult>();

        foreach (var pathId in activePaths)
        {
            results[pathId] = Tick(character, pathId, activePaths);
        }

        return results;
    }

    /// <summary>
    /// 尝试突破到下一境界。
    /// </summary>
    /// <returns>突破结果。</returns>
    public BreakthroughCalculator.BreakthroughOutcome TryBreakthrough(
        CharacterInstance character,
        string pathId = "tong",
        double? forcedRandom = null)
    {
        var state = GetOrCreateState(character, pathId);
        var currentRealm = GetCurrentRealm(state);
        var nextRealm = GetNextRealm(state);
        var baseStats = character.GetBaseStats();

        // 收集角色技能等级用于门槛判断
        var skillLevels = new Dictionary<string, int>();
        foreach (var skill in character.InternalSkills)
        {
            skillLevels[skill.Definition.Id] = skill.Level;
        }

        var outcome = BreakthroughCalculator.Evaluate(
            state, currentRealm, nextRealm, baseStats, skillLevels,
            heartDemon: character.HeartDemonState.Value);

        if (!outcome.CanAttempt)
            return outcome;

        // 执行突破掷骰
        var random = forcedRandom ?? _session.RandomService.NextDouble();
        var rollResult = BreakthroughCalculator.Roll(outcome, random);

        if (rollResult.IsSuccess && nextRealm is not null)
        {
            // 突破成功：进入下一境一重
            character.CultivationStates[pathId] = state.BreakthroughTo(nextRealm.Id);
            _session.Events.Publish(new CultivationBreakthroughEvent(
                character.Id, pathId, currentRealm.Id, nextRealm.Id, true));

            // 更新修炼属性加成缓存 → 下次 RebuildSnapshot 时生效
            RefreshCachedBonuses(character);
        }
        else
        {
            // 突破失败：修为受损（进度减半）+ 心魔滋生
            var penalty = BreakthroughCalculator.GetFailureProgressPenalty();
            var penalizedState = state with { Progress = state.Progress * (1.0 - penalty) };
            character.CultivationStates[pathId] = penalizedState;
            AdjustHeartDemon(character, HeartDemonCalculator.BreakthroughFailureGain);
            _session.Events.Publish(new CultivationBreakthroughEvent(
                character.Id, pathId, currentRealm.Id, nextRealm?.Id, false));
        }

        return rollResult;
    }

    /// <summary>
    /// 获取角色因境界获得的属性加成。
    /// </summary>
    public IReadOnlyDictionary<StatType, double> GetStatBonuses(CharacterInstance character, string pathId = "tong")
    {
        var state = GetOrCreateState(character, pathId);
        var realm = GetCurrentRealm(state);
        return CultivationStatModifier.CalculateBonuses(state, realm);
    }

    /// <summary>
    /// 获取角色所有修炼路线的属性加成总和（全路线叠加）。
    /// </summary>
    public IReadOnlyDictionary<StatType, double> GetTotalStatBonuses(CharacterInstance character)
    {
        var total = new Dictionary<StatType, double>();
        foreach (var (pid, _) in character.CultivationStates)
        {
            var state = GetOrCreateState(character, pid);
            var realm = GetCurrentRealm(state);
            var bonuses = CultivationStatModifier.CalculateBonuses(state, realm);
            foreach (var (stat, value) in bonuses)
            {
                total.TryGetValue(stat, out var existing);
                total[stat] = existing + value;
            }
        }
        return total;
    }

    /// <summary>刷新角色修炼加成缓存并标记快照重建。</summary>
    private void RefreshCachedBonuses(CharacterInstance character)
    {
        character.CachedCultivationBonuses = GetTotalStatBonuses(character);
        character.CachedPathPassiveAffixes = CultivationPathPassive.GetPassives(
            CultivationBattleHookInjector.GetPrimaryPath(character.CultivationStates, CultivationRepository));
        character.RebuildSnapshot();
    }

    /// <summary>
    /// 获取角色的境界全局倍率。
    /// </summary>
    public double GetGlobalMultiplier(CharacterInstance character, string pathId = "tong")
    {
        var state = GetOrCreateState(character, pathId);
        var realm = GetCurrentRealm(state);
        return CultivationStatModifier.GetGlobalMultiplier(state, realm);
    }

    /// <summary>
    /// 查询攻击方路线对防御方路线是否有克制关系。
    /// </summary>
    public bool CheckPathCounter(string attackerPathId, string defenderPathId) =>
        PathCounterResolver.Counters(attackerPathId, defenderPathId, CultivationRepository);

    /// <summary>
    /// 获取克制伤害加成系数。
    /// </summary>
    public double GetPathCounterDamageBonus(string attackerPathId, string defenderPathId, int attackerRealmOrder = 5) =>
        PathCounterResolver.GetCounterDamageBonus(attackerPathId, defenderPathId, CultivationRepository, attackerRealmOrder);

    /// <summary>
    /// 获取角色的活跃路线列表（有修炼状态的路线）。
    /// </summary>
    public IReadOnlyList<string> GetActivePaths(CharacterInstance character) =>
        character.CultivationStates.Keys.ToList();

    /// <summary>
    /// 初始化角色的一条修炼路线（从第一境第一重开始）。
    /// </summary>
    public void InitPath(CharacterInstance character, string pathId)
    {
        var path = CultivationRepository.GetPath(pathId);
        if (path.Realms.Count == 0)
            throw new InvalidOperationException($"Cultivation path '{pathId}' has no realms.");

        if (!character.CultivationStates.ContainsKey(pathId))
        {
            character.CultivationStates[pathId] = new CharacterCultivationState(pathId, path.Realms[0].Id);
        }
    }

    /// <summary>
    /// 获取多道同修效率系数。
    /// </summary>
    public double GetMultiCultivationEfficiency(IReadOnlyList<string> activePathIds, string? targetPathId = null) =>
        PathConflictResolver.CalculateEfficiency(activePathIds, CultivationRepository, targetPathId);

    /// <summary>
    /// 获取所有可用的修炼路线（按 Order 排序）。
    /// </summary>
    public IReadOnlyList<CultivationPathDefinition> GetAvailablePaths() =>
        CultivationRepository.GetPaths().OrderBy(p => p.Order).ToList();

    /// <summary>
    /// 计算突破评估结果（不执行突破，用于 UI 显示成功率）。
    /// </summary>
    public BreakthroughCalculator.BreakthroughOutcome EvaluateBreakthrough(
        CharacterInstance character,
        string pathId = "tong")
    {
        var state = GetOrCreateState(character, pathId);
        var currentRealm = GetCurrentRealm(state);
        var nextRealm = GetNextRealm(state);
        var baseStats = character.GetBaseStats();

        var skillLevels = new Dictionary<string, int>();
        foreach (var skill in character.InternalSkills)
        {
            skillLevels[skill.Definition.Id] = skill.Level;
        }

        return BreakthroughCalculator.Evaluate(
            state, currentRealm, nextRealm, baseStats, skillLevels,
            heartDemon: character.HeartDemonState.Value);
    }

    /// <summary>
    /// 调整角色心魔值（正数增加，负数减少）。
    /// 当心魔值达到 100 时标记为完全入魔。
    /// 发布 CultivationHeartDemonChangedEvent。
    /// </summary>
    public CharacterHeartDemonState AdjustHeartDemon(CharacterInstance character, int delta)
    {
        var current = character.HeartDemonState;
        var newValue = Math.Clamp(current.Value + delta, 0, HeartDemonCalculator.MaxValue);
        var isDemonized = newValue >= HeartDemonCalculator.DemonizedThreshold;

        var newState = new CharacterHeartDemonState(newValue, isDemonized);
        character.HeartDemonState = newState;

        _session.Events.Publish(new CultivationHeartDemonChangedEvent(
            character.Id, delta, current.Value, newValue, isDemonized));

        return newState;
    }

    /// <summary>
    /// 获取心魔等级名称。
    /// </summary>
    public string GetHeartDemonLevelName(CharacterInstance character) =>
        HeartDemonCalculator.GetLevelName(character.HeartDemonState.Value);
}

/// <summary>
/// 心魔值变更事件。
/// </summary>
public sealed record CultivationHeartDemonChangedEvent(
    string CharacterId,
    int Delta,
    int OldValue,
    int NewValue,
    bool IsDemonized) : ISessionEvent;

/// <summary>
/// 修炼进度推进事件。
/// </summary>
public sealed record CultivationTickEvent(
    string CharacterId,
    string PathId,
    CultivationTickService.TickResultType ResultType,
    string FromRealmId,
    string ToRealmId,
    int ToRank) : ISessionEvent;

/// <summary>
/// 突破事件。
/// </summary>
public sealed record CultivationBreakthroughEvent(
    string CharacterId,
    string PathId,
    string FromRealmId,
    string? ToRealmId,
    bool Success) : ISessionEvent;
