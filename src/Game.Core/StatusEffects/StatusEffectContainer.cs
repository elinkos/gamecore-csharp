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
    IReadOnlyList<StatModifierSpec>? Modifiers = null);

public sealed record StatusEffectInstanceRecord(
    string Id,
    int Stacks,
    int RemainingTicks,
    bool IsPermanent,
    long AppliedSequence);

public sealed record StatusEffectSnapshot(
    long NextSequence,
    IReadOnlyList<StatusEffectInstanceRecord> ActiveEffects);

/// <summary>
/// 跨品类通用状态效果与属性修饰器容器：适用于回合战斗、卡牌/肉鸽 Buff、动作状态异常或模拟经营全局加减益。
/// 无任何武侠/特定题材假设，全部按 Tag、叠层策略与四类数值操作纯数学求值。
/// </summary>
public sealed class StatusEffectContainer
{
    public const string DefaultExtensionModuleId = "core.status_effects";

    private readonly Dictionary<string, StatusEffectDefinition> _catalog = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ActiveEffect> _active = new(StringComparer.Ordinal);
    private long _nextSequence = 1;

    private sealed class ActiveEffect
    {
        public required StatusEffectDefinition Definition { get; init; }
        public int Stacks { get; set; }
        public int RemainingTicks { get; set; }
        public bool IsPermanent { get; set; }
        public long AppliedSequence { get; set; }
    }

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

            _catalog[def.Id.Trim()] = def;
        }
    }

    public int ActiveCount => _active.Count;

    public int Apply(string effectId, int? durationTicks = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        var key = effectId.Trim();
        if (!_catalog.TryGetValue(key, out var def))
        {
            throw new KeyNotFoundException($"Unknown status effect definition '{key}'.");
        }

        if (durationTicks is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(durationTicks), "DurationTicks must be null (permanent) or >= 1.");
        }

        var isPermanent = durationTicks is null;
        var remaining = durationTicks ?? 0;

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

            return existing.Stacks;
        }

        _active[key] = new ActiveEffect
        {
            Definition = def,
            Stacks = 1,
            RemainingTicks = remaining,
            IsPermanent = isPermanent,
            AppliedSequence = _nextSequence++,
        };
        return 1;
    }

    public bool Remove(string effectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        return _active.Remove(effectId.Trim());
    }

    public IReadOnlyList<string> RemoveByTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var needle = tag.Trim();
        var removed = _active.Values
            .Where(eff => eff.Definition.Tags.Contains(needle, StringComparer.Ordinal))
            .Select(static eff => eff.Definition.Id)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ToArray();

        foreach (var id in removed)
        {
            _active.Remove(id);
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

        var expired = new List<string>();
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
                expired.Add(pair.Key);
            }
        }

        expired.Sort(StringComparer.Ordinal);
        foreach (var id in expired)
        {
            _active.Remove(id);
        }

        return expired;
    }

    public bool Has(string effectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(effectId);
        return _active.ContainsKey(effectId.Trim());
    }

    public bool HasTag(string tag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        var needle = tag.Trim();
        return _active.Values.Any(eff => eff.Definition.Tags.Contains(needle, StringComparer.Ordinal));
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
                    e.AppliedSequence))
                .ToArray());

    public void Restore(StatusEffectSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.NextSequence < 1)
        {
            throw new InvalidOperationException("StatusEffectSnapshot NextSequence must be >= 1.");
        }

        _active.Clear();
        long maxSeq = 0;
        foreach (var item in snapshot.ActiveEffects)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !_catalog.TryGetValue(item.Id.Trim(), out var def))
            {
                throw new InvalidOperationException($"StatusEffectSnapshot references unknown effect '{item.Id}'.");
            }

            if (item.Stacks < 1 || item.Stacks > def.MaxStacks || (!item.IsPermanent && item.RemainingTicks < 1))
            {
                throw new InvalidOperationException($"StatusEffectSnapshot contains invalid bounds for '{item.Id}'.");
            }

            _active[def.Id] = new ActiveEffect
            {
                Definition = def,
                Stacks = item.Stacks,
                RemainingTicks = item.IsPermanent ? 0 : item.RemainingTicks,
                IsPermanent = item.IsPermanent,
                AppliedSequence = item.AppliedSequence,
            };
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
}
