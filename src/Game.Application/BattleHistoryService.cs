using Game.Core.Definitions;
using Game.Core.Battle;
using Game.Core.Model;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 战斗历史服务。只依赖战斗模块上下文（状态 + 事件），不持有完整 GameSession。
/// </summary>
public sealed class BattleHistoryService
{
    private readonly BattleModuleContext _context;

    public BattleHistoryService(BattleModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private GameState State => _context.State;

    /// <summary>
    /// 用替换条目覆盖相同 <see cref="BattleHistoryEntry.EntryNumber"/> 的战报记录，并发布变更事件。
    /// 仅供 Dev/诊断流程使用；宿主不得直接调用 <c>GameState.SetBattleHistory</c> 修改状态。
    /// </summary>
    public void ReplaceEntry(BattleHistoryEntry replacement)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        var record = State.BattleHistory.ToRecord();
        var entries = record.Entries.ToList();
        var index = entries.FindIndex(entry => entry.EntryNumber == replacement.EntryNumber);
        if (index < 0)
        {
            throw new InvalidOperationException(
                $"Battle history entry '{replacement.EntryNumber}' was not found.");
        }

        entries[index] = replacement.ToRecord();
        State.SetBattleHistory(BattleHistoryState.Restore(record with
        {
            Entries = entries.ToArray(),
        }));
        _context.Events.Publish(new BattleHistoryChangedEvent());
    }

    public BattleHistoryEntry RecordCompletion(
        SpecialBattleRequest request,
        bool isWin,
        OrdinaryBattleVictorySettlement? settlement,
        BattleState? state = null) =>
        RecordCompletion(
            request,
            ToOutcome(isWin),
            settlement,
            state);

    /// <summary>
    /// 按 RunId 查找既有完成记录。结算日志的重试路径必须先查这里，避免历史已追加但
    /// 日志尚未标记时重复追加；返回 null 表示该 RunId 尚无完成记录。
    /// </summary>
    public BattleHistoryEntry? FindCompletion(string runId)
    {
        if (string.IsNullOrWhiteSpace(runId))
        {
            return null;
        }

        var normalizedRunId = runId.Trim();
        return State.BattleHistory.Entries.FirstOrDefault(entry =>
            string.Equals(entry.RunId, normalizedRunId, StringComparison.Ordinal) &&
            string.Equals(entry.Kind, BattleHistoryEntryKinds.Completion, StringComparison.Ordinal));
    }

    public BattleHistoryEntry RecordCompletion(
        SpecialBattleRequest request,
        string outcome,
        OrdinaryBattleVictorySettlement? settlement,
        BattleState? state = null,
        string? source = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalizedOutcome))
        {
            throw new InvalidOperationException($"Unsupported battle completion outcome '{outcome}'.");
        }

        if (settlement is not null &&
            !string.Equals(normalizedOutcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Only winning battle completions can carry ordinary victory settlement.");
        }

        var runId = EnsureRunId(request.RunId);
        var entry = State.BattleHistory.Append(
            State.Clock,
            runId,
            BattleHistoryEntryKinds.Completion,
            string.IsNullOrWhiteSpace(source) ? ResolveCompletionSource(request) : source.Trim(),
            normalizedOutcome,
            request.BattleId,
            request.SelectedCharacterIds,
            settlement: settlement is null ? null : ToHistorySettlement(settlement),
            session: state is null ? null : BattleSessionSummaryBuilder.Build(state));
        _context.Events.Publish(new BattleHistoryChangedEvent());
        return entry;
    }

    public BattleHistoryEntry RecordEncounterProjection(
        BattleEncounterBattleResult battleResult,
        BattleEncounterResultProjectionResult projection,
        string source = BattleHistorySources.Encounter)
    {
        ArgumentNullException.ThrowIfNull(battleResult);

        return RecordProjection(
            battleResult.Request,
            projection,
            battleResult.SelectedCharacterIds,
            source,
            battleResult.RunId);
    }

    public BattleHistoryEntry RecordProjection(
        BattleEncounterRequest request,
        BattleEncounterResultProjectionResult projection,
        IReadOnlyList<string>? selectedCharacterIds = null,
        string source = BattleHistorySources.Encounter,
        string? runId = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);

        var resolvedRunId = EnsureRunId(runId);
        var entry = State.BattleHistory.Append(
            State.Clock,
            resolvedRunId,
            BattleHistoryEntryKinds.EncounterProjection,
            source,
            projection.Outcome,
            request.BattleId,
            selectedCharacterIds ?? [],
            encounterId: request.EncounterId,
            projection: ToHistoryProjection(projection));
        _context.Events.Publish(new BattleHistoryChangedEvent());
        return entry;
    }

    public string CreateRunId() => State.BattleHistory.CreateRunId();

    private string EnsureRunId(string? runId) =>
        string.IsNullOrWhiteSpace(runId)
            ? CreateRunId()
            : runId.Trim();

    private static string ToOutcome(bool isWin) =>
        isWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose;

    internal static string ResolveCompletionSource(SpecialBattleRequest request) =>
        request switch
        {
            GeneratedBattleRequest => BattleHistorySources.Generated,
            ArenaBattleRequest => BattleHistorySources.Arena,
            ZhenlongqijuBattleRequest => BattleHistorySources.Zhenlongqiju,
            OrdinaryBattleRequest => BattleHistorySources.Ordinary,
            _ => BattleHistorySources.Ordinary,
        };

    private static BattleHistorySettlement ToHistorySettlement(
        OrdinaryBattleVictorySettlement settlement) =>
        new(
            settlement.ExperiencePerMember,
            settlement.Silver,
            settlement.Gold,
            settlement.Drops.Select(ToHistoryDrop).ToArray());

    private static BattleHistoryRewardDrop ToHistoryDrop(OrdinaryBattleRewardDrop drop) =>
        drop switch
        {
            OrdinaryBattleStackRewardDrop stack => new BattleHistoryRewardDrop(
                BattleHistoryRewardDropKinds.Stack,
                stack.Item.Id,
                stack.Quantity,
                Rolls: []),

            OrdinaryBattleEquipmentRewardDrop equipment => new BattleHistoryRewardDrop(
                BattleHistoryRewardDropKinds.Equipment,
                equipment.Equipment.Id,
                Quantity: 1,
                equipment.Rolls
                    .Select(static roll => new BattleHistoryEquipmentAffixRoll(
                        roll.Key,
                        FormatEquipmentAffixKind(roll.Kind)))
                    .ToArray()),

            _ => throw new InvalidOperationException(
                $"Unsupported ordinary battle reward drop type '{drop.GetType().Name}'."),
        };

    private static BattleHistoryProjection ToHistoryProjection(
        BattleEncounterResultProjectionResult projection) =>
        new(
            projection.HasProjection,
            projection.Projection?.Flow?.Type,
            projection.Projection?.Flow?.TargetId,
            projection.Projection?.JournalLog,
            projection.Projection?.Effects.Count ?? 0);

    private static string FormatEquipmentAffixKind(EquipmentRandomAffixKind kind) =>
        kind switch
        {
            EquipmentRandomAffixKind.AttackCombo => "attack_combo",
            EquipmentRandomAffixKind.DefenceCombo => "defence_combo",
            EquipmentRandomAffixKind.RandomAttribute => "random_attribute",
            EquipmentRandomAffixKind.Talent => "talent",
            EquipmentRandomAffixKind.Accuracy => "accuracy",
            EquipmentRandomAffixKind.ExternalSkillBonus => "external_skill_bonus",
            EquipmentRandomAffixKind.InternalSkillBonus => "internal_skill_bonus",
            EquipmentRandomAffixKind.FormSkillBonus => "form_skill_bonus",
            EquipmentRandomAffixKind.LegendSkillBonus => "legend_skill_bonus",
            EquipmentRandomAffixKind.CritChance => "crit_chance",
            EquipmentRandomAffixKind.CritMult => "crit_mult",
            EquipmentRandomAffixKind.Lifesteal => "lifesteal",
            EquipmentRandomAffixKind.Speed => "speed",
            EquipmentRandomAffixKind.AntiDebuff => "anti_debuff",
            EquipmentRandomAffixKind.WeaponBonus => "weapon_bonus",
            _ => throw new InvalidOperationException(
                $"Unsupported equipment affix roll kind '{kind}'."),
        };
}
