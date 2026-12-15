using Game.Core.Model;
using Game.Core.Runtime;
using Game.Core.Serialization;
using Game.Core.StatusEffects;

namespace Game.Core.Abilities;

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
    BlockedByTag = 4,
    MissingRequiredTag = 5,
    InsufficientCost = 6,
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
    int StartupTicks = 0,
    int ActiveTicks = 1,
    int RecoveryTicks = 0,
    bool CanCancelInRecovery = true,
    IReadOnlyList<AbilityAppliedEffectSpec>? SelfEffectsOnActivate = null,
    IReadOnlyList<AbilityAppliedEffectSpec>? SelfEffectsOnHit = null,
    string? CueId = null);

public readonly record struct AbilityActivationResult(
    bool Success,
    AbilityActivationRejectionReason Reason = AbilityActivationRejectionReason.None,
    string? Detail = null,
    long InstanceSeq = 0);

public sealed record AbilityActivatedEvent(
    string AbilityId,
    long InstanceSeq,
    AbilityPhase InitialPhase,
    string? CueId);

public sealed record AbilityPhaseChangedEvent(
    string AbilityId,
    long InstanceSeq,
    AbilityPhase OldPhase,
    AbilityPhase NewPhase);

public sealed record AbilityHitboxWindowEvent(
    string AbilityId,
    long InstanceSeq,
    int ActiveTicks,
    string? CueId);

public sealed record AbilityHitConfirmedEvent(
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
    string Trigger);

public sealed record AbilityCooldownRecord(string AbilityId, int RemainingTicks);

public sealed record ActiveAbilityRecord(
    string AbilityId,
    long InstanceSeq,
    AbilityPhase Phase,
    int RemainingPhaseTicks,
    int ElapsedTicks);

public sealed record AbilitySystemSnapshot(
    long NextInstanceSeq,
    IReadOnlyDictionary<string, double> AttributeBases,
    IReadOnlyList<string> LooseTags,
    IReadOnlyList<AbilityCooldownRecord> Cooldowns,
    IReadOnlyList<ActiveAbilityRecord> ActiveAbilities);

/// <summary>
/// 跨品类引擎无关类 UE GAS（Gameplay Ability System）技能、属性与 Tag 裁决系统：
/// 统一管理属性集（Base/Current/Clamp）、Tag 激活门控与互斥打断、原子开销与冷却、
/// Startup → Active → Recovery 确定性时间轴与 GameplayCue 事件通知，可独立或搭配
/// <see cref="StatusEffectContainer"/> 与 <see cref="Game.Core.Simulation.FixedStepScheduler"/> 运行。
/// </summary>
public sealed class GameplayAbilitySystem
{
    public const string DefaultExtensionModuleId = "core.abilities.gas";
    public const string ActivatedEventTopic = "ability.activated";
    public const string PhaseChangedEventTopic = "ability.phase_changed";
    public const string HitboxWindowEventTopic = "ability.hitbox_window";
    public const string HitConfirmedEventTopic = "ability.hit_confirmed";
    public const string EndedEventTopic = "ability.ended";
    public const string CueEventTopic = "ability.cue";

    private readonly Dictionary<string, GameplayAbilityDefinition> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, AttributeSlot> _attributes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _cooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveInstance> _active = new(StringComparer.Ordinal);
    private readonly HashSet<string> _looseTags = new(StringComparer.Ordinal);
    private readonly StatusEffectContainer? _explicitStatusEffects;
    private ModularRuntimeContext? _runtimeContext;
    private long _nextInstanceSeq = 1;

    private sealed class AttributeSlot
    {
        public required string Id { get; init; }
        public double BaseValue { get; set; }
        public double? MinValue { get; init; }
        public double? MaxValue { get; init; }
        public string? MaxAttributeId { get; init; }
    }

    private sealed class ActiveInstance
    {
        public required GameplayAbilityDefinition Definition { get; init; }
        public required long InstanceSeq { get; init; }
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

        if (attributes is not null)
        {
            foreach (var attr in attributes)
            {
                RegisterAttributeInternal(attr);
            }

            foreach (var slot in _attributes.Values)
            {
                slot.BaseValue = ClampAttributeValue(slot, slot.BaseValue, isCurrentEval: false);
            }
        }

        foreach (var def in definitions)
        {
            ArgumentNullException.ThrowIfNull(def);
            ArgumentException.ThrowIfNullOrWhiteSpace(def.Id);
            var id = def.Id.Trim();
            if (def.CooldownTicks < 0 || def.StartupTicks < 0 || def.ActiveTicks < 0 || def.RecoveryTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(definitions), $"Ability '{id}' ticks cannot be negative.");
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

            _catalog[id] = def with { Id = id };
        }
    }

    public int ActiveAbilityCount => _active.Count;

    internal void BindContext(ModularRuntimeContext context) => _runtimeContext = context;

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
        return _looseTags.Add(tag.Trim());
    }

    public bool RemoveLooseTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return _looseTags.Remove(tag.Trim());
    }

    public bool HasTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var key = tag.Trim();
        if (_looseTags.Contains(key))
        {
            return true;
        }

        foreach (var inst in _active.Values)
        {
            if (ContainsTag(inst.Definition.ActivationOwnedTags, key))
            {
                return true;
            }
        }

        var fx = ResolveStatusEffects();
        return fx is not null && fx.HasTag(key);
    }

    public int GetCooldownRemainingTicks(string abilityId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        return _cooldowns.TryGetValue(abilityId.Trim(), out var remaining) ? remaining : 0;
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
        if (!_catalog.TryGetValue(key, out var def))
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.UnknownAbility, key);
        }

        if (_active.ContainsKey(key))
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.AlreadyActive, key);
        }

        if (_cooldowns.TryGetValue(key, out var cd) && cd > 0)
        {
            return new AbilityActivationResult(false, AbilityActivationRejectionReason.CooldownRemaining, key);
        }

        // 检查正在运行技能施加的 BlockAbilitiesWithTags
        if (def.Tags is not null)
        {
            foreach (var running in _active.Values)
            {
                var blockedByRunning = running.Definition.BlockAbilitiesWithTags;
                if (blockedByRunning is null)
                {
                    continue;
                }

                foreach (var abilityTag in def.Tags)
                {
                    if (ContainsTag(blockedByRunning, abilityTag))
                    {
                        return new AbilityActivationResult(false, AbilityActivationRejectionReason.BlockedByTag, abilityTag);
                    }
                }
            }
        }

        if (def.ActivationBlockedTags is not null)
        {
            foreach (var blockedTag in def.ActivationBlockedTags)
            {
                if (!string.IsNullOrWhiteSpace(blockedTag) && HasTag(blockedTag))
                {
                    return new AbilityActivationResult(false, AbilityActivationRejectionReason.BlockedByTag, blockedTag.Trim());
                }
            }
        }

        if (def.ActivationRequiredTags is not null)
        {
            foreach (var reqTag in def.ActivationRequiredTags)
            {
                if (!string.IsNullOrWhiteSpace(reqTag) && !HasTag(reqTag))
                {
                    return new AbilityActivationResult(false, AbilityActivationRejectionReason.MissingRequiredTag, reqTag.Trim());
                }
            }
        }

        if (def.Costs is not null)
        {
            foreach (var cost in def.Costs)
            {
                if (!_attributes.ContainsKey(cost.AttributeId.Trim()) || GetAttributeCurrent(cost.AttributeId) + 1e-9 < cost.Amount)
                {
                    return new AbilityActivationResult(false, AbilityActivationRejectionReason.InsufficientCost, cost.AttributeId.Trim());
                }
            }
        }

        return new AbilityActivationResult(true);
    }

    public AbilityActivationResult TryActivate(string abilityId)
    {
        var check = CanActivate(abilityId);
        if (!check.Success)
        {
            return check;
        }

        var key = abilityId.Trim();
        var def = _catalog[key];

        // 先打断匹配 CancelAbilitiesWithTags 的活跃技能
        if (def.CancelAbilitiesWithTags is { Count: > 0 })
        {
            CancelByAnyTag(def.CancelAbilitiesWithTags);
        }

        // 原子扣减消耗并启动冷却
        if (def.Costs is not null)
        {
            foreach (var cost in def.Costs)
            {
                ModifyAttributeBase(cost.AttributeId, -cost.Amount);
            }
        }

        if (def.CooldownTicks > 0)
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
            // 瞬发技能：立即激发 Cue 与结束事件
            PublishCue(def.CueId, key, seq, "instant");
            PublishEvent(ActivatedEventTopic, new AbilityActivatedEvent(key, seq, AbilityPhase.Active, def.CueId));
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
            Definition = def,
            InstanceSeq = seq,
            Phase = initialPhase,
            RemainingPhaseTicks = initialTicks,
            ElapsedTicks = 0,
        };
        _active[key] = instance;

        PublishEvent(ActivatedEventTopic, new AbilityActivatedEvent(key, seq, initialPhase, def.CueId));
        PublishCue(def.CueId, key, seq, "activate");
        if (initialPhase == AbilityPhase.Active)
        {
            EmitHitboxWindow(instance);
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

        // 递减全部冷却
        if (_cooldowns.Count > 0)
        {
            var expiredCooldowns = new List<string>();
            foreach (var key in _cooldowns.Keys.ToArray())
            {
                var next = _cooldowns[key] - deltaTicks;
                if (next <= 0)
                {
                    expiredCooldowns.Add(key);
                }
                else
                {
                    _cooldowns[key] = next;
                }
            }

            foreach (var key in expiredCooldowns)
            {
                _cooldowns.Remove(key);
            }
        }

        if (_active.Count == 0)
        {
            return 0;
        }

        var completedCount = 0;
        var orderedKeys = _active.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToArray();
        foreach (var id in orderedKeys)
        {
            if (!_active.TryGetValue(id, out var inst))
            {
                continue;
            }

            var remainingDelta = deltaTicks;
            while (remainingDelta > 0)
            {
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
                    _active.Remove(id);
                    completedCount++;
                    PublishEvent(EndedEventTopic, new AbilityEndedEvent(id, inst.InstanceSeq, WasCanceled: false));
                    break;
                }
            }
        }

        return completedCount;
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
        PublishEvent(EndedEventTopic, new AbilityEndedEvent(key, inst.InstanceSeq, WasCanceled: true));
        return true;
    }

    public int CancelByTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return CancelByAnyTag([tag]);
    }

    public void ConfirmHit(string abilityId, IReadOnlyList<string> targetIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(abilityId);
        ArgumentNullException.ThrowIfNull(targetIds);
        var key = abilityId.Trim();
        if (!_catalog.TryGetValue(key, out var def))
        {
            throw new KeyNotFoundException($"Unknown ability '{key}'.");
        }

        var seq = _active.TryGetValue(key, out var inst) ? inst.InstanceSeq : 0L;
        ApplyEffects(def.SelfEffectsOnHit);
        PublishEvent(HitConfirmedEventTopic, new AbilityHitConfirmedEvent(key, seq, targetIds.ToArray()));
        PublishCue(def.CueId, key, seq, "hit_confirmed");
    }

    public AbilitySystemSnapshot ToSnapshot()
    {
        var attrs = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in _attributes.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            attrs[pair.Key] = pair.Value.BaseValue;
        }

        var loose = _looseTags.OrderBy(static t => t, StringComparer.Ordinal).ToArray();
        var cds = _cooldowns
            .OrderBy(static p => p.Key, StringComparer.Ordinal)
            .Select(static p => new AbilityCooldownRecord(p.Key, p.Value))
            .ToArray();
        var actives = _active.Values
            .OrderBy(static a => a.InstanceSeq)
            .Select(static a => new ActiveAbilityRecord(
                a.Definition.Id,
                a.InstanceSeq,
                a.Phase,
                a.RemainingPhaseTicks,
                a.ElapsedTicks))
            .ToArray();

        return new AbilitySystemSnapshot(_nextInstanceSeq, attrs, loose, cds, actives);
    }

    public void Restore(AbilitySystemSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _nextInstanceSeq = Math.Max(1, snapshot.NextInstanceSeq);

        foreach (var pair in snapshot.AttributeBases)
        {
            if (_attributes.TryGetValue(pair.Key, out var slot)
                && !double.IsNaN(pair.Value)
                && !double.IsInfinity(pair.Value))
            {
                slot.BaseValue = pair.Value;
            }
        }

        // 先写全部基值再统一钳制，防止 hp 在 max_hp 之前恢复时被旧上限误裁
        foreach (var slot in _attributes.Values)
        {
            slot.BaseValue = ClampAttributeValue(slot, slot.BaseValue, isCurrentEval: false);
        }

        _looseTags.Clear();
        foreach (var tag in snapshot.LooseTags)
        {
            if (!string.IsNullOrWhiteSpace(tag))
            {
                _looseTags.Add(tag.Trim());
            }
        }

        _cooldowns.Clear();
        foreach (var cd in snapshot.Cooldowns)
        {
            if (_catalog.ContainsKey(cd.AbilityId) && cd.RemainingTicks > 0)
            {
                _cooldowns[cd.AbilityId] = cd.RemainingTicks;
            }
        }

        _active.Clear();
        foreach (var act in snapshot.ActiveAbilities)
        {
            if (_catalog.TryGetValue(act.AbilityId, out var def) && act.RemainingPhaseTicks > 0)
            {
                _active[act.AbilityId] = new ActiveInstance
                {
                    Definition = def,
                    InstanceSeq = act.InstanceSeq,
                    Phase = act.Phase,
                    RemainingPhaseTicks = act.RemainingPhaseTicks,
                    ElapsedTicks = act.ElapsedTicks,
                };
            }
        }
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), GameCoreJsonContext.PortableDefault.AbilitySystemSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, GameCoreJsonContext.PortableDefault.AbilitySystemSnapshot, out var snapshot)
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
        var slot = new AttributeSlot
        {
            Id = id,
            BaseValue = spec.BaseValue,
            MinValue = spec.MinValue,
            MaxValue = spec.MaxValue,
            MaxAttributeId = string.IsNullOrWhiteSpace(spec.MaxAttributeId) ? null : spec.MaxAttributeId.Trim(),
        };
        _attributes[id] = slot;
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

        if (effectiveMax.HasValue && result > effectiveMax.Value)
        {
            result = effectiveMax.Value;
        }

        return result;
    }

    private int CancelByAnyTag(IReadOnlyList<string> targetTags)
    {
        var canceled = 0;
        var keys = _active.Keys.OrderBy(static k => k, StringComparer.Ordinal).ToArray();
        foreach (var id in keys)
        {
            if (!_active.TryGetValue(id, out var inst) || inst.Definition.Tags is null)
            {
                continue;
            }

            var matched = false;
            foreach (var tag in inst.Definition.Tags)
            {
                if (ContainsTag(targetTags, tag))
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
                EmitHitboxWindow(inst);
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

    private void EmitHitboxWindow(ActiveInstance inst)
    {
        var def = inst.Definition;
        PublishEvent(HitboxWindowEventTopic, new AbilityHitboxWindowEvent(def.Id, inst.InstanceSeq, def.ActiveTicks, def.CueId));
        PublishCue(def.CueId, def.Id, inst.InstanceSeq, "hitbox_window");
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

        foreach (var eff in specs)
        {
            fx.Apply(eff.EffectId, eff.DurationTicks);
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

    private void PublishCue(string? cueId, string abilityId, long seq, string trigger)
    {
        if (string.IsNullOrWhiteSpace(cueId))
        {
            return;
        }

        PublishEvent(CueEventTopic, new AbilityCueEvent(cueId.Trim(), abilityId, seq, trigger));
    }

    private void PublishEvent<TPayload>(string topic, TPayload payload) =>
        _runtimeContext?.Events.Publish(topic, payload);

    private static bool ContainsTag(IReadOnlyList<string>? list, string tag)
    {
        if (list is null)
        {
            return false;
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i]?.Trim(), tag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>模块化运行时下的跨品类类 UE GAS 能力适配器。</summary>
public sealed class GameplayAbilityCapability : IGameCapability
{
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
        System.BindContext(context);
        context.RegisterService(System);
        context.RegisterService(this);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            GameCoreJsonContext.PortableDefault.AbilitySystemSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(GameCoreJsonContext.PortableDefault.AbilitySystemSnapshot);
        System.Restore(snapshot);
    }
}
