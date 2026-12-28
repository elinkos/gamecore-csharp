using Game.Foundation.Model;
using Game.Foundation.Serialization;

using Game.Foundation;

namespace Game.Foundation.StatusEffects;

public enum StatusEffectStackPolicy
{
    Refresh = 0,
    Replace = 1,
    Stack = 2,
}

public enum StatModifierOperation
{
    Flat = 0,
    PercentAdd = 1,
    Multiply = 2,
    Override = 3,
}

public sealed record StatModifierSpec(
    string StatId,
    StatModifierOperation Operation,
    double Value);

public sealed record StatusEffectDefinition(
    string Id,
    IReadOnlyList<string> Tags,
    StatusEffectStackPolicy StackPolicy = StatusEffectStackPolicy.Refresh,
    int MaxStacks = 1,
    IReadOnlyList<StatModifierSpec>? Modifiers = null,
    int PeriodTicks = 0,
    string? PeriodicAttributeId = null,
    double PeriodicDelta = 0.0,
    bool TriggerPeriodicOnApply = false,
    bool ScalePeriodicByStacks = true);

public sealed record StatusEffectPeriodicTrigger(
    string EffectId,
    string AttributeId,
    double TotalDelta,
    int Stacks);

public sealed record StatusEffectInstanceRecord(
    string Id,
    int Stacks,
    int RemainingTicks,
    bool IsPermanent,
    long AppliedSequence,
    int NextPeriodTicks = 0);

public sealed record StatusEffectSnapshot(
    long NextSequence,
    IReadOnlyList<StatusEffectInstanceRecord> ActiveEffects);

/// <summary>
/// 跨品类通用状态效果与属性修饰器容器：适用于回合战斗、卡牌/肉鸽 Buff、动作状态异常或模拟经营全局加减益。
/// 支持 O(1) 预展开层级父子 Tag 匹配（如 "state.debuff" 匹配 "state.debuff.stun"）与零空转开销周期性属性效果（DoT/HoT）。
/// </summary>
public sealed class StatusEffectContainer
{
    public const string DefaultExtensionModuleId = "core.status_effects";
    public const string PeriodicEventTopic = "status_effects.periodic";

    private readonly Dictionary<string, CatalogEntry> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveEffect> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _activeTagRefCounts = new(StringComparer.Ordinal);
    private readonly List<string> _scratchExpired = new(8);
    private readonly List<ActiveEffect> _scratchPeriodic = new(8);
    private int _tickDepth;
    private int _activePeriodicCount;
    private long _nextSequence = 1;

    private sealed class CatalogEntry
    {
        public required StatusEffectDefinition Definition { get; init; }
        public required IReadOnlyList<string> ExpandedTags { get; init; }
        public required HashSet<string> ExpandedTagSet { get; init; }
    }

    private sealed class ActiveEffect
    {
        public required CatalogEntry Entry { get; init; }
        public StatusEffectDefinition Definition => Entry.Definition;
        public int Stacks { get; set; }
        public int RemainingTicks { get; set; }
        public bool IsPermanent { get; set; }
        public long AppliedSequence { get; set; }
        public int NextPeriodTicks { get; set; }
    }

    /// <summary>周期性属性效果（DoT / HoT）触达周期时触发的事件；零订阅无任何开销。</summary>
    public event Action<StatusEffectPeriodicTrigger>? PeriodicTriggered;

    public StatusEffectContainer(IEnumerable<StatusEffectDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        foreach (var def in definitions)
        {
            ArgumentNullException.ThrowIfNull(def);
            ArgumentException.ThrowIfNullOrWhiteSpace(def.Id);
            if (def.MaxStacks < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(definitions), $"Effect '{def.Id}' MaxStacks must be >= 1.");
            }

            if (def.PeriodTicks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(definitions), $"Effect '{def.Id}' PeriodTicks cannot be negative.");
            }

            if (double.IsNaN(def.PeriodicDelta) || double.IsInfinity(def.PeriodicDelta))
            {
                throw new ArgumentOutOfRangeException(nameof(definitions), $"Effect '{def.Id}' PeriodicDelta must be finite.");
            }

            if (def.PeriodTicks > 0 && string.IsNullOrWhiteSpace(def.PeriodicAttributeId))
            {
                throw new ArgumentException($"Effect '{def.Id}' with PeriodTicks > 0 requires PeriodicAttributeId.", nameof(definitions));
            }

            var id = def.Id.Trim();
            IReadOnlyList<StatModifierSpec>? normalizedMods = null;
            if (def.Modifiers is not null && def.Modifiers.Count > 0)
            {
                var modsCopy = new StatModifierSpec[def.Modifiers.Count];
                for (var i = 0; i < def.Modifiers.Count; i++)
                {
                    var mod = def.Modifiers[i];
                    ArgumentNullException.ThrowIfNull(mod);
                    ArgumentException.ThrowIfNullOrWhiteSpace(mod.StatId);
                    if (double.IsNaN(mod.Value) || double.IsInfinity(mod.Value))
                    {
                        throw new ArgumentOutOfRangeException(nameof(definitions), $"Effect '{id}' modifier value must be finite.");
                    }

                    if (!Enum.IsDefined(mod.Operation))
                    {
                        throw new ArgumentOutOfRangeException(nameof(definitions), $"Effect '{id}' modifier operation '{mod.Operation}' is invalid.");
                    }

                    modsCopy[i] = mod with { StatId = mod.StatId.Trim() };
                }

                normalizedMods = modsCopy;
            }

            var normalized = def with
            {
                Id = id,
                Modifiers = normalizedMods,
                PeriodicAttributeId = string.IsNullOrWhiteSpace(def.PeriodicAttributeId) ? null : def.PeriodicAttributeId.Trim(),
            };
            var expanded = GameplayTagUtility.ExpandTagList(def.Tags);
            _catalog[id] = new CatalogEntry
            {
                Definition = normalized,
                ExpandedTags = expanded,
                ExpandedTagSet = new HashSet<string>(expanded, StringComparer.Ordinal),
            };
        }
    }

    public int ActiveCount => _active.Count;

    public int Apply(string effectId, int? durationTicks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        var key = effectId.Trim();
        if (!_catalog.TryGetValue(key, out var entry))
        {
            throw new KeyNotFoundException($"Unknown status effect definition '{key}'.");
        }

        var def = entry.Definition;
        if (durationTicks is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(durationTicks), "DurationTicks must be null (permanent) or >= 1.");
        }

        var isPermanent = durationTicks is null;
        var remaining = durationTicks ?? 0;
        var shouldFireInitialPeriod = false;

        if (_active.TryGetValue(key, out var existing))
        {
            switch (def.StackPolicy)
            {
                case StatusEffectStackPolicy.Refresh:
                    if (isPermanent)
                    {
                        existing.IsPermanent = true;
                        existing.RemainingTicks = 0;
                    }
                    else if (!existing.IsPermanent)
                    {
                        existing.RemainingTicks = Math.Max(existing.RemainingTicks, remaining);
                    }
                    break;

                case StatusEffectStackPolicy.Replace:
                    existing.Stacks = 1;
                    existing.IsPermanent = isPermanent;
                    existing.RemainingTicks = remaining;
                    existing.AppliedSequence = _nextSequence++;
                    existing.NextPeriodTicks = def.PeriodTicks;
                    shouldFireInitialPeriod = def.PeriodTicks > 0 && def.TriggerPeriodicOnApply;
                    break;

                case StatusEffectStackPolicy.Stack:
                    existing.Stacks = Math.Min(def.MaxStacks, existing.Stacks + 1);
                    if (isPermanent)
                    {
                        existing.IsPermanent = true;
                        existing.RemainingTicks = 0;
                    }
                    else if (!existing.IsPermanent)
                    {
                        existing.RemainingTicks = Math.Max(existing.RemainingTicks, remaining);
                    }
                    break;

                default:
                    throw new ArgumentOutOfRangeException(nameof(def.StackPolicy));
            }

            if (shouldFireInitialPeriod)
            {
                EmitPeriodicTrigger(existing);
                return _active.TryGetValue(key, out var refreshed) ? refreshed.Stacks : 0;
            }

            return existing.Stacks;
        }

        var created = new ActiveEffect
        {
            Entry = entry,
            Stacks = 1,
            RemainingTicks = remaining,
            IsPermanent = isPermanent,
            AppliedSequence = _nextSequence++,
            NextPeriodTicks = def.PeriodTicks,
        };
        _active[key] = created;
        GameplayTagUtility.IncrementTagCounts(_activeTagRefCounts, entry.ExpandedTags);
        if (def.PeriodTicks > 0)
        {
            _activePeriodicCount++;
            if (def.TriggerPeriodicOnApply)
            {
                EmitPeriodicTrigger(created);
                return _active.TryGetValue(key, out var current) ? current.Stacks : 0;
            }
        }

        return 1;
    }

    public bool Remove(string effectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        var key = effectId.Trim();
        if (!_active.Remove(key, out var removed))
        {
            return false;
        }

        OnEffectDeactivated(removed);
        return true;
    }

    public IReadOnlyList<string> RemoveByTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var needle = tag.Trim();
        if (!_activeTagRefCounts.ContainsKey(needle))
        {
            return [];
        }

        var removed = _active.Values
            .Where(eff => eff.Entry.ExpandedTagSet.Contains(needle))
            .Select(static eff => eff.Definition.Id)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ToArray();

        foreach (var id in removed)
        {
            if (_active.Remove(id, out var eff))
            {
                OnEffectDeactivated(eff);
            }
        }

        return removed;
    }

    public IReadOnlyList<string> Tick(int deltaTicks = 1)
    {
        if (deltaTicks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaTicks), "DeltaTicks cannot be negative.");
        }

        if (deltaTicks == 0 || _active.Count == 0)
        {
            return [];
        }

        var startSeq = _nextSequence;
        var reentrant = _tickDepth > 0;
        _tickDepth++;
        try
        {
            // 1. 仅存在周期性效果时才执行有序周期触发（无周期效果 O(1) 零开销跳过）
            if (_activePeriodicCount > 0)
            {
                var periodicList = reentrant ? new List<ActiveEffect>(8) : _scratchPeriodic;
                periodicList.Clear();
                foreach (var eff in _active.Values)
                {
                    if (eff.Definition.PeriodTicks > 0)
                    {
                        periodicList.Add(eff);
                    }
                }

                if (periodicList.Count > 1)
                {
                    periodicList.Sort(static (a, b) =>
                    {
                        var cmp = a.AppliedSequence.CompareTo(b.AppliedSequence);
                        return cmp != 0 ? cmp : string.CompareOrdinal(a.Definition.Id, b.Definition.Id);
                    });
                }

                for (var i = 0; i < periodicList.Count; i++)
                {
                    var eff = periodicList[i];
                    var effId = eff.Definition.Id;
                    var period = eff.Definition.PeriodTicks;
                    var startEffSeq = eff.AppliedSequence;
                    var elapsed = 0;
                    while (elapsed < deltaTicks)
                    {
                        if (!_active.TryGetValue(effId, out var current)
                            || !ReferenceEquals(current, eff)
                            || eff.AppliedSequence != startEffSeq)
                        {
                            break;
                        }

                        var available = eff.IsPermanent
                            ? deltaTicks - elapsed
                            : Math.Min(deltaTicks - elapsed, Math.Max(0, eff.RemainingTicks - elapsed));
                        if (available <= 0)
                        {
                            break;
                        }

                        if (available < eff.NextPeriodTicks)
                        {
                            eff.NextPeriodTicks -= available;
                            break;
                        }

                        var step = eff.NextPeriodTicks;
                        elapsed += step;
                        eff.NextPeriodTicks = period;
                        EmitPeriodicTrigger(eff);
                    }
                }
            }

            // 2. 持续时间倒计时与过期清理（跳过回调内新施加的效果）
            var expiredList = reentrant ? new List<string>(8) : _scratchExpired;
            expiredList.Clear();
            foreach (var pair in _active)
            {
                var eff = pair.Value;
                if (eff.IsPermanent || eff.AppliedSequence >= startSeq)
                {
                    continue;
                }

                eff.RemainingTicks = Math.Max(0, eff.RemainingTicks - deltaTicks);
                if (eff.RemainingTicks == 0)
                {
                    expiredList.Add(pair.Key);
                }
            }

            if (expiredList.Count == 0)
            {
                return [];
            }

            if (expiredList.Count > 1)
            {
                expiredList.Sort(StringComparer.Ordinal);
            }

            var result = expiredList.ToArray();
            for (var i = 0; i < result.Length; i++)
            {
                if (_active.TryGetValue(result[i], out var expiredEff) && expiredEff.AppliedSequence < startSeq && !expiredEff.IsPermanent && expiredEff.RemainingTicks == 0)
                {
                    _active.Remove(result[i]);
                    OnEffectDeactivated(expiredEff);
                }
            }

            return result;
        }
        finally
        {
            _tickDepth--;
        }
    }

    public bool Has(string effectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        return _active.ContainsKey(effectId.Trim());
    }

    /// <summary>O(1) 层级父子 Tag 查询（如 "state.debuff" 可命中挂载的 "state.debuff.stun"）。</summary>
    public bool HasTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        return _activeTagRefCounts.ContainsKey(tag.Trim());
    }

    public int GetStacks(string effectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        return _active.TryGetValue(effectId.Trim(), out var eff) ? eff.Stacks : 0;
    }

    /// <summary>
    /// 确定性属性修饰求值序：Flat 累加 -> PercentAdd 合计乘以基础与 Flat 和 -> Multiply 连续倍乘 -> Override（按最新施加顺序取优）。
    /// </summary>
    public double EvaluateStat(double baseValue, string statId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statId);
        if (_active.Count == 0)
        {
            return baseValue;
        }

        var key = statId.Trim();
        var matchCount = 0;
        ActiveEffect? singleMatch = null;
        foreach (var eff in _active.Values)
        {
            var mods = eff.Definition.Modifiers;
            if (mods is null)
            {
                continue;
            }

            for (var i = 0; i < mods.Count; i++)
            {
                if (string.Equals(mods[i].StatId, key, StringComparison.Ordinal))
                {
                    matchCount++;
                    singleMatch = eff;
                    break;
                }
            }
        }

        if (matchCount == 0)
        {
            return baseValue;
        }

        double flat = 0.0;
        double percentAdd = 0.0;
        double mult = 1.0;
        double? overrideValue = null;
        long overrideSeq = -1;

        if (matchCount == 1 && singleMatch is not null)
        {
            AccumulateModifiers(singleMatch, key, ref flat, ref percentAdd, ref mult, ref overrideValue, ref overrideSeq);
        }
        else
        {
            var ordered = _active.Values
                .OrderBy(static e => e.AppliedSequence)
                .ThenBy(static e => e.Definition.Id, StringComparer.Ordinal);
            foreach (var eff in ordered)
            {
                AccumulateModifiers(eff, key, ref flat, ref percentAdd, ref mult, ref overrideValue, ref overrideSeq);
            }
        }

        if (overrideValue.HasValue)
        {
            return overrideValue.Value;
        }

        return (baseValue + flat) * (1.0 + percentAdd) * mult;
    }

    private static void AccumulateModifiers(
        ActiveEffect eff,
        string key,
        ref double flat,
        ref double percentAdd,
        ref double mult,
        ref double? overrideValue,
        ref long overrideSeq)
    {
        var mods = eff.Definition.Modifiers;
        if (mods is null)
        {
            return;
        }

        for (var i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            if (!string.Equals(mod.StatId, key, StringComparison.Ordinal))
            {
                continue;
            }

            var scaled = mod.Value * eff.Stacks;
            switch (mod.Operation)
            {
                case StatModifierOperation.Flat:
                    flat += scaled;
                    break;
                case StatModifierOperation.PercentAdd:
                    percentAdd += scaled;
                    break;
                case StatModifierOperation.Multiply:
                    for (var s = 0; s < eff.Stacks; s++)
                    {
                        mult *= mod.Value;
                    }
                    break;
                case StatModifierOperation.Override:
                    if (eff.AppliedSequence >= overrideSeq)
                    {
                        overrideSeq = eff.AppliedSequence;
                        overrideValue = mod.Value;
                    }
                    break;
            }
        }
    }

    public StatusEffectSnapshot ToSnapshot() =>
        new(
            _nextSequence,
            _active.Values
                .OrderBy(static e => e.AppliedSequence)
                .ThenBy(static e => e.Definition.Id, StringComparer.Ordinal)
                .Select(static e => new StatusEffectInstanceRecord(
                    e.Definition.Id,
                    e.Stacks,
                    e.RemainingTicks,
                    e.IsPermanent,
                    e.AppliedSequence,
                    e.Definition.PeriodTicks > 0 ? e.NextPeriodTicks : 0))
                .ToArray());

    public void Restore(StatusEffectSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.NextSequence < 1)
        {
            throw new InvalidOperationException("StatusEffectSnapshot NextSequence must be >= 1.");
        }

        ArgumentNullException.ThrowIfNull(snapshot.ActiveEffects);
        var staged = new Dictionary<string, ActiveEffect>(StringComparer.Ordinal);
        var stagedTags = new Dictionary<string, int>(StringComparer.Ordinal);
        var stagedPeriodicCount = 0;
        long maxSeq = 0;

        foreach (var item in snapshot.ActiveEffects)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) || !_catalog.TryGetValue(item.Id.Trim(), out var entry))
            {
                throw new InvalidOperationException($"StatusEffectSnapshot references unknown effect '{item?.Id}'.");
            }

            var def = entry.Definition;
            if (staged.ContainsKey(def.Id))
            {
                throw new InvalidOperationException($"StatusEffectSnapshot contains duplicate effect '{def.Id}'.");
            }

            if (item.AppliedSequence < 1 || item.Stacks < 1 || item.Stacks > def.MaxStacks || (!item.IsPermanent && item.RemainingTicks < 1) || item.NextPeriodTicks < 0)
            {
                throw new InvalidOperationException($"StatusEffectSnapshot contains invalid bounds for '{item.Id}'.");
            }

            var nextPeriod = def.PeriodTicks > 0
                ? (item.NextPeriodTicks > 0 ? Math.Min(item.NextPeriodTicks, def.PeriodTicks) : def.PeriodTicks)
                : 0;

            staged[def.Id] = new ActiveEffect
            {
                Entry = entry,
                Stacks = item.Stacks,
                RemainingTicks = item.IsPermanent ? 0 : item.RemainingTicks,
                IsPermanent = item.IsPermanent,
                AppliedSequence = item.AppliedSequence,
                NextPeriodTicks = nextPeriod,
            };
            GameplayTagUtility.IncrementTagCounts(stagedTags, entry.ExpandedTags);
            if (def.PeriodTicks > 0)
            {
                stagedPeriodicCount++;
            }

            maxSeq = Math.Max(maxSeq, item.AppliedSequence);
        }

        _active.Clear();
        foreach (var pair in staged)
        {
            _active[pair.Key] = pair.Value;
        }

        _activeTagRefCounts.Clear();
        foreach (var pair in stagedTags)
        {
            _activeTagRefCounts[pair.Key] = pair.Value;
        }

        _activePeriodicCount = stagedPeriodicCount;
        _nextSequence = Math.Max(snapshot.NextSequence, maxSeq + 1);
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), FoundationJsonContext.PortableDefault.StatusEffectSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, FoundationJsonContext.PortableDefault.StatusEffectSnapshot, out var snapshot)
            || snapshot is null)
        {
            return false;
        }

        Restore(snapshot);
        return true;
    }

    private void OnEffectDeactivated(ActiveEffect eff)
    {
        GameplayTagUtility.DecrementTagCounts(_activeTagRefCounts, eff.Entry.ExpandedTags);
        if (eff.Definition.PeriodTicks > 0)
        {
            _activePeriodicCount = Math.Max(0, _activePeriodicCount - 1);
        }
    }

    private void EmitPeriodicTrigger(ActiveEffect eff)
    {
        var def = eff.Definition;
        if (def.PeriodicAttributeId is null)
        {
            return;
        }

        var scaledDelta = def.PeriodicDelta * (def.ScalePeriodicByStacks ? eff.Stacks : 1);
        PeriodicTriggered?.Invoke(new StatusEffectPeriodicTrigger(
            def.Id,
            def.PeriodicAttributeId,
            scaledDelta,
            eff.Stacks));
    }
}
