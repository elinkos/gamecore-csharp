using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Persistence;

namespace Game.Core.Model;

/// <summary>结算日志条目的生命周期状态：先登记 pending，全部本地副作用完成后再推进到 completed。</summary>
public static class BattleSettlementLedgerStatuses
{
    public const string Pending = "pending";
    public const string Completed = "completed";
}

/// <summary>结算中已抽取的装备词条；词条定义随存档序列化，保证读档后重试仍能生成同一件装备。</summary>
public sealed record BattleSettlementLedgerRewardRoll(
    string Key,
    EquipmentRandomAffixKind Kind,
    IReadOnlyList<AffixDefinition> Affixes);

/// <summary>结算中已抽取的掉落。ContentId 是稳定内容 ID，Rolls 是已确定的随机词条。</summary>
public sealed record BattleSettlementLedgerRewardDrop(
    string Kind,
    string ContentId,
    int Quantity,
    IReadOnlyList<BattleSettlementLedgerRewardRoll> Rolls);

/// <summary>一次战斗胜利的完整结算快照。抽取一次后固定，重试不得重新掷骰。</summary>
public sealed record BattleSettlementLedgerRewards(
    int ExperiencePerMember,
    int Silver,
    int Gold,
    IReadOnlyList<BattleSettlementLedgerRewardDrop> Drops);

/// <summary>首次结算时的玩家单位资源快照；读档后即使没有 BattleState 也能安全补齐 SyncPlayerResources。</summary>
public sealed record BattleSettlementLedgerPlayerResource(
    string CharacterId,
    int Hp,
    int Mp);

/// <summary>
/// RunId 级本地结算日志条目。字段记录每个副作用阶段的完成事实，使部分失败重试和读档恢复
/// 都只补齐缺失阶段，不重复发放经验/货币/掉落/历史/outbox。
/// </summary>
public sealed class BattleSettlementLedgerEntry
{
    private readonly List<string> _appliedExperienceCharacterIds = [];
    private readonly List<string> _rewardCharacterIds = [];
    private readonly List<BattleSettlementLedgerPlayerResource> _playerResources = [];
    private readonly List<string> _selectedCharacterIds = [];

    internal BattleSettlementLedgerEntry(
        string runId,
        string battleId,
        string outcome,
        string status,
        BattleSettlementLedgerRewards? rewards,
        bool rewardsFinalized,
        string source,
        bool resourcesSynced,
        bool experienceApplied,
        IEnumerable<string> appliedExperienceCharacterIds,
        bool currencyApplied,
        int appliedDropCount,
        bool rewardsApplied,
        bool historyRecorded,
        long? historyEntryNumber,
        bool outboxEnqueued,
        bool hasSettlementContext,
        IEnumerable<string> rewardCharacterIds,
        IEnumerable<BattleSettlementLedgerPlayerResource> playerResources,
        IEnumerable<string> selectedCharacterIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (appliedDropCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appliedDropCount));
        }

        RunId = runId.Trim();
        BattleId = battleId.Trim();
        Outcome = outcome.Trim();
        Status = status.Trim();
        Rewards = rewards;
        // 有奖励快照必然已经完成“抽一次并固定”，即使旧记录漏写标记也不能再次掷骰。
        // 胜利且已有完成历史也说明奖励阶段已经走完：历史只会在副作用完成后追加。
        RewardsFinalized = rewardsFinalized ||
                           rewards is not null ||
                           (historyRecorded &&
                            string.Equals(outcome.Trim(), BattleResultProjectionOutcomes.Win, StringComparison.OrdinalIgnoreCase));
        Source = source.Trim();
        ResourcesSynced = resourcesSynced;
        ExperienceApplied = experienceApplied;
        _appliedExperienceCharacterIds.AddRange(
            appliedExperienceCharacterIds
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id.Trim())
                .Distinct(StringComparer.Ordinal));
        CurrencyApplied = currencyApplied;
        AppliedDropCount = appliedDropCount;
        RewardsApplied = rewardsApplied;
        HistoryRecorded = historyRecorded;
        HistoryEntryNumber = historyEntryNumber;
        OutboxEnqueued = outboxEnqueued;
        HasSettlementContext = hasSettlementContext;
        _rewardCharacterIds.AddRange(
            rewardCharacterIds
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id.Trim())
                .Distinct(StringComparer.Ordinal));
        _playerResources.AddRange(
            playerResources
                .Where(static resource => !string.IsNullOrWhiteSpace(resource.CharacterId))
                .GroupBy(static resource => resource.CharacterId.Trim(), StringComparer.Ordinal)
                .Select(static group => group.Last() with { CharacterId = group.Key }));
        _selectedCharacterIds.AddRange(
            selectedCharacterIds
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id.Trim())
                .Distinct(StringComparer.Ordinal));
    }

    public string RunId { get; }

    public string BattleId { get; }

    /// <summary>首次结算时确定的结果；同 RunId 的后续请求必须与它一致。</summary>
    public string Outcome { get; }

    public string Status { get; private set; }

    public BattleSettlementLedgerRewards? Rewards { get; private set; }

    /// <summary>
    /// 奖励是否已经“固定”：胜利时必须先抽一次并落盘；历史认领且本地无奖励快照时也会置为 true，
    /// 表示该 RunId 不再允许重新抽取/补发奖励（Rewards 仍可为 null）。
    /// </summary>
    public bool RewardsFinalized { get; private set; }

    /// <summary>首次结算来源（ordinary/generated/arena/zhenlongqiju），读档恢复写历史时保持原来源。</summary>
    public string Source { get; }

    public bool ResourcesSynced { get; private set; }

    public bool ExperienceApplied { get; private set; }

    public IReadOnlyList<string> AppliedExperienceCharacterIds => _appliedExperienceCharacterIds;

    public bool CurrencyApplied { get; private set; }

    public int AppliedDropCount { get; private set; }

    public bool RewardsApplied { get; private set; }

    public bool HistoryRecorded { get; private set; }

    public long? HistoryEntryNumber { get; private set; }

    public bool OutboxEnqueued { get; private set; }

    /// <summary>是否已保存首次结算上下文。旧/损坏日志为 false 时不能安全重放副作用。</summary>
    public bool HasSettlementContext { get; private set; }

    /// <summary>首次结算时参与经验分配的队伍角色；重试/读档恢复不再依赖 BattleState。</summary>
    public IReadOnlyList<string> RewardCharacterIds => _rewardCharacterIds;

    /// <summary>首次结算时的玩家单位 HP/MP 快照；重试/读档恢复不再依赖 BattleState。</summary>
    public IReadOnlyList<BattleSettlementLedgerPlayerResource> PlayerResources => _playerResources;

    /// <summary>首次结算时的出战角色顺序；读档恢复时用于校验请求一致性。</summary>
    public IReadOnlyList<string> SelectedCharacterIds => _selectedCharacterIds;

    public void EnsureSettlementContext(
        IEnumerable<string> rewardCharacterIds,
        IEnumerable<BattleSettlementLedgerPlayerResource> playerResources,
        IEnumerable<string>? selectedCharacterIds = null)
    {
        ArgumentNullException.ThrowIfNull(rewardCharacterIds);
        ArgumentNullException.ThrowIfNull(playerResources);
        if (HasSettlementContext)
        {
            return;
        }

        _rewardCharacterIds.AddRange(
            rewardCharacterIds
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id.Trim())
                .Distinct(StringComparer.Ordinal));
        _playerResources.AddRange(
            playerResources
                .Where(static resource => !string.IsNullOrWhiteSpace(resource.CharacterId))
                .GroupBy(static resource => resource.CharacterId.Trim(), StringComparer.Ordinal)
                .Select(static group => group.Last() with { CharacterId = group.Key }));
        _selectedCharacterIds.AddRange(
            (selectedCharacterIds ?? [])
                .Where(static id => !string.IsNullOrWhiteSpace(id))
                .Select(static id => id.Trim())
                .Distinct(StringComparer.Ordinal));
        HasSettlementContext = true;
    }

    public void SetRewards(BattleSettlementLedgerRewards rewards)
    {
        ArgumentNullException.ThrowIfNull(rewards);
        if (RewardsFinalized)
        {
            throw new InvalidOperationException(
                $"Settlement rewards for run '{RunId}' are already fixed.");
        }

        Rewards = rewards;
        RewardsFinalized = true;
    }

    /// <summary>
    /// 标记该 RunId 不再产生奖励（非胜利结果，或历史已认领且本地没有奖励快照）。
    /// 与 <see cref="SetRewards"/> 互斥；后续重试/读档恢复不得重新 Preview 或补发。
    /// </summary>
    public void MarkRewardsFinalized()
    {
        if (Rewards is not null)
        {
            throw new InvalidOperationException(
                $"Settlement rewards for run '{RunId}' already exist and cannot be finalized as empty.");
        }

        RewardsFinalized = true;
    }

    public void MarkResourcesSynced() => ResourcesSynced = true;

    public void MarkExperienceApplied(string characterId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(characterId);
        var normalized = characterId.Trim();
        if (!_appliedExperienceCharacterIds.Contains(normalized, StringComparer.Ordinal))
        {
            _appliedExperienceCharacterIds.Add(normalized);
        }
    }

    public bool HasExperienceApplied(string characterId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(characterId);
        return _appliedExperienceCharacterIds.Contains(characterId.Trim(), StringComparer.Ordinal);
    }

    public void MarkExperienceComplete() => ExperienceApplied = true;

    public void MarkCurrencyApplied() => CurrencyApplied = true;

    public void MarkDropApplied(int appliedCount)
    {
        if (appliedCount < AppliedDropCount)
        {
            throw new ArgumentOutOfRangeException(nameof(appliedCount));
        }

        AppliedDropCount = appliedCount;
    }

    /// <summary>
    /// 当历史条目已经存在、但本地日志缺失或被清理时，采用历史条目作为既成事实：
    /// 历史只会在所有本地副作用完成后写入，因此不能再次发放经验/货币/掉落。
    /// </summary>
    public void MarkAllSideEffectsComplete(int dropCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(dropCount);
        RewardsFinalized = true;
        ResourcesSynced = true;
        ExperienceApplied = true;
        CurrencyApplied = true;
        AppliedDropCount = Math.Max(AppliedDropCount, dropCount);
        RewardsApplied = true;
    }

    public void MarkRewardsApplied() => RewardsApplied = true;

    public void MarkHistoryRecorded(long entryNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(entryNumber, 1);
        if (HistoryEntryNumber is { } existing && existing != entryNumber)
        {
            throw new InvalidOperationException(
                $"Run '{RunId}' already references history entry {existing}, not {entryNumber}.");
        }

        HistoryEntryNumber = entryNumber;
        HistoryRecorded = true;
    }

    public void MarkOutboxEnqueued() => OutboxEnqueued = true;

    public void MarkCompleted() => Status = BattleSettlementLedgerStatuses.Completed;

    internal BattleSettlementLedgerEntryRecord ToRecord() =>
        new(
            RunId,
            BattleId,
            Outcome,
            Status,
            Rewards is null
                ? null
                : new BattleSettlementLedgerRewardsRecord(
                    Rewards.ExperiencePerMember,
                    Rewards.Silver,
                    Rewards.Gold,
                    Rewards.Drops.Select(static drop => new BattleSettlementLedgerRewardDropRecord(
                        drop.Kind,
                        drop.ContentId,
                        drop.Quantity,
                        drop.Rolls.Select(static roll => new BattleSettlementLedgerRewardRollRecord(
                            roll.Key,
                            roll.Kind,
                            roll.Affixes.ToArray())).ToArray())).ToArray()),
            ResourcesSynced,
            ExperienceApplied,
            _appliedExperienceCharacterIds.ToArray(),
            CurrencyApplied,
            AppliedDropCount,
            RewardsApplied,
            HistoryRecorded,
            HistoryEntryNumber,
            OutboxEnqueued,
            HasSettlementContext,
            _rewardCharacterIds.ToArray(),
            _playerResources.Select(static resource => new BattleSettlementLedgerPlayerResourceRecord(
                resource.CharacterId,
                resource.Hp,
                resource.Mp)).ToArray(),
            _selectedCharacterIds.ToArray(),
            RewardsFinalized,
            Source);

    internal static BattleSettlementLedgerEntry Restore(BattleSettlementLedgerEntryRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new BattleSettlementLedgerEntry(
            record.RunId,
            record.BattleId,
            record.Outcome,
            record.Status,
            record.Rewards is null
                ? null
                : new BattleSettlementLedgerRewards(
                    record.Rewards.ExperiencePerMember,
                    record.Rewards.Silver,
                    record.Rewards.Gold,
                    (record.Rewards.Drops ?? []).Select(static drop => new BattleSettlementLedgerRewardDrop(
                        drop.Kind,
                        drop.ContentId,
                        drop.Quantity,
                        (drop.Rolls ?? []).Select(static roll => new BattleSettlementLedgerRewardRoll(
                            roll.Key,
                            roll.Kind,
                            roll.Affixes ?? [])).ToArray())).ToArray()),
            record.RewardsFinalized,
            string.IsNullOrWhiteSpace(record.Source) ? BattleHistorySources.Ordinary : record.Source,
            record.ResourcesSynced,
            record.ExperienceApplied,
            record.AppliedExperienceCharacterIds ?? [],
            record.CurrencyApplied,
            record.AppliedDropCount,
            record.RewardsApplied,
            record.HistoryRecorded,
            record.HistoryEntryNumber,
            record.OutboxEnqueued,
            record.HasSettlementContext,
            record.RewardCharacterIds ?? [],
            (record.PlayerResources ?? []).Select(static resource => new BattleSettlementLedgerPlayerResource(
                resource.CharacterId,
                resource.Hp,
                resource.Mp)),
            record.SelectedCharacterIds ?? []);
    }
}

/// <summary>GameState 上的 RunId 结算日志。条目按首次结算顺序保存，读档后顺序稳定。</summary>
public sealed class BattleSettlementLedgerState
{
    private readonly List<BattleSettlementLedgerEntry> _entries = [];

    public IReadOnlyList<BattleSettlementLedgerEntry> Entries => _entries;

    public static BattleSettlementLedgerState Restore(BattleSettlementLedgerRecord? record)
    {
        var state = new BattleSettlementLedgerState();
        if (record is null)
        {
            return state;
        }

        foreach (var entry in record.Entries ?? [])
        {
            state._entries.Add(BattleSettlementLedgerEntry.Restore(entry));
        }

        return state;
    }

    public BattleSettlementLedgerEntry? Find(string runId)
    {
        if (string.IsNullOrWhiteSpace(runId))
        {
            return null;
        }

        var normalized = runId.Trim();
        return _entries.FirstOrDefault(entry =>
            string.Equals(entry.RunId, normalized, StringComparison.Ordinal));
    }

    /// <summary>
    /// 取得或登记 RunId 结算条目。同 RunId 不同战斗或不同结果属于冲突，必须显式拒绝，
    /// 不能把第二次结果覆盖到第一次已经发放的奖励上。
    /// </summary>
    public BattleSettlementLedgerEntry GetOrCreate(
        string runId,
        string battleId,
        string outcome,
        string? source = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        var normalizedRunId = runId.Trim();
        var normalizedBattleId = battleId.Trim();
        var normalizedOutcome = outcome.Trim();
        var normalizedSource = string.IsNullOrWhiteSpace(source)
            ? BattleHistorySources.Ordinary
            : source.Trim();
        if (Find(normalizedRunId) is { } existing)
        {
            if (!string.Equals(existing.BattleId, normalizedBattleId, StringComparison.Ordinal) ||
                !string.Equals(existing.Outcome, normalizedOutcome, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"[battle_settlement_conflict] Run '{normalizedRunId}' was already settled as " +
                    $"battle '{existing.BattleId}' outcome '{existing.Outcome}'; requested " +
                    $"battle '{normalizedBattleId}' outcome '{normalizedOutcome}'.");
            }

            return existing;
        }

        var entry = new BattleSettlementLedgerEntry(
            normalizedRunId,
            normalizedBattleId,
            normalizedOutcome,
            BattleSettlementLedgerStatuses.Pending,
            rewards: null,
            rewardsFinalized: false,
            source: normalizedSource,
            resourcesSynced: false,
            experienceApplied: false,
            appliedExperienceCharacterIds: [],
            currencyApplied: false,
            appliedDropCount: 0,
            rewardsApplied: false,
            historyRecorded: false,
            historyEntryNumber: null,
            outboxEnqueued: false,
            hasSettlementContext: false,
            rewardCharacterIds: [],
            playerResources: [],
            selectedCharacterIds: []);
        _entries.Add(entry);
        return entry;
    }

    public BattleSettlementLedgerRecord ToRecord() =>
        new(_entries.Select(static entry => entry.ToRecord()).ToArray());
}
