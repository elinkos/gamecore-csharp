using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Core.Persistence;
using Game.Core.Definitions;

namespace Game.Core.Event;

public enum EventTrigger
{
    OnAction,
    OnTravel,
    OnCultivationTick,
    OnBreakthrough,
    OnBattleEnd,
    OnYearEnd,
}

public sealed record EventCondition(
    string? StatMin = null,
    string? RequiredFlag = null,
    string? ExcludedTag = null,
    int? MinAge = null,
    int? MaxAge = null,
    int? MinTurn = null);

public sealed record EventEffect(
    Dictionary<string, int>? StatChanges = null,
    Dictionary<string, int>? ResourceChanges = null,
    Dictionary<string, int>? InventoryChanges = null,
    string? SetFlag = null,
    bool? SetFlagValue = null,
    string? AddTag = null,
    string? RemoveTag = null,
    Dictionary<string, int>? LifeAttributeChanges = null,
    Dictionary<string, int>? UnknownChanges = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(EventConditionAlways), "always")]
[JsonDerivedType(typeof(EventConditionNever), "never")]
[JsonDerivedType(typeof(EventConditionAll), "all")]
[JsonDerivedType(typeof(EventConditionAny), "any")]
[JsonDerivedType(typeof(EventConditionNot), "not")]
[JsonDerivedType(typeof(EventLifeAttributeCondition), "life_attribute")]
[JsonDerivedType(typeof(EventSeenAnyCondition), "seen_any")]
[JsonDerivedType(typeof(EventTraitAnyCondition), "trait_any")]
public abstract record EventConditionExpression;

public sealed record EventConditionAlways : EventConditionExpression;

public sealed record EventConditionNever : EventConditionExpression;

public sealed record EventConditionAll(
    IReadOnlyList<EventConditionExpression> Conditions) : EventConditionExpression;

public sealed record EventConditionAny(
    IReadOnlyList<EventConditionExpression> Conditions) : EventConditionExpression;

public sealed record EventConditionNot(
    EventConditionExpression Condition) : EventConditionExpression;

public sealed record EventLifeAttributeCondition(
    string AttributeId,
    EventComparisonOperator Operator,
    int Value) : EventConditionExpression;

public sealed record EventSeenAnyCondition(
    IReadOnlyList<string> EventIds) : EventConditionExpression;

public sealed record EventTraitAnyCondition(
    IReadOnlyList<string> TraitIds) : EventConditionExpression;

public enum EventComparisonOperator
{
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    Equal,
    NotEqual,
}

public sealed record EventBranchDefinition(
    EventConditionExpression Condition,
    string TargetEventId);

public sealed record EventDefinition(
    string Id,
    string Name,
    string Description,
    EventTrigger Trigger,
    int Weight = 100,
    bool Once = false,
    EventCondition? Condition = null,
    EventEffect? Effects = null,
    string? Category = null,
    string? SourceId = null,
    string? PostDescription = null,
    EventConditionExpression? IncludeCondition = null,
    EventConditionExpression? ExcludeCondition = null,
    IReadOnlyList<EventBranchDefinition>? Branches = null,
    int CooldownDays = 0,
    int MaxOccurrencesPerRound = 0,
    InteractionFlowDefinition? Flow = null);

public sealed class EventState
{
    public HashSet<string> SeenEventIds { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> EventCounts { get; } = new(StringComparer.Ordinal);
    public int TotalEventsTriggered { get; set; }

    /// <summary>
    /// 事件随机种子。0 表示尚未播种；新游戏/读档由装配方（GameSession）通过
    /// <see cref="EnsureRandomSeed"/> 显式播种，保证随机行为可复现。
    /// </summary>
    public int RandomSeed { get; private set; }

    public int ActionSequence { get; private set; }
    public Dictionary<string, int> LastTriggeredDays { get; } = new(StringComparer.Ordinal);

    public static EventState Restore(EventStateRecord? record, int? fallbackRandomSeed = null)
    {
        var state = new EventState();
        if (record is null)
        {
            // 0 视同未播种；有注入随机源时立即兜底。
            state.RandomSeed = fallbackRandomSeed ?? 0;
            return state;
        }

        foreach (var eventId in record.SeenEventIds ?? [])
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
            state.SeenEventIds.Add(eventId);
        }

        foreach (var (eventId, count) in record.EventCounts ?? new Dictionary<string, int>())
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            state.EventCounts[eventId] = count;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(record.TotalEventsTriggered);
        state.TotalEventsTriggered = record.TotalEventsTriggered;
        // 0 视同未播种（EnsureRandomSeed 生成的种子从 1 起步），此时用注入随机源兜底。
        state.RandomSeed = record.RandomSeed is > 0
            ? record.RandomSeed.Value
            : fallbackRandomSeed ?? 0;
        state.ActionSequence = record.ActionSequence;
        foreach (var (eventId, day) in record.LastTriggeredDays ?? new Dictionary<string, int>())
        {
            state.LastTriggeredDays[eventId] = day;
        }
        return state;
    }

    public void RecordEvent(string eventId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        SeenEventIds.Add(eventId);
        EventCounts.TryGetValue(eventId, out var count);
        EventCounts[eventId] = count + 1;
        TotalEventsTriggered++;
        ActionSequence++;
        LastTriggeredDays[eventId] = 0;
    }

    /// <summary>
    /// 若尚未播种（种子为 0），用注入的随机源生成种子。装配入口在新游戏与读档后调用，
    /// 规则层不直接创建随机种子。种子 1 起步，0 永远表示"未播种"。
    /// </summary>
    public void EnsureRandomSeed(IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (RandomSeed == 0)
        {
            RandomSeed = random.Next(1, int.MaxValue);
        }
    }

    public void SetRandomSeed(int seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seed);
        RandomSeed = seed;
    }

    public int NextRandomValue(int upperBound)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(upperBound, 0);
        unchecked
        {
            var value = (uint)RandomSeed;
            value = value * 16777619u ^ (uint)ActionSequence;
            value = value * 16777619u ^ (uint)TotalEventsTriggered;
            return (int)(value % (uint)upperBound);
        }
    }

    public bool HasSeen(string eventId) => SeenEventIds.Contains(eventId);

    public int GetTriggerCount(string eventId) => EventCounts.GetValueOrDefault(eventId);

    public EventStateRecord ToRecord() =>
        new(
            SeenEventIds.OrderBy(static id => id, StringComparer.Ordinal).ToArray(),
            EventCounts
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal),
            TotalEventsTriggered,
            RandomSeed,
            ActionSequence,
            LastTriggeredDays
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));
}
