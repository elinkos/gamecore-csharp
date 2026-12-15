using Game.Core.Model;
using Game.Core.Serialization;

namespace Game.Core.StatusEffects;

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
            var normalized = def with
            {
                Id = id,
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
                    existing.IsPermanent = existing.IsPermanent && isPermanent;
                    if (!existing.IsPermanent)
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
                    existing.IsPermanent = existing.IsPermanent && isPermanent;
                    if (!existing.IsPermanent)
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

        // 1. 仅存在周期性效果时才执行有序周期触发（无周期效果 O(1) 零开销跳过）
        if (_activePeriodicCount > 0)
        {
            _scratchPeriodic.Clear();
            foreach (var eff in _active.Values)
            {
                if (eff.Definition.PeriodTicks > 0)
                {
                    _scratchPeriodic.Add(eff);
                }
            }

            if (_scratchPeriodic.Count > 1)
            {
                _scratchPeriodic.Sort(static (a, b) =>
                {
                    var cmp = a.AppliedSequence.CompareTo(b.AppliedSequence);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Definition.Id, b.Definition.Id);
                });
            }

            for (var i = 0; i < _scratchPeriodic.Count; i++)
            {
                var eff = _scratchPeriodic[i];
                var period = eff.Definition.PeriodTicks;
                var rem = eff.IsPermanent ? deltaTicks : Math.Min(deltaTicks, eff.RemainingTicks);
                while (rem > 0 && rem >= eff.NextPeriodTicks)
                {
                    rem -= eff.NextPeriodTicks;
                    eff.NextPeriodTicks = period;
                    EmitPeriodicTrigger(eff);
                }

                if (rem > 0)
                {
                    eff.NextPeriodTicks -= rem;
                }
            }
        }

        // 2. 持续时间倒计时与过期清理
        _scratchExpired.Clear();
        foreach (var pair in _active)
        {
            var eff = pair.Value;
            if (eff.IsPermanent)
            {
                continue;
            }

            eff.RemainingTicks = Math.Max(0, eff.RemainingTicks - deltaTicks);
            if (eff.RemainingTicks == 0)
            {
                _scratchExpired.Add(pair.Key);
            }
        }

        if (_scratchExpired.Count == 0)
        {
            return [];
        }

        if (_scratchExpired.Count > 1)
        {
            _scratchExpired.Sort(StringComparer.Ordinal);
        }

        var result = _scratchExpired.ToArray();
        for (var i = 0; i < result.Length; i++)
        {
            if (_active.Remove(result[i], out var expiredEff))
            {
                OnEffectDeactivated(expiredEff);
            }
        }

        return result;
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
        double flat = 0.0;
        double percentAdd = 0.0;
        double mult = 1.0;
        double? overrideValue = null;
        long overrideSeq = -1;

        var ordered = _active.Values
            .OrderBy(static e => e.AppliedSequence)
            .ThenBy(static e => e.Definition.Id, StringComparer.Ordinal);

        foreach (var eff in ordered)
        {
            var mods = eff.Definition.Modifiers;
            if (mods is null)
            {
                continue;
            }

            foreach (var mod in mods)
            {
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

        if (overrideValue.HasValue)
        {
            return overrideValue.Value;
        }

        return (baseValue + flat) * (1.0 + percentAdd) * mult;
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

        _active.Clear();
        _activeTagRefCounts.Clear();
        _activePeriodicCount = 0;

        long maxSeq = 0;
        foreach (var item in snapshot.ActiveEffects)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !_catalog.TryGetValue(item.Id.Trim(), out var entry))
            {
                throw new InvalidOperationException($"StatusEffectSnapshot references unknown effect '{item.Id}'.");
            }

            var def = entry.Definition;
            if (item.Stacks < 1 || item.Stacks > def.MaxStacks || (!item.IsPermanent && item.RemainingTicks < 1) || item.NextPeriodTicks < 0)
            {
                throw new InvalidOperationException($"StatusEffectSnapshot contains invalid bounds for '{item.Id}'.");
            }

            var nextPeriod = def.PeriodTicks > 0
                ? (item.NextPeriodTicks > 0 ? Math.Min(item.NextPeriodTicks, def.PeriodTicks) : def.PeriodTicks)
                : 0;

            _active[def.Id] = new ActiveEffect
            {
                Entry = entry,
                Stacks = item.Stacks,
                RemainingTicks = item.IsPermanent ? 0 : item.RemainingTicks,
                IsPermanent = item.IsPermanent,
                AppliedSequence = item.AppliedSequence,
                NextPeriodTicks = nextPeriod,
            };
            GameplayTagUtility.IncrementTagCounts(_activeTagRefCounts, entry.ExpandedTags);
            if (def.PeriodTicks > 0)
            {
                _activePeriodicCount++;
            }

            maxSeq = Math.Max(maxSeq, item.AppliedSequence);
        }

        _nextSequence = Math.Max(snapshot.NextSequence, maxSeq + 1);
    }

    public void SaveTo(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        extensions.Set(moduleId, ToSnapshot(), GameCoreJsonContext.PortableDefault.StatusEffectSnapshot);
    }

    public bool TryLoadFrom(GameExtensionState extensions, string moduleId = DefaultExtensionModuleId)
    {
        ArgumentNullException.ThrowIfNull(extensions);
        if (!extensions.TryGet(moduleId, GameCoreJsonContext.PortableDefault.StatusEffectSnapshot, out var snapshot)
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
