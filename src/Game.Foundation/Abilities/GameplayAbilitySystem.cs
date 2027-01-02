using Game.Foundation;
using Game.Foundation.Model;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;
using Game.Foundation.StatusEffects;


namespace Game.Foundation.Abilities;

public enum AbilityPhase
{
    Startup = 0,
    Active = 1,
    Recovery = 2,
}

public enum AbilityActivationRejectionReason
{
    None = 0,
    UnknownAbility = 1,
    AlreadyActive = 2,
    CooldownRemaining = 3,
    NoChargesRemaining = 4,
    BlockedByTag = 5,
    MissingRequiredTag = 6,
    InsufficientCost = 7,
}

public sealed record AbilityAttributeSpec(
    string Id,
    double BaseValue,
    double? MinValue = 0.0,
    double? MaxValue = null,
    string? MaxAttributeId = null);

public sealed record AbilityCostSpec(
    string AttributeId,
    double Amount);

public sealed record AbilityAppliedEffectSpec(
    string EffectId,
    int? DurationTicks = null);

/// <summary>
/// 通用跨品类技能定义（默认三段为 0 即瞬发，兼容回合制/卡牌/战棋与分段动作/引导技能）：
/// <para>
/// • <see cref="MaxCharges"/> 为 0 时走经典独立冷却；&gt;= 1 时启用充能池（<see cref="CooldownTicks"/> &gt; 0 则自动回充，= 0 则代表每场/手动重置限次）。<br/>
/// • <see cref="StartupTicks"/>/<see cref="ActiveTicks"/>/<see cref="RecoveryTicks"/> 任一 &gt; 0 时进入多阶段时间轴，否则一次激活即时完成。
/// </para>
/// </summary>
public sealed record GameplayAbilityDefinition(
    string Id,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? ActivationRequiredTags = null,
    IReadOnlyList<string>? ActivationBlockedTags = null,
    IReadOnlyList<string>? ActivationOwnedTags = null,
    IReadOnlyList<string>? CancelAbilitiesWithTags = null,
    IReadOnlyList<string>? BlockAbilitiesWithTags = null,
    IReadOnlyList<AbilityCostSpec>? Costs = null,
    int CooldownTicks = 0,
    int MaxCharges = 0,
    int StartupTicks = 0,
    int ActiveTicks = 0,
    int RecoveryTicks = 0,
    bool CanCancelInRecovery = true,
    IReadOnlyList<AbilityAppliedEffectSpec>? SelfEffectsOnActivate = null,
    IReadOnlyList<AbilityAppliedEffectSpec>? SelfEffectsOnExecution = null,
    string? CueId = null);

public readonly record struct AbilityActivationResult(
    bool Success,
    AbilityActivationRejectionReason Reason = AbilityActivationRejectionReason.None,
    string? Detail = null,
    long InstanceSeq = 0);

public sealed record AbilityActivatedEvent(
    string AbilityId,
    long InstanceSeq,
    bool IsInstant,
    AbilityPhase InitialPhase,
    IReadOnlyList<string> TargetIds,
    string? CueId);

public sealed record AbilityPhaseChangedEvent(
    string AbilityId,
    long InstanceSeq,
    AbilityPhase OldPhase,
    AbilityPhase NewPhase);

public sealed record AbilityExecutionWindowEvent(
    string AbilityId,
    long InstanceSeq,
    int ActiveTicks,
    IReadOnlyList<string> TargetIds,
    string? CueId);

public sealed record AbilityExecutionConfirmedEvent(
    string AbilityId,
    long InstanceSeq,
    IReadOnlyList<string> TargetIds);

public sealed record AbilityEndedEvent(
    string AbilityId,
    long InstanceSeq,
    bool WasCanceled);

public sealed record AbilityCueEvent(
    string CueId,
    string AbilityId,
    long InstanceSeq,
    string Trigger,
    IReadOnlyList<string> TargetIds);

public sealed record AbilityPeriodicAppliedEvent(
    string EffectId,
    string AttributeId,
    double AppliedDelta,
    double NewBaseValue,
    int Stacks);

public sealed record AbilityCooldownRecord(string AbilityId, int RemainingTicks);

public sealed record AbilityChargeRecord(string AbilityId, int RemainingCharges, int RechargeRemainingTicks);

public sealed record ActiveAbilityRecord(
    string AbilityId,
    long InstanceSeq,
    AbilityPhase Phase,
    int RemainingPhaseTicks,
    int ElapsedTicks,
    IReadOnlyList<string>? TargetIds = null);

public sealed record AbilitySystemSnapshot(
    long NextInstanceSeq,
    IReadOnlyDictionary<string, double> AttributeBases,
    IReadOnlyList<string> LooseTags,
    IReadOnlyList<AbilityCooldownRecord> Cooldowns,
    IReadOnlyList<ActiveAbilityRecord> ActiveAbilities,
    IReadOnlyList<AbilityChargeRecord>? Charges = null);

/// <summary>
/// 跨品类引擎无关类 UE GAS 技能、属性、充能与 Tag 裁决系统：
/// <para>
/// 统一适用即时动作、回合制 RPG、战棋与策略肉鸽；热路径 <see cref="AdvanceTicks"/> 零堆分配。
/// 可独立运行，也可自动联动 <see cref="StatusEffectContainer"/> 与 <see cref="ModularSessionEventBus"/>。
/// </para>
/// </summary>
public sealed class GameplayAbilitySystem : IDisposable
{
    public const string DefaultExtensionModuleId = "core.abilities.gas";
    public const string ActivatedEventTopic = "ability.activated";
    public const string PhaseChangedEventTopic = "ability.phase_changed";
    public const string ExecutionWindowEventTopic = "ability.execution_window";
    public const string ExecutionConfirmedEventTopic = "ability.execution_confirmed";
    public const string EndedEventTopic = "ability.ended";
    public const string CueEventTopic = "ability.cue";
    public const string PeriodicAppliedEventTopic = "ability.periodic_applied";

    private readonly Dictionary<string, CatalogEntry> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AttributeSlot> _attributes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _cooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChargeState> _charges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveInstance> _active = new(StringComparer.Ordinal);
    private readonly HashSet<string> _looseTags = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _looseTagCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _activeOwnedTagCounts = new(StringComparer.Ordinal);

    // 复用临时缓冲，保证热路径在稳态非重入情况下零堆分配
    private readonly List<string> _scratchKeys = new(16);
    private readonly List<string> _scratchExpired = new(16);
    private readonly List<string> _scratchTags = new(8);
    private readonly Dictionary<string, double> _scratchCosts = new(4, StringComparer.Ordinal);
    private int _tickDepth;
    private int _cancelDepth;
    private bool _tagScratchInUse;

    private readonly StatusEffectContainer? _explicitStatusEffects;
    private bool _disposed;
    private ModularRuntimeContext? _runtimeContext;
    private long _nextInstanceSeq = 1;

    private sealed class CatalogEntry
    {
        public required GameplayAbilityDefinition Definition { get; init; }
        public required HashSet<string> ExpandedTagSet { get; init; }
        public required IReadOnlyList<string> ExpandedOwnedTags { get; init; }
        public required string[] BlockTags { get; init; }
        public required string[] CancelTags { get; init; }
        public required string[] ActivationBlockedTags { get; init; }
        public required string[] ActivationRequiredTags { get; init; }
    }

    private sealed class AttributeSlot
    {
        public required string Id { get; init; }
        public double BaseValue { get; set; }
        public double? MinValue { get; init; }
        public double? MaxValue { get; init; }
        public string? MaxAttributeId { get; init; }
    }

    private sealed class ChargeState
    {
        public int Remaining { get; set; }
        public int RechargeTicks { get; set; }
    }

    private sealed class ActiveInstance
    {
        public required CatalogEntry Entry { get; init; }
        public GameplayAbilityDefinition Definition => Entry.Definition;
        public required long InstanceSeq { get; init; }
        public required IReadOnlyList<string> TargetIds { get; init; }
        public AbilityPhase Phase { get; set; }
        public int RemainingPhaseTicks { get; set; }
        public int ElapsedTicks { get; set; }
    }

    public GameplayAbilitySystem(
        IEnumerable<GameplayAbilityDefinition> definitions,
        IEnumerable<AbilityAttributeSpec>? attributes = null,
        StatusEffectContainer? statusEffects = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        _explicitStatusEffects = statusEffects;
        if (_explicitStatusEffects is not null)
        {
            _explicitStatusEffects.PeriodicTriggered += HandlePeriodicTrigger;
        }

        if (attributes is not null)
        {
            foreach (var attr in attributes)
            {
                RegisterAttributeInternal(attr);
            }

            ValidateNoMaxAttributeCycles();
            ClampAllAttributesDeterministic();
        }

        foreach (var def in definitions)
        {
            ArgumentNullException.ThrowIfNull(def);
            ArgumentException.ThrowIfNullOrWhiteSpace(def.Id);
            var id = def.Id.Trim();
            if (def.CooldownTicks < 0 || def.MaxCharges < 0 || def.StartupTicks < 0 || def.ActiveTicks < 0 || def.RecoveryTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(definitions), $"Ability '{id}' ticks and MaxCharges cannot be negative.");
            }

            if (def.Costs is not null)
            {
                foreach (var cost in def.Costs)
                {
                    ArgumentNullException.ThrowIfNull(cost);
                    ArgumentException.ThrowIfNullOrWhiteSpace(cost.AttributeId);
                    if (double.IsNaN(cost.Amount) || double.IsInfinity(cost.Amount) || cost.Amount < 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(definitions), $"Ability '{id}' cost amount must be finite non-negative.");
                    }
                }
            }

            var normalized = def with { Id = id };
            var expandedTags = GameplayTagUtility.ExpandTagList(normalized.Tags);
            _catalog[id] = new CatalogEntry
            {
                Definition = normalized,
                ExpandedTagSet = new HashSet<string>(expandedTags, StringComparer.Ordinal),
                ExpandedOwnedTags = GameplayTagUtility.ExpandTagList(normalized.ActivationOwnedTags),
                BlockTags = NormalizeTagFilter(normalized.BlockAbilitiesWithTags),
                CancelTags = NormalizeTagFilter(normalized.CancelAbilitiesWithTags),
                ActivationBlockedTags = NormalizeTagFilter(normalized.ActivationBlockedTags),
                ActivationRequiredTags = NormalizeTagFilter(normalized.ActivationRequiredTags),
            };
            if (normalized.MaxCharges > 0)
            {
                _charges[id] = new ChargeState
                {
                    Remaining = normalized.MaxCharges,
                    RechargeTicks = 0,
                };
            }
            else
            {
                _charges.Remove(id);
            }
        }
    }

    public int ActiveAbilityCount => _active.Count;

    internal bool HasExplicitStatusEffects => _explicitStatusEffects is not null;

    internal void BindContext(ModularRuntimeContext? context) => _runtimeContext = context;

    /// <summary>响应状态效果系统的周期触发（DoT / HoT），按属性上下限调整基础值并发布事件。</summary>
    public void HandlePeriodicTrigger(StatusEffectPeriodicTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (string.IsNullOrWhiteSpace(trigger.AttributeId))
        {
            return;
        }

        var attrKey = trigger.AttributeId.Trim();
        if (!_attributes.ContainsKey(attrKey))
        {
            return;
        }

        var before = GetAttributeBase(attrKey);
        var next = ModifyAttributeBase(attrKey, trigger.TotalDelta);
        var applied = next - before;
        PublishEvent(
            PeriodicAppliedEventTopic,
            new AbilityPeriodicAppliedEvent(trigger.EffectId, attrKey, applied, next, trigger.Stacks));
    }

    public double GetAttributeBase(string attributeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeId);
        var key = attributeId.Trim();
        if (!_attributes.TryGetValue(key, out var slot))
        {
            throw new KeyNotFoundException($"Unknown attribute '{key}'.");
        }

        return slot.BaseValue;
    }

    public void SetAttributeBase(string attributeId, double value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeId);
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Attribute value must be finite.");
        }

        var key = attributeId.Trim();
        if (!_attributes.TryGetValue(key, out var slot))
        {
            throw new KeyNotFoundException($"Unknown attribute '{key}'.");
        }

        slot.BaseValue = ClampAttributeValue(slot, value, isCurrentEval: false);
    }

    public double ModifyAttributeBase(string attributeId, double delta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeId);
        if (double.IsNaN(delta) || double.IsInfinity(delta))
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Attribute delta must be finite.");
        }

        var next = GetAttributeBase(attributeId) + delta;
        SetAttributeBase(attributeId, next);
        return GetAttributeBase(attributeId);
    }

    public double GetAttributeCurrent(string attributeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attributeId);
        var key = attributeId.Trim();
        if (!_attributes.TryGetValue(key, out var slot))
        {
            throw new KeyNotFoundException($"Unknown attribute '{key}'.");
        }

        var fx = ResolveStatusEffects();
        var raw = fx is not null ? fx.EvaluateStat(slot.BaseValue, key) : slot.BaseValue;
        return ClampAttributeValue(slot, raw, isCurrentEval: true);
    }

    public bool AddLooseTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return AddLooseTagNormalized(tag.Trim());
    }

    public bool RemoveLooseTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var key = tag.Trim();
        if (!_looseTags.Remove(key))
        {
            return false;
        }

        DecrementLooseTagCounts(key);
        return true;
    }

    public bool HasTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var key = tag.Trim();
        if (_looseTagCounts.TryGetValue(key, out var looseCount) && looseCount > 0)
        {
            return true;
        }

        if (_activeOwnedTagCounts.TryGetValue(key, out var activeCount) && activeCount > 0)
        {
            return true;
        }

        var fx = ResolveStatusEffects();
        return fx is not null && fx.HasTag(key);
    }

    public int GetCooldownRemainingTicks(string abilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        var key = abilityId.Trim();
        if (_charges.TryGetValue(key, out var cs))
        {
            return cs.RechargeTicks;
        }

        return _cooldowns.TryGetValue(key, out var remaining) ? remaining : 0;
    }

    public int GetRemainingCharges(string abilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        var key = abilityId.Trim();
        if (_charges.TryGetValue(key, out var cs))
        {
            return cs.Remaining;
        }

        return _catalog.ContainsKey(key) ? int.MaxValue : 0;
    }

    public int RestoreCharges(string abilityId, int amount)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        var key = abilityId.Trim();
        if (!_catalog.TryGetValue(key, out var entry))
        {
            throw new KeyNotFoundException($"Unknown ability '{key}'.");
        }

        if (!_charges.TryGetValue(key, out var cs))
        {
            return int.MaxValue;
        }

        var def = entry.Definition;
        cs.Remaining = (int)Math.Min(def.MaxCharges, (long)cs.Remaining + amount);
        if (cs.Remaining >= def.MaxCharges)
        {
            cs.RechargeTicks = 0;
        }

        return cs.Remaining;
    }

    public bool IsAbilityActive(string abilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        return _active.ContainsKey(abilityId.Trim());
    }

    public bool TryGetActivePhase(string abilityId, out AbilityPhase phase, out int remainingTicks)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        if (_active.TryGetValue(abilityId.Trim(), out var inst))
        {
            phase = inst.Phase;
            remainingTicks = inst.RemainingPhaseTicks;
            return true;
        }

        phase = default;
        remainingTicks = 0;
        return false;
    }

    public AbilityActivationResult CanActivate(string abilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        var key = abilityId.Trim();
        if (!_catalog.TryGetValue(key, out var entry))
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.UnknownAbility, key);
        }

        var def = entry.Definition;
        if (_active.ContainsKey(key))
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.AlreadyActive, key);
        }

        if (def.MaxCharges > 0)
        {
            if (!_charges.TryGetValue(key, out var cs) || cs.Remaining <= 0)
            {
                return new AbilityActivationResult(false, AbilityActivationRejectionReason.NoChargesRemaining, key);
            }
        }
        else if (_cooldowns.TryGetValue(key, out var cd) && cd > 0)
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.CooldownRemaining, key);
        }

        if (entry.ExpandedTagSet.Count > 0)
        {
            foreach (var running in _active.Values)
            {
                var blockedByRunning = running.Entry.BlockTags;
                for (var i = 0; i < blockedByRunning.Length; i++)
                {
                    var blockedTag = blockedByRunning[i];
                    if (entry.ExpandedTagSet.Contains(blockedTag))
                    {
                        return new AbilityActivationResult(false, AbilityActivationRejectionReason.BlockedByTag, blockedTag);
                    }
                }
            }
        }

        for (var i = 0; i < entry.ActivationBlockedTags.Length; i++)
        {
            var blockedTag = entry.ActivationBlockedTags[i];
            if (HasTag(blockedTag))
            {
                return new AbilityActivationResult(false, AbilityActivationRejectionReason.BlockedByTag, blockedTag);
            }
        }

        for (var i = 0; i < entry.ActivationRequiredTags.Length; i++)
        {
            var reqTag = entry.ActivationRequiredTags[i];
            if (!HasTag(reqTag))
            {
                return new AbilityActivationResult(false, AbilityActivationRejectionReason.MissingRequiredTag, reqTag);
            }
        }

        if (def.Costs is not null && def.Costs.Count > 0)
        {
            if (def.Costs.Count == 1)
            {
                var cost = def.Costs[0];
                var attrKey = cost.AttributeId.Trim();
                if (!_attributes.ContainsKey(attrKey) || GetAttributeBase(attrKey) + 1e-9 < cost.Amount)
                {
                    return new AbilityActivationResult(false, AbilityActivationRejectionReason.InsufficientCost, attrKey);
                }
            }
            else
            {
                _scratchCosts.Clear();
                for (var i = 0; i < def.Costs.Count; i++)
                {
                    var cost = def.Costs[i];
                    var attrKey = cost.AttributeId.Trim();
                    if (!_attributes.ContainsKey(attrKey))
                    {
                        return new AbilityActivationResult(false, AbilityActivationRejectionReason.InsufficientCost, attrKey);
                    }

                    _scratchCosts.TryGetValue(attrKey, out var sum);
                    _scratchCosts[attrKey] = sum + cost.Amount;
                }

                foreach (var pair in _scratchCosts)
                {
                    if (GetAttributeBase(pair.Key) + 1e-9 < pair.Value)
                    {
                        return new AbilityActivationResult(false, AbilityActivationRejectionReason.InsufficientCost, pair.Key);
                    }
                }
            }
        }

        return new AbilityActivationResult(true);
    }

    public AbilityActivationResult TryActivate(string abilityId, IReadOnlyList<string>? targetIds = null)
    {
        var check = CanActivate(abilityId);
        if (!check.Success)
        {
            return check;
        }

        var key = abilityId.Trim();
        var entry = _catalog[key];
        var def = entry.Definition;
        var targets = targetIds is null || targetIds.Count == 0 ? [] : targetIds.ToArray();

        if (entry.CancelTags.Length > 0)
        {
            CancelByTagList(entry.CancelTags);
            // 取消回调可能修改标签、冷却或属性，激活前重新校验状态
            check = CanActivate(key);
            if (!check.Success)
            {
                return check;
            }
        }

        if (def.Costs is not null)
        {
            for (var i = 0; i < def.Costs.Count; i++)
            {
                var cost = def.Costs[i];
                ModifyAttributeBase(cost.AttributeId, -cost.Amount);
            }
        }

        if (def.MaxCharges > 0)
        {
            var cs = _charges[key];
            cs.Remaining--;
            if (def.CooldownTicks > 0 && cs.RechargeTicks == 0)
            {
                cs.RechargeTicks = def.CooldownTicks;
            }
        }
        else if (def.CooldownTicks > 0)
        {
            _cooldowns[key] = def.CooldownTicks;
        }

        var seq = _nextInstanceSeq++;
        ApplyEffects(def.SelfEffectsOnActivate);

        var hasStartup = def.StartupTicks > 0;
        var hasActive = def.ActiveTicks > 0;
        var hasRecovery = def.RecoveryTicks > 0;

        if (!hasStartup && !hasActive && !hasRecovery)
        {
            // 瞬发（默认路径）：立即生效执行效果与 Cue，零多段滞留
            ApplyEffects(def.SelfEffectsOnExecution);
            PublishEvent(ActivatedEventTopic, new AbilityActivatedEvent(key, seq, IsInstant: true, AbilityPhase.Active, targets, def.CueId));
            PublishCue(def.CueId, key, seq, "instant", targets);
            PublishEvent(ExecutionConfirmedEventTopic, new AbilityExecutionConfirmedEvent(key, seq, targets));
            PublishEvent(EndedEventTopic, new AbilityEndedEvent(key, seq, WasCanceled: false));
            return new AbilityActivationResult(true, InstanceSeq: seq);
        }

        var (initialPhase, initialTicks) = hasStartup
            ? (AbilityPhase.Startup, def.StartupTicks)
            : hasActive
                ? (AbilityPhase.Active, def.ActiveTicks)
                : (AbilityPhase.Recovery, def.RecoveryTicks);

        var instance = new ActiveInstance
        {
            Entry = entry,
            InstanceSeq = seq,
            TargetIds = targets,
            Phase = initialPhase,
            RemainingPhaseTicks = initialTicks,
            ElapsedTicks = 0,
        };
        if (_active.TryGetValue(key, out var existing))
        {
            GameplayTagUtility.DecrementTagCounts(_activeOwnedTagCounts, existing.Entry.ExpandedOwnedTags);
            PublishEvent(EndedEventTopic, new AbilityEndedEvent(key, existing.InstanceSeq, WasCanceled: true));
        }

        _active[key] = instance;
        GameplayTagUtility.IncrementTagCounts(_activeOwnedTagCounts, entry.ExpandedOwnedTags);

        PublishEvent(ActivatedEventTopic, new AbilityActivatedEvent(key, seq, IsInstant: false, initialPhase, targets, def.CueId));
        PublishCue(def.CueId, key, seq, "activate", targets);
        if (initialPhase == AbilityPhase.Active)
        {
            EmitExecutionWindow(instance);
        }

        return new AbilityActivationResult(true, InstanceSeq: seq);
    }

    public int AdvanceTicks(int deltaTicks = 1)
    {
        if (deltaTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaTicks), "DeltaTicks cannot be negative.");
        }

        if (deltaTicks == 0)
        {
            return 0;
        }

        // 1. 经典独立冷却递减（稳态非重入零分配复用缓冲）
        var tickReentrant = _tickDepth > 0;
        _tickDepth++;
        try
        {
            if (_cooldowns.Count > 0)
            {
                var keys = tickReentrant ? new List<string>(_cooldowns.Count) : _scratchKeys;
                var expired = tickReentrant ? new List<string>(8) : _scratchExpired;
                keys.Clear();
                expired.Clear();
                foreach (var k in _cooldowns.Keys)
                {
                    keys.Add(k);
                }

                for (var i = 0; i < keys.Count; i++)
                {
                    var k = keys[i];
                    var next = _cooldowns[k] - deltaTicks;
                    if (next <= 0)
                    {
                        expired.Add(k);
                    }
                    else
                    {
                        _cooldowns[k] = next;
                    }
                }

                for (var i = 0; i < expired.Count; i++)
                {
                    _cooldowns.Remove(expired[i]);
                }
            }

            // 2. 充能自动回充（支持单次大 dt 连充多格，余数结转不丢失）
            if (_charges.Count > 0)
            {
                foreach (var pair in _charges)
                {
                    var cs = pair.Value;
                    if (cs.RechargeTicks <= 0)
                    {
                        continue;
                    }

                    var def = _catalog[pair.Key].Definition;
                    if (def.CooldownTicks <= 0 || cs.Remaining >= def.MaxCharges)
                    {
                        cs.RechargeTicks = 0;
                        continue;
                    }

                    var rem = deltaTicks;
                    while (rem > 0 && cs.Remaining < def.MaxCharges)
                    {
                        if (rem < cs.RechargeTicks)
                        {
                            cs.RechargeTicks -= rem;
                            rem = 0;
                        }
                        else
                        {
                            rem -= cs.RechargeTicks;
                            cs.Remaining++;
                            cs.RechargeTicks = cs.Remaining < def.MaxCharges ? def.CooldownTicks : 0;
                        }
                    }
                }
            }

            if (_active.Count == 0)
            {
                return 0;
            }

            // 3. 分段能力时间轴推进（按字典序保证跨平台确定性，稳态非重入复用缓冲零分配）
            var activeKeys = tickReentrant ? new List<string>(_active.Count) : _scratchKeys;
            activeKeys.Clear();
            foreach (var k in _active.Keys)
            {
                activeKeys.Add(k);
            }

            if (activeKeys.Count > 1)
            {
                activeKeys.Sort(StringComparer.Ordinal);
            }

            var completedCount = 0;
            for (var i = 0; i < activeKeys.Count; i++)
            {
                var id = activeKeys[i];
                if (!_active.TryGetValue(id, out var inst))
                {
                    continue;
                }

                var remainingDelta = deltaTicks;
                while (remainingDelta > 0)
                {
                    if (!_active.TryGetValue(id, out var current) || !ReferenceEquals(current, inst))
                    {
                        break;
                    }

                    var step = Math.Min(remainingDelta, inst.RemainingPhaseTicks);
                    inst.RemainingPhaseTicks -= step;
                    inst.ElapsedTicks += step;
                    remainingDelta -= step;

                    if (inst.RemainingPhaseTicks > 0)
                    {
                        break;
                    }

                    if (!TryTransitionToNextPhase(inst))
                    {
                        if (_active.TryGetValue(id, out var stillCurrent) && ReferenceEquals(stillCurrent, inst))
                        {
                            _active.Remove(id);
                            GameplayTagUtility.DecrementTagCounts(_activeOwnedTagCounts, inst.Entry.ExpandedOwnedTags);
                            completedCount++;
                            PublishEvent(EndedEventTopic, new AbilityEndedEvent(id, inst.InstanceSeq, WasCanceled: false));
                        }
                        break;
                    }
                }
            }

            return completedCount;
        }
        finally
        {
            _tickDepth--;
        }
    }

    public bool TryCancel(string abilityId, bool honorRecoveryRule = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        var key = abilityId.Trim();
        if (!_active.TryGetValue(key, out var inst))
        {
            return false;
        }

        if (honorRecoveryRule && inst.Phase != AbilityPhase.Recovery)
        {
            return false;
        }

        if (honorRecoveryRule && !inst.Definition.CanCancelInRecovery)
        {
            return false;
        }

        _active.Remove(key);
        GameplayTagUtility.DecrementTagCounts(_activeOwnedTagCounts, inst.Entry.ExpandedOwnedTags);
        PublishEvent(EndedEventTopic, new AbilityEndedEvent(key, inst.InstanceSeq, WasCanceled: true));
        return true;
    }

    public int CancelByTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return CancelBySingleTag(tag.Trim());
    }

    /// <summary>
    /// 宿主确认分段技能到达实际结算时刻时回调：
    /// 动作项目在物理碰撞命中目标后调用，回合/战棋项目在选定目标或播放前置演出完毕后调用。
    /// </summary>
    public void ConfirmExecution(string abilityId, IReadOnlyList<string>? targetIds = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        var key = abilityId.Trim();
        if (!_catalog.TryGetValue(key, out var entry))
        {
            throw new KeyNotFoundException($"Unknown ability '{key}'.");
        }

        if (!_active.TryGetValue(key, out var activeInst) || activeInst.Phase != AbilityPhase.Active)
        {
            throw new InvalidOperationException($"Ability '{key}' is not currently in the Active execution phase.");
        }

        var def = entry.Definition;
        var seq = activeInst.InstanceSeq;
        var effectiveTargets = targetIds is not null
            ? (targetIds.Count == 0 ? Array.Empty<string>() : targetIds.ToArray())
            : activeInst.TargetIds;

        ApplyEffects(def.SelfEffectsOnExecution);
        PublishEvent(ExecutionConfirmedEventTopic, new AbilityExecutionConfirmedEvent(key, seq, effectiveTargets));
        PublishCue(def.CueId, key, seq, "execution_confirmed", effectiveTargets);
    }

    public AbilitySystemSnapshot ToSnapshot()
    {
        var attrs = new Dictionary<string, double>(_attributes.Count, StringComparer.Ordinal);
        foreach (var pair in _attributes.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            attrs[pair.Key] = pair.Value.BaseValue;
        }

        var loose = _looseTags.OrderBy(static t => t, StringComparer.Ordinal).ToArray();
        var cds = _cooldowns
            .OrderBy(static p => p.Key, StringComparer.Ordinal)
            .Select(static p => new AbilityCooldownRecord(p.Key, p.Value))
            .ToArray();
        var charges = _charges
            .OrderBy(static p => p.Key, StringComparer.Ordinal)
            .Select(static p => new AbilityChargeRecord(p.Key, p.Value.Remaining, p.Value.RechargeTicks))
            .ToArray();
        var actives = _active.Values
            .OrderBy(static a => a.InstanceSeq)
            .Select(static a => new ActiveAbilityRecord(
                a.Definition.Id,
                a.InstanceSeq,
                a.Phase,
                a.RemainingPhaseTicks,
                a.ElapsedTicks,
                a.TargetIds.Count == 0 ? null : a.TargetIds))
            .ToArray();

        return new AbilitySystemSnapshot(_nextInstanceSeq, attrs, loose, cds, actives, charges);
    }

    public void Restore(AbilitySystemSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.AttributeBases);
        ArgumentNullException.ThrowIfNull(snapshot.LooseTags);
        ArgumentNullException.ThrowIfNull(snapshot.Cooldowns);
        ArgumentNullException.ThrowIfNull(snapshot.ActiveAbilities);

        // 先暂存校验，确保异常时不会留下半恢复状态
        var stagedBases = new Dictionary<string, double>(_attributes.Count, StringComparer.Ordinal);
        foreach (var pair in _attributes)
        {
            stagedBases[pair.Key] = pair.Value.BaseValue;
        }

        foreach (var pair in snapshot.AttributeBases)
        {
            if (string.IsNullOrWhiteSpace(pair.Key))
            {
                continue;
            }

            var attrKey = pair.Key.Trim();
            if (_attributes.ContainsKey(attrKey)
                && !double.IsNaN(pair.Value)
                && !double.IsInfinity(pair.Value))
            {
                stagedBases[attrKey] = pair.Value;
            }
        }

        var stagedActive = new Dictionary<string, ActiveInstance>(StringComparer.Ordinal);
        var stagedOwnedTagCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        long maxSeq = 0;
        foreach (var act in snapshot.ActiveAbilities)
        {
            if (act is null || string.IsNullOrWhiteSpace(act.AbilityId))
            {
                throw new InvalidOperationException("AbilitySystemSnapshot contains a null or blank active ability record.");
            }

            if (act.InstanceSeq < 1 || act.ElapsedTicks < 0 || act.RemainingPhaseTicks < 0 || !Enum.IsDefined(act.Phase))
            {
                throw new InvalidOperationException($"AbilitySystemSnapshot contains invalid active ability record for '{act.AbilityId}'.");
            }

            var aid = act.AbilityId.Trim();
            if (_catalog.TryGetValue(aid, out var entry) && act.RemainingPhaseTicks > 0)
            {
                if (stagedActive.TryGetValue(aid, out var prev))
                {
                    GameplayTagUtility.DecrementTagCounts(stagedOwnedTagCounts, prev.Entry.ExpandedOwnedTags);
                }

                stagedActive[aid] = new ActiveInstance
                {
                    Entry = entry,
                    InstanceSeq = act.InstanceSeq,
                    TargetIds = act.TargetIds is null || act.TargetIds.Count == 0 ? [] : act.TargetIds.ToArray(),
                    Phase = act.Phase,
                    RemainingPhaseTicks = act.RemainingPhaseTicks,
                    ElapsedTicks = act.ElapsedTicks,
                };
                GameplayTagUtility.IncrementTagCounts(stagedOwnedTagCounts, entry.ExpandedOwnedTags);
                maxSeq = Math.Max(maxSeq, act.InstanceSeq);
            }
        }

        foreach (var pair in stagedBases)
        {
            _attributes[pair.Key].BaseValue = pair.Value;
        }

        ClampAllAttributesDeterministic();

        _looseTags.Clear();
        _looseTagCounts.Clear();
        foreach (var tag in snapshot.LooseTags)
        {
            if (!string.IsNullOrWhiteSpace(tag))
            {
                AddLooseTagNormalized(tag.Trim());
            }
        }

        _cooldowns.Clear();
        foreach (var cd in snapshot.Cooldowns)
        {
            if (cd is null || string.IsNullOrWhiteSpace(cd.AbilityId))
            {
                continue;
            }

            var aid = cd.AbilityId.Trim();
            if (_catalog.TryGetValue(aid, out var entry) && entry.Definition.MaxCharges == 0 && cd.RemainingTicks > 0)
            {
                _cooldowns[aid] = cd.RemainingTicks;
            }
        }

        // 先将全部充能池重置为满格，防止快照省略条目时残留旧状态
        foreach (var pair in _charges)
        {
            pair.Value.Remaining = _catalog[pair.Key].Definition.MaxCharges;
            pair.Value.RechargeTicks = 0;
        }

        if (snapshot.Charges is not null)
        {
            foreach (var rec in snapshot.Charges)
            {
                if (rec is null || string.IsNullOrWhiteSpace(rec.AbilityId))
                {
                    continue;
                }

                var aid = rec.AbilityId.Trim();
                if (_catalog.TryGetValue(aid, out var entry)
                    && entry.Definition.MaxCharges > 0
                    && _charges.TryGetValue(aid, out var cs))
                {
                    var def = entry.Definition;
                    cs.Remaining = Math.Clamp(rec.RemainingCharges, 0, def.MaxCharges);
                    if (cs.Remaining < def.MaxCharges && def.CooldownTicks > 0)
                    {
                        cs.RechargeTicks = rec.RechargeRemainingTicks > 0
                            ? Math.Min(rec.RechargeRemainingTicks, def.CooldownTicks)
                            : def.CooldownTicks;
                    }
                    else
                    {
                        cs.RechargeTicks = 0;
                    }
                }
            }
        }

        _active.Clear();
        foreach (var pair in stagedActive)
        {
            _active[pair.Key] = pair.Value;
        }

        _activeOwnedTagCounts.Clear();
        foreach (var pair in stagedOwnedTagCounts)
        {
            _activeOwnedTagCounts[pair.Key] = pair.Value;
        }

        _nextInstanceSeq = Math.Max(Math.Max(1, snapshot.NextInstanceSeq), maxSeq + 1);
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), FoundationJsonContext.PortableDefault.AbilitySystemSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, FoundationJsonContext.PortableDefault.AbilitySystemSnapshot, out var snapshot)
            || snapshot is null)
        {
            return false;
        }

        Restore(snapshot);
        return true;
    }

    private void RegisterAttributeInternal(AbilityAttributeSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentException.ThrowIfNullOrWhiteSpace(spec.Id);
        if (double.IsNaN(spec.BaseValue) || double.IsInfinity(spec.BaseValue))
        {
            throw new ArgumentOutOfRangeException(nameof(spec), $"Attribute '{spec.Id}' BaseValue must be finite.");
        }

        var id = spec.Id.Trim();
        _attributes[id] = new AttributeSlot
        {
            Id = id,
            BaseValue = spec.BaseValue,
            MinValue = spec.MinValue,
            MaxValue = spec.MaxValue,
            MaxAttributeId = string.IsNullOrWhiteSpace(spec.MaxAttributeId) ? null : spec.MaxAttributeId.Trim(),
        };
    }

    private double ClampAttributeValue(AttributeSlot slot, double raw, bool isCurrentEval)
    {
        var result = raw;
        if (slot.MinValue.HasValue && result < slot.MinValue.Value)
        {
            result = slot.MinValue.Value;
        }

        double? effectiveMax = slot.MaxValue;
        if (slot.MaxAttributeId is not null
            && !string.Equals(slot.MaxAttributeId, slot.Id, StringComparison.Ordinal)
            && _attributes.ContainsKey(slot.MaxAttributeId))
        {
            var refMax = isCurrentEval ? GetAttributeCurrent(slot.MaxAttributeId) : GetAttributeBase(slot.MaxAttributeId);
            effectiveMax = effectiveMax.HasValue ? Math.Min(effectiveMax.Value, refMax) : refMax;
        }

        if (slot.MinValue.HasValue && effectiveMax.HasValue && effectiveMax.Value < slot.MinValue.Value)
        {
            effectiveMax = slot.MinValue.Value;
        }

        if (effectiveMax.HasValue && result > effectiveMax.Value)
        {
            result = effectiveMax.Value;
        }

        return result;
    }

    private void ValidateNoMaxAttributeCycles()
    {
        var state = new Dictionary<string, int>(_attributes.Count, StringComparer.Ordinal);
        foreach (var id in _attributes.Keys.OrderBy(static k => k, StringComparer.Ordinal))
        {
            if (state.ContainsKey(id))
            {
                continue;
            }

            var current = id;
            while (current is not null)
            {
                if (state.TryGetValue(current, out var s))
                {
                    if (s == 1)
                    {
                        throw new InvalidOperationException($"Circular MaxAttributeId dependency detected involving '{current}'.");
                    }

                    break;
                }

                state[current] = 1;
                var next = _attributes[current].MaxAttributeId;
                if (next is null || !_attributes.ContainsKey(next))
                {
                    break;
                }

                current = next;
            }

            var mark = id;
            while (mark is not null && state.TryGetValue(mark, out var ms) && ms == 1)
            {
                state[mark] = 2;
                mark = _attributes[mark].MaxAttributeId;
                if (mark is null || !_attributes.ContainsKey(mark))
                {
                    break;
                }
            }
        }
    }

    private void ClampAllAttributesDeterministic()
    {
        if (_attributes.Count == 0)
        {
            return;
        }

        // 按 MaxAttributeId 依赖拓扑序（先钳制上限源属性，再钳制派生属性）确定性收敛。
        var visited = new HashSet<string>(_attributes.Count, StringComparer.Ordinal);
        var keys = _attributes.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToArray();
        for (var i = 0; i < keys.Length; i++)
        {
            ClampAttributePostOrder(keys[i], visited);
        }
    }

    private void ClampAttributePostOrder(string id, HashSet<string> visited)
    {
        if (!visited.Add(id))
        {
            return;
        }

        var slot = _attributes[id];
        if (slot.MaxAttributeId is not null && _attributes.ContainsKey(slot.MaxAttributeId))
        {
            ClampAttributePostOrder(slot.MaxAttributeId, visited);
        }

        slot.BaseValue = ClampAttributeValue(slot, slot.BaseValue, isCurrentEval: false);
    }

    private bool AddLooseTagNormalized(string key)
    {
        if (!_looseTags.Add(key))
        {
            return false;
        }

        UpdateLooseTagCounts(key, increment: true);
        return true;
    }

    private void DecrementLooseTagCounts(string key) => UpdateLooseTagCounts(key, increment: false);

    private void UpdateLooseTagCounts(string key, bool increment)
    {
        var list = _tagScratchInUse ? new List<string>(4) : _scratchTags;
        var ownedScratch = !_tagScratchInUse;
        if (ownedScratch)
        {
            _tagScratchInUse = true;
        }

        try
        {
            list.Clear();
            GameplayTagUtility.ExpandSingleTag(key, list);
            if (increment)
            {
                GameplayTagUtility.IncrementTagCounts(_looseTagCounts, list);
            }
            else
            {
                GameplayTagUtility.DecrementTagCounts(_looseTagCounts, list);
            }
        }
        finally
        {
            if (ownedScratch)
            {
                _tagScratchInUse = false;
            }
        }
    }

    private int CancelBySingleTag(string normalizedTag)
    {
        if (_active.Count == 0)
        {
            return 0;
        }

        var reentrant = _cancelDepth > 0 || _tickDepth > 0;
        _cancelDepth++;
        try
        {
            var keys = reentrant ? new List<string>(_active.Count) : _scratchKeys;
            keys.Clear();
            foreach (var k in _active.Keys)
            {
                keys.Add(k);
            }

            if (keys.Count > 1)
            {
                keys.Sort(StringComparer.Ordinal);
            }

            var canceled = 0;
            for (var i = 0; i < keys.Count; i++)
            {
                var id = keys[i];
                if (_active.TryGetValue(id, out var inst)
                    && inst.Entry.ExpandedTagSet.Contains(normalizedTag)
                    && TryCancel(id))
                {
                    canceled++;
                }
            }

            return canceled;
        }
        finally
        {
            _cancelDepth--;
        }
    }

    private int CancelByTagList(IReadOnlyList<string> normalizedTargetTags)
    {
        if (_active.Count == 0 || normalizedTargetTags.Count == 0)
        {
            return 0;
        }

        var reentrant = _cancelDepth > 0 || _tickDepth > 0;
        _cancelDepth++;
        try
        {
            var keys = reentrant ? new List<string>(_active.Count) : _scratchKeys;
            keys.Clear();
            foreach (var k in _active.Keys)
            {
                keys.Add(k);
            }

            if (keys.Count > 1)
            {
                keys.Sort(StringComparer.Ordinal);
            }

            var canceled = 0;
            for (var i = 0; i < keys.Count; i++)
            {
                var id = keys[i];
                if (!_active.TryGetValue(id, out var inst) || inst.Entry.ExpandedTagSet.Count == 0)
                {
                    continue;
                }

                var matched = false;
                for (var t = 0; t < normalizedTargetTags.Count; t++)
                {
                    if (inst.Entry.ExpandedTagSet.Contains(normalizedTargetTags[t]))
                    {
                        matched = true;
                        break;
                    }
                }

                if (matched && TryCancel(id))
                {
                    canceled++;
                }
            }

            return canceled;
        }
        finally
        {
            _cancelDepth--;
        }
    }

    private bool TryTransitionToNextPhase(ActiveInstance inst)
    {
        var oldPhase = inst.Phase;
        var def = inst.Definition;
        if (oldPhase == AbilityPhase.Startup)
        {
            if (def.ActiveTicks > 0)
            {
                inst.Phase = AbilityPhase.Active;
                inst.RemainingPhaseTicks = def.ActiveTicks;
                PublishEvent(PhaseChangedEventTopic, new AbilityPhaseChangedEvent(def.Id, inst.InstanceSeq, oldPhase, AbilityPhase.Active));
                EmitExecutionWindow(inst);
                return true;
            }

            if (def.RecoveryTicks > 0)
            {
                inst.Phase = AbilityPhase.Recovery;
                inst.RemainingPhaseTicks = def.RecoveryTicks;
                PublishEvent(PhaseChangedEventTopic, new AbilityPhaseChangedEvent(def.Id, inst.InstanceSeq, oldPhase, AbilityPhase.Recovery));
                return true;
            }

            return false;
        }

        if (oldPhase == AbilityPhase.Active && def.RecoveryTicks > 0)
        {
            inst.Phase = AbilityPhase.Recovery;
            inst.RemainingPhaseTicks = def.RecoveryTicks;
            PublishEvent(PhaseChangedEventTopic, new AbilityPhaseChangedEvent(def.Id, inst.InstanceSeq, oldPhase, AbilityPhase.Recovery));
            return true;
        }

        return false;
    }

    private void EmitExecutionWindow(ActiveInstance inst)
    {
        var def = inst.Definition;
        PublishEvent(ExecutionWindowEventTopic, new AbilityExecutionWindowEvent(def.Id, inst.InstanceSeq, def.ActiveTicks, inst.TargetIds, def.CueId));
        PublishCue(def.CueId, def.Id, inst.InstanceSeq, "execution_window", inst.TargetIds);
    }

    private void ApplyEffects(IReadOnlyList<AbilityAppliedEffectSpec>? specs)
    {
        if (specs is null || specs.Count == 0)
        {
            return;
        }

        var fx = ResolveStatusEffects();
        if (fx is null)
        {
            return;
        }

        for (var i = 0; i < specs.Count; i++)
        {
            fx.Apply(specs[i].EffectId, specs[i].DurationTicks);
        }
    }

    private StatusEffectContainer? ResolveStatusEffects()
    {
        if (_explicitStatusEffects is not null)
        {
            return _explicitStatusEffects;
        }

        if (_runtimeContext is not null && _runtimeContext.TryGetService<StatusEffectContainer>(out var registered))
        {
            return registered;
        }

        return null;
    }

    private void PublishCue(string? cueId, string abilityId, long seq, string trigger, IReadOnlyList<string> targetIds)
    {
        if (string.IsNullOrWhiteSpace(cueId))
        {
            return;
        }

        PublishEvent(CueEventTopic, new AbilityCueEvent(cueId.Trim(), abilityId, seq, trigger, targetIds));
    }

    private void PublishEvent<TPayload>(string topic, TPayload payload) =>
        _runtimeContext?.Events.Publish(topic, payload);

    private static string[] NormalizeTagFilter(IReadOnlyList<string>? rawTags)
    {
        if (rawTags is null || rawTags.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<string>(rawTags.Count);
        for (var i = 0; i < rawTags.Count; i++)
        {
            var raw = rawTags[i];
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var trimmed = raw.Trim();
            if (seen.Add(trimmed))
            {
                list.Add(trimmed);
            }
        }

        return list.Count == 0 ? [] : [.. list];
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_explicitStatusEffects is not null)
        {
            _explicitStatusEffects.PeriodicTriggered -= HandlePeriodicTrigger;
        }
    }

    internal void DetachExternalStatusEffects()
    {
        if (_explicitStatusEffects is not null)
        {
            _explicitStatusEffects.PeriodicTriggered -= HandlePeriodicTrigger;
        }
    }

    internal void AttachExternalStatusEffects()
    {
        if (_explicitStatusEffects is not null && !_disposed)
        {
            _explicitStatusEffects.PeriodicTriggered -= HandlePeriodicTrigger;
            _explicitStatusEffects.PeriodicTriggered += HandlePeriodicTrigger;
        }
    }
}

/// <summary>模块化运行时下的通用能力系统适配器（支持瞬发/回合/动作/策略全品类）。</summary>
public sealed class GameplayAbilityCapability : IGameCapability
{
    private IDisposable? _periodicSubscription;

    public GameplayAbilityCapability(
        IEnumerable<GameplayAbilityDefinition> definitions,
        IEnumerable<AbilityAttributeSpec>? attributes = null,
        StatusEffectContainer? statusEffects = null)
    {
        System = new GameplayAbilitySystem(definitions, attributes, statusEffects);
    }

    public string Id => GameplayAbilitySystem.DefaultExtensionModuleId;
    public int SchemaVersion => 1;
    public GameplayAbilitySystem System { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        System.BindContext(context);
        context.RegisterService(System);
        context.RegisterService(this);
        if (!System.HasExplicitStatusEffects)
        {
            _periodicSubscription = context.Events.Subscribe<StatusEffectPeriodicTrigger>(
                StatusEffectContainer.PeriodicEventTopic,
                System.HandlePeriodicTrigger);
        }
        else
        {
            System.AttachExternalStatusEffects();
        }
    }

    public void Teardown(ModularRuntimeContext context)
    {
        _periodicSubscription?.Dispose();
        _periodicSubscription = null;
        System.DetachExternalStatusEffects();
        System.BindContext(null);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            FoundationJsonContext.PortableDefault.AbilitySystemSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(FoundationJsonContext.PortableDefault.AbilitySystemSnapshot);
        System.Restore(snapshot);
    }
}
