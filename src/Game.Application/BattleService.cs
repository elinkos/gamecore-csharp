using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Model.Skills;
using Game.Foundation.Engine;

namespace Game.Application;

public sealed class BattleService
{
    private readonly GameSession _session;
    private readonly IRandomService _randomService;

    public BattleService(GameSession session, IRandomService randomService)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(randomService);
        _session = session;
        _randomService = randomService;
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;
    private CharacterService CharacterService => _session.CharacterService;
    private int PlayerTeam => _session.Config.BattlePlayerTeam;
    private GameConfig Config => _session.Config;

    public BattleState BuildBattleState(SpecialBattleRequest request, int? randomSeed = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request is GeneratedBattleRequest generated)
        {
            return BuildBattleState(generated.Battle, generated.SelectedCharacterIds, randomSeed);
        }

        var battle = ContentRepository.GetBattle(request.BattleId);
        return request switch
        {
            OrdinaryBattleRequest ordinary => BuildBattleState(battle, ordinary.SelectedCharacterIds, randomSeed),
            ArenaBattleRequest arena => BuildArenaBattleState(battle, arena.SelectedCharacterIds, arena.HardLevel, randomSeed),
            ZhenlongqijuBattleRequest zhenlongqiju => BuildZhenlongqijuBattleState(
                battle,
                zhenlongqiju.SelectedCharacterIds,
                zhenlongqiju.Level,
                randomSeed),
            _ => throw new InvalidOperationException(
                $"Unsupported special battle request type '{request.GetType().Name}'."),
        };
    }

    public BattleState BuildBattleState(
        string battleId,
        IReadOnlyList<string> selectedCharacterIds,
        int? randomSeed = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        return BuildBattleState(ContentRepository.GetBattle(battleId), selectedCharacterIds, randomSeed);
    }

    public BattleState BuildArenaBattleState(
        BattleDefinition battle,
        IReadOnlyList<string> selectedCharacterIds,
        int hardLevel,
        int? randomSeed = null)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(selectedCharacterIds);
        ArgumentOutOfRangeException.ThrowIfLessThan(hardLevel, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hardLevel, 6);

        return BuildBattleStateCore(
            battle,
            selectedCharacterIds,
            (participant, index, slotCharacters, tempFactory, random) =>
                participant.Team == PlayerTeam
                    ? ResolveParticipantCharacter(participant, index, slotCharacters, tempFactory)
                    : CreateArenaOpponentCharacter(hardLevel, index, tempFactory, random),
            (_, index, tempFactory, random) =>
                CreateArenaOpponentCharacter(hardLevel, index + battle.Participants.Count, tempFactory, random),
            randomSeed);
    }

    public BattleState BuildZhenlongqijuBattleState(
        BattleDefinition battle,
        IReadOnlyList<string> selectedCharacterIds,
        int level,
        int? randomSeed = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);

        var state = BuildBattleState(battle, selectedCharacterIds, randomSeed);
        foreach (var enemyUnit in state.Units.Where(unit => unit.Team != PlayerTeam))
        {
            PowerUpZhenlongqijuEnemy(enemyUnit.Character, level, state.Random);
        }

        return state;
    }

    public BattleState BuildBattleState(
        BattleDefinition battle,
        IReadOnlyList<string> selectedCharacterIds,
        int? randomSeed = null)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(selectedCharacterIds);

        return BuildBattleStateCore(
            battle,
            selectedCharacterIds,
            (participant, index, slots, factory, _) => ResolveParticipantCharacter(participant, index, slots, factory),
            CreateRandomParticipantCharacter,
            randomSeed);
    }

    public OrdinaryBattleVictorySettlement PreviewVictorySettlement(
        BattleState state,
        SpecialBattleRequest request)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(request);

        return request switch
        {
            ZhenlongqijuBattleRequest zhenlongqiju =>
                PreviewZhenlongqijuVictorySettlement(state, zhenlongqiju.Level),
            _ => PreviewOrdinaryVictorySettlement(state),
        };
    }

    public BattleCompletionPreview EvaluateCompletion(BattleState state, bool? forcedResult = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        return EvaluateCompletion(null, state, forcedResult);
    }

    public BattleCompletionPreview EvaluateCompletion(
        BattleDefinition? battle,
        BattleState state,
        bool? forcedResult = null)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.IsEnded)
        {
            return new BattleCompletionPreview(IsCompleted: true, state.Outcome!);
        }

        if (forcedResult is { } result)
        {
            return new BattleCompletionPreview(IsCompleted: true, result);
        }

        if (battle?.Completion is { } completion)
        {
            var evaluation = BattleCompletionEvaluator.Evaluate(completion, state, PlayerTeam);
            if (evaluation.IsCompleted)
            {
                return new BattleCompletionPreview(evaluation.IsCompleted, evaluation.Outcome);
            }
        }

        var playerAlive = state.Units.Any(unit => unit.Team == PlayerTeam && unit.IsAlive);
        var enemyAlive = state.Units.Any(unit => unit.Team != PlayerTeam && unit.IsAlive);
        return playerAlive && enemyAlive
            ? new BattleCompletionPreview(IsCompleted: false, IsWin: false)
            : new BattleCompletionPreview(IsCompleted: true, playerAlive);
    }

    public BattleCompletionResult CompleteBattle(
        BattleState state,
        SpecialBattleRequest request,
        bool isWin) =>
        CompleteBattle(
            state,
            request,
            isWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose);

    public BattleCompletionResult CompleteBattle(
        BattleState state,
        SpecialBattleRequest request,
        string outcome)
    {
        ArgumentNullException.ThrowIfNull(state);
        return CompleteBattleCore(state, request, outcome);
    }

    /// <summary>
    /// 读档恢复入口：不要求重新构造 BattleState，只用日志中已固定的奖励和首次结算上下文
    /// 补齐缺失阶段。适用于进程重启后历史已写入、但 outbox 或其它阶段未完成的日志。
    /// </summary>
    public BattleCompletionResult ResumeBattle(SpecialBattleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var runId = request.RunId?.Trim();
        if (string.IsNullOrWhiteSpace(runId))
        {
            throw new InvalidOperationException("[battle_settlement_missing] Resume requires a RunId.");
        }

        var ledgerEntry = State.BattleSettlementLedger.Find(runId)
            ?? throw new InvalidOperationException(
                $"[battle_settlement_missing] No settlement ledger entry for run '{runId}'.");

        if (ledgerEntry.SelectedCharacterIds.Count > 0 &&
            !ledgerEntry.SelectedCharacterIds.SequenceEqual(request.SelectedCharacterIds, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"[battle_settlement_conflict] Run '{runId}' was settled with selected characters " +
                $"'{string.Join(",", ledgerEntry.SelectedCharacterIds)}'; resume request has " +
                $"'{string.Join(",", request.SelectedCharacterIds)}'.");
        }

        var resumedRequest = string.Equals(request.RunId, runId, StringComparison.Ordinal)
            ? request
            : request with { RunId = runId };
        return CompleteBattleCore(state: null, resumedRequest, ledgerEntry.Outcome);
    }

    /// <summary>
    /// 生产读档恢复入口：只依赖已持久化的日志条目，不需要原始 BattleState 或请求子类型。
    /// 历史来源取自相邻的 <see cref="BattleSettlementLedgerEntry.Source"/>，保证恢复后历史来源不漂移。
    /// </summary>
    internal BattleCompletionResult ResumeBattle(BattleSettlementLedgerEntry ledgerEntry)
    {
        ArgumentNullException.ThrowIfNull(ledgerEntry);
        var request = new OrdinaryBattleRequest(ledgerEntry.BattleId, ledgerEntry.SelectedCharacterIds)
        {
            RunId = ledgerEntry.RunId,
        };
        return CompleteBattleCore(state: null, request, ledgerEntry.Outcome);
    }

    private BattleCompletionResult CompleteBattleCore(
        BattleState? state,
        SpecialBattleRequest request,
        string outcome)
    {
        ArgumentNullException.ThrowIfNull(request);
        var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalizedOutcome))
        {
            throw new InvalidOperationException($"Unsupported battle completion outcome '{outcome}'.");
        }

        var runId = string.IsNullOrWhiteSpace(request.RunId)
            ? CreateRunId()
            : request.RunId.Trim();
        var settledRequest = string.Equals(request.RunId, runId, StringComparison.Ordinal)
            ? request
            : request with { RunId = runId };

        // RunId 是本地结算日志的幂等键：同 RunId 的第一次结果固定，后续同结果请求
        // 只补齐未完成的副作用阶段，不同结果直接冲突。
        var ledgerEntry = State.BattleSettlementLedger.GetOrCreate(
            runId,
            request.BattleId,
            normalizedOutcome,
            BattleHistoryService.ResolveCompletionSource(request));

        if (state is not null)
        {
            EnsureSettlementContext(state, request, ledgerEntry);
        }

        // 历史里已有完成条目而本地日志缺失/被清理时，历史是既成事实：先认领历史，
        // 绝不能先应用奖励再发现历史，导致经验/货币/掉落重复发放。
        if (ledgerEntry.HistoryRecorded is false &&
            _session.BattleHistoryService.FindCompletion(ledgerEntry.RunId) is { } existingCompletion)
        {
            if (!string.Equals(existingCompletion.BattleId, ledgerEntry.BattleId, StringComparison.Ordinal) ||
                !string.Equals(existingCompletion.Outcome, ledgerEntry.Outcome, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"[battle_settlement_conflict] Run '{ledgerEntry.RunId}' already has completion " +
                    $"history battle '{existingCompletion.BattleId}' outcome '{existingCompletion.Outcome}'; " +
                    $"requested battle '{ledgerEntry.BattleId}' outcome '{ledgerEntry.Outcome}'.");
            }

            // 历史只会在所有本地副作用完成后追加，因此认领历史等价于“全部副作用已落地”。
            // MarkAllSideEffectsComplete 同时固定 RewardsFinalized：即使后续 outbox 入队抛异常，
            // 重试也绝不能重新 PreviewVictorySettlement 或从 AppliedDropCount=0 重放掉落。
            ledgerEntry.MarkAllSideEffectsComplete(ledgerEntry.Rewards?.Drops.Count ?? 0);
            ledgerEntry.MarkHistoryRecorded(existingCompletion.EntryNumber);
            var existingSettlement = ledgerEntry.Rewards is null
                ? null
                : ToDomainSettlement(ledgerEntry.Rewards);
            EnsureOutbox(ledgerEntry);
            ledgerEntry.MarkCompleted();
            return new BattleCompletionResult(
                ledgerEntry.Outcome,
                existingSettlement,
                existingCompletion)
            {
                // Rewards=null 表示本地没有可重放的奖励快照；奖励已由历史完成，
                // 结果语义是 SettledByHistory，而不是“这场胜利没有奖励”。
                SettlementAdoptedFromHistory = ledgerEntry.Rewards is null,
            };
        }

        if (!ledgerEntry.RewardsFinalized)
        {
            if (string.Equals(normalizedOutcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal))
            {
                if (state is null)
                {
                    throw new InvalidOperationException(
                        $"[battle_settlement_context_missing] Run '{runId}' has no fixed victory rewards; " +
                        "resume requires the original BattleState for the first reward roll.");
                }

                // 抽取一次后固定到日志；部分失败重试不得重新掷骰或重新抽取掉落。
                ledgerEntry.SetRewards(ToLedgerRewards(PreviewVictorySettlement(state, request)));
            }
            else
            {
                // 非胜利结果永远没有胜利结算；再次恢复时不得因为 Rewards=null 而误走抽奖分支。
                ledgerEntry.MarkRewardsFinalized();
            }
        }

        if (string.Equals(normalizedOutcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal) &&
            ledgerEntry.Rewards is null &&
            ledgerEntry.RewardsFinalized &&
            ledgerEntry.HistoryRecorded is false)
        {
            // 胜利 + 奖励已固定为空 + 没有完成历史：这不是可恢复状态，只能是损坏/被篡改的日志。
            // 若放行会伪造一条零奖励历史并静默吞掉真实奖励，因此必须拒绝。
            throw new InvalidOperationException(
                $"[battle_settlement_rewards_missing] Run '{runId}' is a winning settlement finalized " +
                "without rewards and without completion history; refusing to fabricate a zero-reward result.");
        }

        ApplySettlementSideEffects(ledgerEntry);
        var historyEntry = EnsureCompletionHistory(settledRequest, ledgerEntry, state);
        EnsureOutbox(ledgerEntry);
        ledgerEntry.MarkCompleted();

        return new BattleCompletionResult(
            ledgerEntry.Outcome,
            ledgerEntry.Rewards is null ? null : ToDomainSettlement(ledgerEntry.Rewards),
            historyEntry)
        {
            // 历史认领后若在 outbox 等阶段失败，重试会走通用补齐路径；
            // 只要胜利奖励被固定为“无本地快照”，结果语义仍是 SettledByHistory。
            SettlementAdoptedFromHistory = ledgerEntry.Rewards is null &&
                                            ledgerEntry.RewardsFinalized &&
                                            ledgerEntry.HistoryRecorded,
        };
    }

    private void EnsureSettlementContext(
        BattleState state,
        SpecialBattleRequest request,
        BattleSettlementLedgerEntry ledgerEntry)
    {
        if (ledgerEntry.HasSettlementContext)
        {
            return;
        }

        var resourceSnapshots = state.Units
            .Where(unit => unit.Team == PlayerTeam && State.Party.ContainsMember(unit.Character.Id))
            .Select(unit => new BattleSettlementLedgerPlayerResource(
                unit.Character.Id,
                unit.Hp,
                unit.Mp))
            .ToArray();
        ledgerEntry.EnsureSettlementContext(
            GetRewardEligiblePlayerUnits(state).Select(unit => unit.Character.Id).ToArray(),
            resourceSnapshots,
            request.SelectedCharacterIds);
    }

    public string CreateRunId() => _session.BattleHistoryService.CreateRunId();

    private void ApplySettlementSideEffects(BattleSettlementLedgerEntry ledgerEntry)
    {
        // 副作用原子边界（不使用通用事务框架）：
        // 1. 每个阶段先把“已执行”事实写入日志，再发布事件；事件抛异常时事件已经无法回滚，
        //    重试必须根据日志跳过已落地阶段，绝不能重放。
        // 2. 经验按角色逐个标记再发放；货币先做溢出预检、再同时加银/金、再标记、最后发事件；
        //    掉落按件标记，事件在所有掉落完成后统一发布。
        // 3. 历史/outbox 同样是“先追加事实、后发事件”，重试按 RunId 查找既有事实并补标记。
        if (!ledgerEntry.ResourcesSynced)
        {
            SyncPlayerResources(ledgerEntry);
            ledgerEntry.MarkResourcesSynced();
        }

        if (ledgerEntry.Rewards is { } fixedRewards)
        {
            ResolveLedgerAffixes(fixedRewards);
        }

        if (ledgerEntry.Rewards is not { } rewards)
        {
            if (!ledgerEntry.RewardsApplied)
            {
                ledgerEntry.MarkRewardsApplied();
            }

            return;
        }

        if (!ledgerEntry.ExperienceApplied)
        {
            // 旧 v45 日志可能 ResourcesSynced=true 但 HasSettlementContext=false、RewardCharacterIds 为空。
            // 此时静默 MarkExperienceComplete 会吞掉经验；必须结构化拒绝，交由读档诊断/人工处理。
            if (rewards.ExperiencePerMember > 0 &&
                (!ledgerEntry.HasSettlementContext || ledgerEntry.RewardCharacterIds.Count == 0))
            {
                throw new InvalidOperationException(
                    $"[battle_settlement_context_missing] Run '{ledgerEntry.RunId}' has " +
                    $"{rewards.ExperiencePerMember} experience per member but no persisted reward character ids " +
                    $"(HasSettlementContext={ledgerEntry.HasSettlementContext}); refusing to mark experience applied.");
            }

            if (rewards.ExperiencePerMember > 0)
            {
                // 先验证奖励角色仍在队伍中，再开始逐角色标记；否则 GainExperience 抛异常时
                // 该角色已被标记为“已发经验”，重试会永久跳过，造成静默丢失经验。
                foreach (var characterId in ledgerEntry.RewardCharacterIds)
                {
                    if (!State.Party.ContainsMember(characterId))
                    {
                        throw new InvalidOperationException(
                            $"[battle_settlement_context_missing] Run '{ledgerEntry.RunId}' reward character " +
                            $"'{characterId}' is not in the current party; refusing to mark experience applied.");
                    }
                }
            }

            foreach (var characterId in ledgerEntry.RewardCharacterIds)
            {
                if (ledgerEntry.HasExperienceApplied(characterId))
                {
                    continue;
                }

                // 先记日志再发经验/事件：GainExperience 会在发放后发布 CharacterChanged/LeveledUp，
                // 订阅者抛异常时经验已经落地；重试必须跳过该角色而不是再加一次。
                ledgerEntry.MarkExperienceApplied(characterId);
                CharacterService.GainExperience(characterId, rewards.ExperiencePerMember);
            }

            ledgerEntry.MarkExperienceComplete();
        }

        if (!ledgerEntry.CurrencyApplied)
        {
            if (rewards.Silver > 0 || rewards.Gold > 0)
            {
                // 先预检两笔加法都不会溢出，避免“银两已加、金币溢出”造成无法回滚的半阶段；
                // 预检通过后两次赋值不会失败，随后立刻记日志，最后才发布事件。
                _ = checked(State.Currency.Silver + rewards.Silver);
                _ = checked(State.Currency.Gold + rewards.Gold);
                State.Currency.AddSilver(rewards.Silver);
                State.Currency.AddGold(rewards.Gold);
                // 先记日志再发事件：事件订阅者抛异常时，重试不会重复加货币。
                ledgerEntry.MarkCurrencyApplied();
                _session.Events.Publish(new CurrencyChangedEvent());
            }
            else
            {
                ledgerEntry.MarkCurrencyApplied();
            }
        }

        if (ledgerEntry.AppliedDropCount < rewards.Drops.Count)
        {
            for (var index = ledgerEntry.AppliedDropCount; index < rewards.Drops.Count; index++)
            {
                ApplyLedgerDrop(rewards.Drops[index]);
                ledgerEntry.MarkDropApplied(index + 1);
            }

            _session.Events.Publish(new InventoryChangedEvent());
        }

        if (!ledgerEntry.RewardsApplied)
        {
            ledgerEntry.MarkRewardsApplied();
        }
    }

    private BattleHistoryEntry EnsureCompletionHistory(
        SpecialBattleRequest request,
        BattleSettlementLedgerEntry ledgerEntry,
        BattleState? state)
    {
        if (_session.BattleHistoryService.FindCompletion(ledgerEntry.RunId) is { } existing)
        {
            if (!string.Equals(existing.BattleId, ledgerEntry.BattleId, StringComparison.Ordinal) ||
                !string.Equals(existing.Outcome, ledgerEntry.Outcome, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"[battle_settlement_conflict] Run '{ledgerEntry.RunId}' already has completion " +
                    $"history battle '{existing.BattleId}' outcome '{existing.Outcome}'; ledger battle " +
                    $"'{ledgerEntry.BattleId}' outcome '{ledgerEntry.Outcome}'.");
            }

            ledgerEntry.MarkHistoryRecorded(existing.EntryNumber);
            return existing;
        }

        var settlement = ledgerEntry.Rewards is null
            ? null
            : ToDomainSettlement(ledgerEntry.Rewards);
        var created = _session.BattleHistoryService.RecordCompletion(
            request,
            ledgerEntry.Outcome,
            settlement,
            state: state,
            source: ledgerEntry.Source);
        ledgerEntry.MarkHistoryRecorded(created.EntryNumber);
        return created;
    }

    private void EnsureOutbox(BattleSettlementLedgerEntry ledgerEntry)
    {
        if (ledgerEntry.OutboxEnqueued)
        {
            return;
        }

        // outbox 是结算完成条件之一：入队失败必须向调用方暴露并保留 Pending，
        // 不能吞掉异常后仍把日志标记为 Completed。重试时历史已存在，Enqueue 会按 RunId 去重。
        _session.OnlineBattleReportQueueService.Enqueue(ledgerEntry.RunId);
        ledgerEntry.MarkOutboxEnqueued();
    }

    private static BattleSettlementLedgerRewards ToLedgerRewards(
        OrdinaryBattleVictorySettlement settlement)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        return new BattleSettlementLedgerRewards(
            settlement.ExperiencePerMember,
            settlement.Silver,
            settlement.Gold,
            settlement.Drops.Select(static drop => drop switch
            {
                OrdinaryBattleStackRewardDrop stack => new BattleSettlementLedgerRewardDrop(
                    BattleHistoryRewardDropKinds.Stack,
                    stack.Item.Id,
                    stack.Quantity,
                    []),
                OrdinaryBattleEquipmentRewardDrop equipment => new BattleSettlementLedgerRewardDrop(
                    BattleHistoryRewardDropKinds.Equipment,
                    equipment.Equipment.Id,
                    Quantity: 1,
                    equipment.Rolls.Select(static roll => new BattleSettlementLedgerRewardRoll(
                        roll.Key,
                        roll.Kind,
                        roll.Affixes.ToArray())).ToArray()),
                _ => throw new InvalidOperationException(
                    $"Unsupported ordinary battle reward drop type '{drop.GetType().Name}'."),
            }).ToArray());
    }

    private OrdinaryBattleVictorySettlement ToDomainSettlement(
        BattleSettlementLedgerRewards rewards)
    {
        ArgumentNullException.ThrowIfNull(rewards);
        ResolveLedgerAffixes(rewards);
        return new OrdinaryBattleVictorySettlement(
            rewards.ExperiencePerMember,
            rewards.Silver,
            rewards.Gold,
            rewards.Drops.Select<BattleSettlementLedgerRewardDrop, OrdinaryBattleRewardDrop>(drop => drop.Kind switch
            {
                BattleHistoryRewardDropKinds.Stack => new OrdinaryBattleStackRewardDrop(
                    ContentRepository.GetItem(drop.ContentId),
                    drop.Quantity),
                BattleHistoryRewardDropKinds.Equipment => new OrdinaryBattleEquipmentRewardDrop(
                    ContentRepository.GetEquipment(drop.ContentId),
                    drop.Rolls.Select(static roll => new GeneratedEquipmentAffixRoll(
                        roll.Key,
                        roll.Kind,
                        roll.Affixes)).ToArray()),
                _ => throw new InvalidOperationException(
                    $"Unsupported battle settlement reward drop kind '{drop.Kind}'."),
            }).ToArray());
    }

    private void ResolveLedgerAffixes(BattleSettlementLedgerRewards rewards)
    {
        foreach (var affix in rewards.Drops.SelectMany(static drop => drop.Rolls).SelectMany(static roll => roll.Affixes))
        {
            // GrantTalentAffix.Talent 标记为 JsonIgnore；读档后必须经内容库重新解析，
            // 否则装备生成/天赋解析会解引用 null。
            affix.Resolve(ContentRepository);
        }
    }

    private void ApplyLedgerDrop(BattleSettlementLedgerRewardDrop drop)
    {
        switch (drop.Kind)
        {
            case BattleHistoryRewardDropKinds.Stack:
                State.Inventory.AddItem(ContentRepository.GetItem(drop.ContentId), drop.Quantity);
                return;

            case BattleHistoryRewardDropKinds.Equipment:
                var equipmentDefinition = ContentRepository.GetEquipment(drop.ContentId);
                var extraAffixes = drop.Rolls
                    .SelectMany(static roll => roll.Affixes)
                    .ToArray();
                var equipmentInstance = State.EquipmentInstanceFactory.Create(
                    equipmentDefinition,
                    extraAffixes);
                State.Inventory.AddEquipmentInstance(equipmentInstance);
                return;

            default:
                throw new InvalidOperationException(
                    $"Unsupported battle settlement reward drop kind '{drop.Kind}'.");
        }
    }

    private BattleState BuildBattleStateCore(
        BattleDefinition battle,
        IReadOnlyList<string> selectedCharacterIds,
        Func<BattleParticipantDefinition, int, IReadOnlyList<CharacterInstance?>, EquipmentInstanceFactory, IRandomService, CharacterInstance?> participantResolver,
        Func<BattleRandomParticipantDefinition, int, EquipmentInstanceFactory, IRandomService, CharacterInstance> randomParticipantResolver,
        int? randomSeed)
    {
        ArgumentNullException.ThrowIfNull(battle);
        ArgumentNullException.ThrowIfNull(selectedCharacterIds);
        ArgumentNullException.ThrowIfNull(participantResolver);
        ArgumentNullException.ThrowIfNull(randomParticipantResolver);

        ValidateSelectedCombatants(battle, selectedCharacterIds);

        var units = new List<BattleUnit>();
        var tempFactory = new EquipmentInstanceFactory();
        // 未显式提供种子时，种子的随机来源必须走能力端口：
        // 核心规则层不得直接读平台随机源（架构守卫 E），否则回放不可复现且无法注入。
        var resolvedSeed = randomSeed ?? _randomService.Next(int.MinValue, int.MaxValue);
        var random = new DeterministicRandomService(resolvedSeed);
        var slotCharacters = selectedCharacterIds
            .Select(ResolvePartyCharacter)
            .Select(character => character is null ? null : CreateBattleCharacterProjection(character))
            .ToArray();

        foreach (var (participant, index) in battle.Participants.Select(static (participant, index) => (participant, index)))
        {
            var character = participantResolver(participant, index, slotCharacters, tempFactory, random);
            if (character is null)
            {
                continue;
            }

            units.Add(CreateUnit(
                ResolveParticipantUnitId(participant.UnitId, $"participant_{index}_{character.Id}"),
                character,
                participant.Team,
                participant.Position,
                participant.Facing,
                participant.AiProfileId));
        }

        foreach (var (participant, index) in battle.RandomParticipants.Select(static (participant, index) => (participant, index)))
        {
            var character = randomParticipantResolver(participant, index, tempFactory, random);
            units.Add(CreateUnit(
                ResolveParticipantUnitId(participant.UnitId, $"random_{index}_{character.Id}"),
                character,
                participant.Team,
                participant.Position,
                participant.Facing,
                participant.AiProfileId));
        }

        return new BattleState(
            CreateBattleGrid(battle),
            units,
            CreateBattleObjects(battle),
            CreateBattleTriggers(battle),
            resolvedSeed,
            random,
            battle.Completion,
            PlayerTeam);
    }

    private void ValidateSelectedCombatants(
        BattleDefinition battle,
        IReadOnlyList<string> selectedCharacterIds)
    {
        BattleDeploymentRules.EnsureValidPlayerDeploySlots(
            battle,
            PlayerTeam,
            $"Battle '{battle.Id}'");

        var deploySlotCount = BattleDeploymentRules.CountPlayerDeploySlots(battle, PlayerTeam);
        if (deploySlotCount <= 0)
        {
            if (selectedCharacterIds.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Battle '{battle.Id}' does not expose player deployment slots but received selected combatants.");
            }

            return;
        }

        if (selectedCharacterIds.Count == 0)
        {
            throw new InvalidOperationException(
                $"Battle '{battle.Id}' requires at least one selected combatant.");
        }

        if (selectedCharacterIds.Count > deploySlotCount)
        {
            throw new InvalidOperationException(
                $"Battle '{battle.Id}' selects {selectedCharacterIds.Count} combatants but only {deploySlotCount} deploy slots are available.");
        }

        var selected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var characterId in selectedCharacterIds)
        {
            if (string.IsNullOrWhiteSpace(characterId))
            {
                throw new InvalidOperationException(
                    $"Battle '{battle.Id}' selected an empty combatant id.");
            }

            var normalizedCharacterId = characterId.Trim();
            if (!selected.Add(normalizedCharacterId))
            {
                throw new InvalidOperationException(
                    $"Battle '{battle.Id}' selected duplicated combatant '{normalizedCharacterId}'.");
            }

            if (!State.Party.ContainsMember(normalizedCharacterId))
            {
                throw new InvalidOperationException(
                    $"Battle '{battle.Id}' selected character '{normalizedCharacterId}' that is not in the current party.");
            }
        }

        var fixedParticipantCharacterIds = battle.Participants
            .Select(static participant => participant.CharacterId)
            .Where(static characterId => !string.IsNullOrWhiteSpace(characterId))
            .Select(static characterId => characterId!.Trim())
            .ToHashSet(StringComparer.Ordinal);
        foreach (var requiredCharacterId in battle.RequiredCharacterIds)
        {
            if (string.IsNullOrWhiteSpace(requiredCharacterId))
            {
                continue;
            }

            var normalizedCharacterId = requiredCharacterId.Trim();
            if (!fixedParticipantCharacterIds.Contains(normalizedCharacterId) &&
                !selected.Contains(normalizedCharacterId))
            {
                throw new InvalidOperationException(
                    $"Battle '{battle.Id}' requires character '{normalizedCharacterId}' in selected combatants.");
            }
        }
    }

    private static string ResolveParticipantUnitId(string? unitId, string fallbackId) =>
        string.IsNullOrWhiteSpace(unitId)
            ? fallbackId
            : unitId.Trim();

    private static BattleGrid CreateBattleGrid(BattleDefinition battle)
    {
        var field = battle.Field;
        return new BattleGrid(
            field.Width,
            field.Height,
            field.Blocked,
            BattleGridTopologyCatalog.Resolve(field.Topology),
            new BattleGridMovementRule(
                field.Movement.DefaultMoveCost,
                field.Movement.EnemyZoneOfControlExtraCost),
            field.Cells.Select(static cell => new BattleGridCellRule(
                cell.Position,
                cell.Walkable ?? true,
                cell.MoveCost,
                cell.Tags.ToHashSet(StringComparer.Ordinal))));
    }

    private static IReadOnlyList<BattleObject> CreateBattleObjects(BattleDefinition battle) =>
        battle.Field.Objects
            .Select(static definition => new BattleObject(
                definition.Id,
                definition.Name,
                definition.Position,
                definition.BlocksMovement,
                definition.Interactable,
                definition.InteractionRange,
                definition.ConsumeMainAction,
                definition.SingleUse,
                definition.Tags,
                definition.Effects))
            .ToArray();

    private static IReadOnlyList<BattleFieldTrigger> CreateBattleTriggers(BattleDefinition battle) =>
        battle.Field.Triggers
            .Select(static definition => new BattleFieldTrigger(
                definition.Id,
                definition.Name,
                definition.Timing,
                definition.Position,
                definition.Radius,
                definition.Team,
                definition.SingleUse,
                definition.Tags,
                definition.Effects))
            .ToArray();

    public OrdinaryBattleVictorySettlement PreviewOrdinaryVictorySettlement(
        BattleState state)
    {
        var rewardUnits = GetRewardEligiblePlayerUnits(state).ToArray();
        var settlement = OrdinaryBattleVictorySettlementCalculator.Calculate(
            state,
            _session.Config.BattleGoldDropChance,
            PlayerTeam,
            rewardUnits.Length,
            state.Random);
        var drops = OrdinaryBattleLootGenerator.Generate(
            state,
            ContentRepository,
            State.Adventure.Round,
            PlayerTeam,
            _session.Config.OrdinaryBattleDropChance);

        return settlement with { Drops = drops };
    }

    public void ApplyOrdinaryVictorySettlement(
        BattleState state,
        OrdinaryBattleVictorySettlement settlement)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(settlement);

        SyncPlayerResources(state);
        foreach (var playerUnit in GetRewardEligiblePlayerUnits(state))
        {
            CharacterService.GainExperience(playerUnit.Character.Id, settlement.ExperiencePerMember);
        }

        if (settlement.Silver > 0 || settlement.Gold > 0)
        {
            State.Currency.AddSilver(settlement.Silver);
            State.Currency.AddGold(settlement.Gold);
            _session.Events.Publish(new CurrencyChangedEvent());
        }

        if (settlement.Drops.Count == 0)
        {
            return;
        }

        foreach (var drop in settlement.Drops)
        {
            ApplyRewardDrop(drop);
        }

        _session.Events.Publish(new InventoryChangedEvent());
    }

    private void SyncPlayerResources(BattleSettlementLedgerEntry ledgerEntry)
    {
        if (!ledgerEntry.HasSettlementContext)
        {
            throw new InvalidOperationException(
                $"[battle_settlement_context_missing] Run '{ledgerEntry.RunId}' has no player resource snapshot.");
        }

        var changedCharacterIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var resource in ledgerEntry.PlayerResources)
        {
            if (!State.Party.TryGetCharacter(resource.CharacterId, out var persistentCharacter))
            {
                continue;
            }

            persistentCharacter.SetCurrentResources(resource.Hp, resource.Mp);
            changedCharacterIds.Add(persistentCharacter.Id);
        }

        foreach (var characterId in changedCharacterIds)
        {
            _session.Events.Publish(new CharacterChangedEvent(characterId));
        }
    }

    public void SyncPlayerResources(BattleState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        var changedCharacterIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var playerUnit in state.Units.Where(unit => unit.Team == PlayerTeam))
        {
            if (!State.Party.TryGetCharacter(playerUnit.Character.Id, out var persistentCharacter))
            {
                continue;
            }

            persistentCharacter.SetCurrentResources(playerUnit.Hp, playerUnit.Mp);
            changedCharacterIds.Add(persistentCharacter.Id);
        }

        foreach (var characterId in changedCharacterIds)
        {
            _session.Events.Publish(new CharacterChangedEvent(characterId));
        }
    }

    public OrdinaryBattleVictorySettlement PreviewZhenlongqijuVictorySettlement(
        BattleState state,
        int level)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentOutOfRangeException.ThrowIfNegative(level);

        var rewardUnits = GetRewardEligiblePlayerUnits(state).ToArray();
        var settlement = OrdinaryBattleVictorySettlementCalculator.Calculate(
            state,
            0d,
            PlayerTeam,
            rewardUnits.Length,
            state.Random);
        return settlement with
        {
            Gold = level / 2 + 1,
            Drops = GenerateZhenlongqijuDrops(level, state.Random),
        };
    }

    private CharacterInstance CreateRandomParticipantCharacter(
        BattleRandomParticipantDefinition participant,
        int index,
        EquipmentInstanceFactory tempFactory,
        IRandomService random)
    {
        var character = participant.Boss
            ? CreateRandomBossCharacter(participant, index, tempFactory, random)
            : CreateRandomSoldierCharacter(participant, index, tempFactory, random);

        ApplyDifficultyRandomTalents(character, random);
        character.RebuildSnapshot();
        return character;
    }

    private CharacterInstance CreateRandomSoldierCharacter(
        BattleRandomParticipantDefinition participant,
        int index,
        EquipmentInstanceFactory tempFactory,
        IRandomService random)
    {
        IReadOnlyList<string> templatePool = Config.RandomSoldierBaseTemplateIds.Count > 0
            ? Config.RandomSoldierBaseTemplateIds
            : ContentRepository.GetCharacters().Select(static c => c.Id).ToArray();
        if (templatePool.Count == 0)
        {
            throw new InvalidOperationException("No random soldier base template ids are configured or available.");
        }

        var templateId = PickRandom(templatePool, random);
        var template = ContentRepository.GetCharacter(templateId);
        var character = CharacterMapper.CreateInitial(
            $"battle_random_{index}_{template.Id}",
            template,
            tempFactory);
        var resolvedLevel = ResolveRandomSoldierLevel(participant.Tier, random);
        var externalSkill = PickRandomSkillByTier(participant.Tier, random);

        character.Name = string.IsNullOrWhiteSpace(participant.Name) ? template.Name : participant.Name.Trim();
        if (!string.IsNullOrWhiteSpace(participant.Model))
        {
            character.Model = participant.Model.Trim();
        }

        character.SetLevel(resolvedLevel);
        character.BaseStats.Clear();
        var coreStat = ResolveRandomSoldierCoreStat(participant.Tier);
        SetBaseStat(character, StatType.Bili, coreStat);
        SetBaseStat(character, StatType.Dingli, coreStat);
        SetBaseStat(character, StatType.Fuyuan, coreStat);
        SetBaseStat(character, StatType.Gengu, coreStat);
        SetBaseStat(character, StatType.Shenfa, coreStat);
        SetBaseStat(character, StatType.Wuxing, coreStat);
        SetBaseStat(character, StatType.Quanzhang, coreStat);
        SetBaseStat(character, StatType.Jianfa, coreStat);
        SetBaseStat(character, StatType.Daofa, coreStat);
        SetBaseStat(character, StatType.Qimen, coreStat);
        SetBaseStat(character, StatType.MaxHp, resolvedLevel * 70);
        SetBaseStat(character, StatType.MaxMp, resolvedLevel * 70);

        foreach (var slot in character.EquippedItems.Keys.ToArray())
        {
            character.RemoveEquipment(slot);
        }

        character.UnlockedTalents.Clear();
        character.SpecialSkills.Clear();
        character.ExternalSkills.Clear();
        character.InternalSkills.Clear();
        character.EquipInternalSkill(null);

        // Legacy raises NPC skill levels by round and clamps levels globally; it does not assign per-instance max levels here.
        character.ExternalSkills.Add(new ExternalSkillInstance(externalSkill, character, true)
        {
            Level = random.Next(1, 7),
            Exp = 0,
        });

        if (!string.IsNullOrWhiteSpace(Config.RandomSoldierBasicInternalSkillId))
        {
            var internalSkill = ContentRepository.GetInternalSkill(Config.RandomSoldierBasicInternalSkillId);
            character.InternalSkills.Add(new InternalSkillInstance(internalSkill, character)
            {
                Level = 10,
                Exp = 0,
            });
            character.EquipInternalSkill(internalSkill.Id);
        }
        return character;
    }

    private CharacterInstance CreateRandomBossCharacter(
        BattleRandomParticipantDefinition participant,
        int index,
        EquipmentInstanceFactory tempFactory,
        IRandomService random)
    {
        var candidates = ContentRepository.GetCharacters()
            .Where(character => character.ArenaEnabled && IsBossTierMatch(character.Level, participant.Tier))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InvalidOperationException(
                $"Battle random boss tier '{participant.Tier}' has no arena-enabled character candidates.");
        }

        var definition = PickRandom(candidates, random);
        var character = CharacterMapper.CreateInitial(
            $"battle_random_boss_{index}_{definition.Id}",
            definition,
            tempFactory);
        if (!string.IsNullOrWhiteSpace(participant.Name))
        {
            character.Name = participant.Name.Trim();
        }

        if (!string.IsNullOrWhiteSpace(participant.Model))
        {
            character.Model = participant.Model.Trim();
        }

        return character;
    }

    private CharacterInstance CreateArenaOpponentCharacter(
        int hardLevel,
        int index,
        EquipmentInstanceFactory tempFactory,
        IRandomService random)
    {
        var candidates = ContentRepository.GetCharacters()
            .Where(character => character.ArenaEnabled && IsArenaHardLevelMatch(character.Level, hardLevel))
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InvalidOperationException($"Arena hard level '{hardLevel}' has no arena-enabled character candidates.");
        }

        var definition = PickRandom(candidates, random);
        return CharacterMapper.CreateInitial(
            $"arena_{hardLevel}_{index}_{definition.Id}",
            definition,
            tempFactory);
    }

    private CharacterInstance? ResolveParticipantCharacter(
        BattleParticipantDefinition participant,
        int index,
        IReadOnlyList<CharacterInstance?> slotCharacters,
        EquipmentInstanceFactory tempFactory)
    {
        if (!string.IsNullOrWhiteSpace(participant.CharacterId))
        {
            if (participant.Team == PlayerTeam &&
                State.Party.TryGetCharacter(participant.CharacterId, out var partyCharacter))
            {
                return CreateBattleCharacterProjection(partyCharacter);
            }

            var definition = ContentRepository.GetCharacter(participant.CharacterId);
            return CharacterMapper.CreateInitial(
                $"battle_{index}_{definition.Id}",
                definition,
                tempFactory);
        }

        if (participant.PartyIndex is not { } partyIndex ||
            partyIndex < 0 ||
            partyIndex >= slotCharacters.Count)
        {
            return null;
        }

        return slotCharacters[partyIndex];
    }

    private void ApplyDifficultyRandomTalents(CharacterInstance character, IRandomService random)
    {
        switch (State.Adventure.Difficulty)
        {
            case GameDifficulty.Hard:
                TryAddRandomTalent(character, Config.EnemyRandomTalentIds, random);
                break;
            case GameDifficulty.Crazy:
                TryAddRandomTalent(character, Config.EnemyRandomTalentCrazy1Ids, random);
                TryAddRandomTalent(character, Config.EnemyRandomTalentCrazy2Ids, random);
                TryAddRandomTalent(character, Config.EnemyRandomTalentCrazy3Ids, random);
                break;
        }
    }

    private void TryAddRandomTalent(
        CharacterInstance character,
        IReadOnlyList<string> candidateIds,
        IRandomService random)
    {
        var availableIds = candidateIds
            .Where(candidateId => !character.HasTalent(candidateId))
            .Where(candidateId => IsTalentAllowedForGender(candidateId, character.Definition.Gender))
            .ToArray();
        if (availableIds.Length == 0)
        {
            return;
        }

        var talentId = PickRandom(availableIds, random);
        character.UnlockedTalents.Add(ContentRepository.GetTalent(talentId));
    }

    private static bool IsTalentAllowedForGender(string talentId, CharacterGender gender) =>
        talentId switch
        {
            "好色" => gender is not CharacterGender.Female,
            "大小姐" => gender is CharacterGender.Female,
            _ => true,
        };

    private ExternalSkillDefinition PickRandomSkillByTier(int tier, IRandomService random)
    {
        var (minHard, maxHard) = ResolveRandomSkillHardRange(tier);
        var candidates = ContentRepository.GetExternalSkills()
            .Where(skill => skill.Hard >= minHard && skill.Hard <= maxHard)
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InvalidOperationException(
                $"Random battle participant tier '{tier}' has no external skill candidates in hard range [{minHard}, {maxHard}].");
        }

        return PickRandom(candidates, random);
    }

    private static (double MinHard, double MaxHard) ResolveRandomSkillHardRange(int tier) =>
        tier switch
        {
            0 => (0d, 4d),
            1 => (5d, 6d),
            2 => (7d, 9d),
            3 => (10d, 100d),
            _ => throw new InvalidOperationException($"Unsupported non-boss random participant tier '{tier}'."),
        };

    private static int ResolveRandomSoldierLevel(int tier, IRandomService random) =>
        tier switch
        {
            0 => random.Next(1, 6),
            1 => random.Next(6, 11),
            2 => random.Next(11, 16),
            3 => random.Next(16, 21),
            _ => throw new InvalidOperationException($"Unsupported non-boss random participant tier '{tier}'."),
        };

    private static int ResolveRandomSoldierCoreStat(int tier) =>
        tier switch
        {
            0 => 30,
            1 => 50,
            2 => 70,
            3 => 90,
            _ => throw new InvalidOperationException($"Unsupported non-boss random participant tier '{tier}'."),
        };

    private static bool IsBossTierMatch(int level, int tier)
    {
        if (tier < 5)
        {
            return tier * 5 < level && (tier + 1) * 5 >= level;
        }

        return level > tier * 5;
    }

    private static bool IsArenaHardLevelMatch(int level, int hardLevel) =>
        hardLevel switch
        {
            >= 1 and <= 4 => level > (hardLevel - 1) * 5 && level <= hardLevel * 5,
            5 => level >= 25 && level < 30,
            6 => level >= 30,
            _ => false,
        };

    private static void SetBaseStat(CharacterInstance character, StatType statType, int value)
    {
        if (value <= 0)
        {
            return;
        }

        character.BaseStats[statType] = value;
    }

    private static T PickRandom<T>(IReadOnlyList<T> items, IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new InvalidOperationException("Cannot pick a random item from an empty list.");
        }

        return items[random.Next(0, items.Count)];
    }

    private IReadOnlyList<OrdinaryBattleRewardDrop> GenerateZhenlongqijuDrops(
        int level,
        IRandomService random)
    {
        var drops = new List<OrdinaryBattleRewardDrop>();
        AddRandomExternalSkillFragmentDrop(drops, skill => skill.Hard < 8d, random);
        if (random.NextDouble() < 0.5d)
        {
            AddRandomExternalSkillFragmentDrop(drops, skill => skill.Hard < 8d, random);
        }

        for (var attempt = 0; attempt < level; attempt++)
        {
            if (random.NextDouble() < 0.3d)
            {
                AddRandomExternalSkillFragmentDrop(drops, skill => skill.Hard >= 8d, random);
                break;
            }
        }

        for (var attempt = 0; attempt < level; attempt++)
        {
            if (random.NextDouble() < 0.3d)
            {
                var equipment = PickConfiguredZhenlongqijuEquipment(random);
                drops.Add(new OrdinaryBattleEquipmentRewardDrop(
                    equipment,
                    GenerateFixedEquipmentRolls(equipment, 4, random)));
                break;
            }
        }

        return drops;
    }

    private void AddRandomExternalSkillFragmentDrop(
        List<OrdinaryBattleRewardDrop> drops,
        Func<ExternalSkillDefinition, bool> predicate,
        IRandomService random)
    {
        var candidates = ContentRepository.GetExternalSkills()
            .Where(predicate)
            .Select(skill => $"{skill.Id}残章")
            .Where(fragmentId => ContentRepository.TryGetItem(fragmentId, out _))
            .Select(ContentRepository.GetItem)
            .ToArray();
        if (candidates.Length == 0)
        {
            return;
        }

        drops.Add(new OrdinaryBattleStackRewardDrop(PickRandom(candidates, random), 1));
    }

    private EquipmentDefinition PickConfiguredZhenlongqijuEquipment(IRandomService random)
    {
        var candidates = Config.ZhenlongWeaponRewardIds
            .Concat(Config.ZhenlongArmorRewardIds)
            .Concat(Config.ZhenlongAccessoryRewardIds)
            .Distinct(StringComparer.Ordinal)
            .Select(ResolveConfiguredZhenlongEquipment)
            .ToArray();
        if (candidates.Length == 0)
        {
            throw new InvalidOperationException("Zhenlongqiju equipment reward requires at least one configured equipment definition.");
        }

        return PickRandom(candidates, random);
    }

    private EquipmentDefinition ResolveConfiguredZhenlongEquipment(string equipmentId)
    {
        if (string.IsNullOrWhiteSpace(equipmentId))
        {
            throw new InvalidOperationException("Zhenlongqiju equipment reward id cannot be empty.");
        }

        return ContentRepository.GetItem(equipmentId.Trim()) as EquipmentDefinition
            ?? throw new InvalidOperationException(
                $"Zhenlongqiju equipment reward '{equipmentId}' is not an equipment definition.");
    }

    private IReadOnlyList<GeneratedEquipmentAffixRoll> GenerateFixedEquipmentRolls(
        EquipmentDefinition equipment,
        int rollCount,
        IRandomService random)
    {
        var rolls = new List<GeneratedEquipmentAffixRoll>(rollCount);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < rollCount; index++)
        {
            for (var attempt = 0; attempt < 1024; attempt++)
            {
                var roll = EquipmentRandomAffixGenerator.GenerateSingleRoll(
                    equipment,
                    ContentRepository,
                    State.Adventure.Round,
                    random);
                if (keys.Add(roll.Key))
                {
                    rolls.Add(roll);
                    break;
                }
            }
        }

        return rolls;
    }

    private void PowerUpZhenlongqijuEnemy(CharacterInstance character, int level, IRandomService random)
    {
        if (level <= 0)
        {
            return;
        }

        var maxResourceBonus = checked(level * 2000);
        character.AddBaseStat(StatType.MaxHp, maxResourceBonus + character.GetBaseStat(StatType.MaxHp) * level / 10);
        character.AddBaseStat(StatType.MaxMp, maxResourceBonus + character.GetBaseStat(StatType.MaxMp) * level / 10);

        foreach (var stat in new[]
        {
            StatType.Bili,
            StatType.Shenfa,
            StatType.Gengu,
            StatType.Dingli,
            StatType.Fuyuan,
            StatType.Wuxing,
            StatType.Quanzhang,
            StatType.Daofa,
            StatType.Jianfa,
            StatType.Qimen,
        })
        {
            character.AddBaseStat(stat, random.Next(level * 2, level * 4 + 1));
        }

        var skillLevelBonus = level < 5
            ? 0
            : random.Next(level / 5, Math.Max(level / 5 + 1, level / 3 + 1));
        if (skillLevelBonus > 0)
        {
            foreach (var skill in character.ExternalSkills)
            {
                skill.Level = Math.Min(skill.MaxLevel, checked(skill.Level + skillLevelBonus));
            }

            foreach (var skill in character.InternalSkills)
            {
                skill.Level = Math.Min(skill.MaxLevel, checked(skill.Level + skillLevelBonus));
            }
        }

        character.RebuildSnapshot();
    }

    private CharacterInstance? ResolvePartyCharacter(string characterId) =>
        State.Party.TryGetCharacter(characterId, out var character) ? character : null;

    private CharacterInstance CreateBattleCharacterProjection(CharacterInstance character) =>
        CharacterMapper.FromRecord(CharacterMapper.ToRecord(character), ContentRepository, Config);

    private IEnumerable<BattleUnit> GetRewardEligiblePlayerUnits(BattleState state) =>
        state.Units.Where(unit =>
            unit.Team == PlayerTeam &&
            State.Party.ContainsMember(unit.Character.Id));

    private void ApplyRewardDrop(OrdinaryBattleRewardDrop drop)
    {
        switch (drop)
        {
            case OrdinaryBattleStackRewardDrop stack:
                State.Inventory.AddItem(stack.Item, stack.Quantity);
                return;

            case OrdinaryBattleEquipmentRewardDrop equipment:
                var extraAffixes = equipment.Rolls
                    .SelectMany(static roll => roll.Affixes)
                    .ToArray();
                var equipmentInstance = State.EquipmentInstanceFactory.Create(equipment.Equipment, extraAffixes);
                State.Inventory.AddEquipmentInstance(equipmentInstance);
                return;

            default:
                throw new InvalidOperationException($"Unsupported ordinary battle reward drop type '{drop.GetType().Name}'.");
        }
    }

    private BattleUnit CreateUnit(
        string id,
        CharacterInstance character,
        int team,
        GridPosition position,
        int facing,
        string? aiProfileId = null) =>
        new(
            id,
            character,
            team,
            position,
            facing <= 0 ? BattleFacing.Left : BattleFacing.Right,
            hp: team == PlayerTeam ? character.CurrentHp : null,
            mp: team == PlayerTeam ? character.CurrentMp : null,
            aiProfileId: aiProfileId);
}
