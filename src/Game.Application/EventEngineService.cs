using Game.Core.Event;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Worldview;

namespace Game.Application;

public sealed class EventEngineService
{
    private readonly GameSession _session;
    private bool _loadedWorldviewEvents;

    public EventEngineService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        SyncWithWorldview();
    }

    internal void SyncWithWorldview()
    {
        var enabled = _session.WorldviewService.IsFeatureEnabled(WorldviewFeatureIds.WorldEvents);
        if (enabled == _loadedWorldviewEvents)
        {
            return;
        }

        if (enabled)
        {
            var existingIds = EventPool.Select(static item => item.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var worldEvent in _session.ContentRepository.GetWorldEvents())
            {
                if (existingIds.Add(worldEvent.Id))
                {
                    EventPool.Add(worldEvent);
                }
            }

            _loadedWorldviewEvents = true;
            return;
        }

        var repositoryEventIds = _session.ContentRepository.GetWorldEvents()
            .Select(static item => item.Id)
            .ToHashSet(StringComparer.Ordinal);
        EventPool.RemoveAll(item => repositoryEventIds.Contains(item.Id));
        _loadedWorldviewEvents = false;
    }

    private EventState State => _session.State.Events;

    public List<EventDefinition> EventPool { get; } = [];

    public EventDefinition? TryTrigger(EventTrigger trigger, string? flag = null, int? age = null)
        => TryTriggerResult(trigger, flag, age)?.Definition;

    public EventTriggerResult? TryTriggerResult(EventTrigger trigger, string? flag = null, int? age = null)
    {
        var eligible = EventPool
            .Where(e => e.Trigger == trigger)
            .Where(e => e.Weight > 0)
            .Where(e => IsEligible(e, flag, age))
            .ToList();

        if (eligible.Count == 0)
        {
            return null;
        }

        var totalWeight = eligible.Sum(e => e.Weight);
        var roll = State.NextRandomValue(totalWeight);
        var accum = 0;
        EventDefinition? picked = null;

        foreach (var e in eligible)
        {
            accum += e.Weight;
            if (roll < accum)
            {
                picked = e;
                break;
            }
        }

        if (picked is null)
        {
            return null;
        }

        RecordAndApply(picked);
        return new EventTriggerResult(
            picked,
            picked.Flow is null ? null : GameFlowRequest.FromDefinition(picked.Flow));
    }

    public EventDefinition TriggerRequired(string eventId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventId);
        var definition = EventPool.SingleOrDefault(e => string.Equals(e.Id, eventId, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Event '{eventId}' is not registered.");

        RecordAndApply(definition);
        return definition;
    }

    public bool HasTriggered(string eventId) => State.HasSeen(eventId);

    public int GetTriggerCount(string eventId) => State.GetTriggerCount(eventId);

    public int TotalTriggered => State.TotalEventsTriggered;

    private bool IsEligible(EventDefinition definition, string? flag, int? age)
    {
        if (definition.Once && State.HasSeen(definition.Id))
        {
            return false;
        }

        var currentDay = _session.State.Clock.TotalDays;
        if (definition.CooldownDays > 0 &&
            State.LastTriggeredDays.TryGetValue(definition.Id, out var lastDay) &&
            currentDay - lastDay < definition.CooldownDays)
        {
            return false;
        }

        if (definition.MaxOccurrencesPerRound > 0 &&
            State.GetTriggerCount(definition.Id) >= definition.MaxOccurrencesPerRound)
        {
            return false;
        }

        if (definition.Condition is null)
        {
            return IsEligibleForEventConditions(definition);
        }

        var condition = definition.Condition;
        if (condition.RequiredFlag is not null && flag != condition.RequiredFlag)
        {
            return false;
        }

        if (condition.MinAge is not null && (age ?? 0) < condition.MinAge)
        {
            return false;
        }

        if (condition.MaxAge is not null && (age ?? 999) > condition.MaxAge)
        {
            return false;
        }

        return IsEligibleForEventConditions(definition);
    }

    private bool IsEligibleForEventConditions(EventDefinition definition)
    {
        if (definition.IncludeCondition is not null &&
            !EvaluateEventCondition(definition.IncludeCondition))
        {
            return false;
        }

        if (definition.ExcludeCondition is not null &&
            EvaluateEventCondition(definition.ExcludeCondition))
        {
            return false;
        }

        return true;
    }

    private void RecordAndApply(EventDefinition definition, HashSet<string>? visitedBranchEventIds = null)
    {
        visitedBranchEventIds ??= new HashSet<string>(StringComparer.Ordinal);
        if (!visitedBranchEventIds.Add(definition.Id))
        {
            throw new InvalidOperationException($"Cyclic world event branch detected at '{definition.Id}'.");
        }

        State.RecordEvent(definition.Id);
        State.LastTriggeredDays[definition.Id] = _session.State.Clock.TotalDays;
        _session.State.LifeOrigin.AddHistoryEvent(definition.Id);

        if (definition.Effects is { } fx)
        {
            ApplyEffects(fx);
        }

        var description = string.IsNullOrWhiteSpace(definition.PostDescription)
            ? definition.Description
            : $"{definition.Description}\n{definition.PostDescription}";
        _session.State.Journal.Append(_session.State.Clock, description);
        _session.Events.Publish(new JournalChangedEvent());
        _session.Events.Publish(new LifeOriginChangedEvent());
        _session.Events.Publish(new ToastRequestedEvent($"{definition.Name}: {definition.Description}"));

        if (ResolveBranchTarget(definition) is { } branchTarget)
        {
            RecordAndApply(branchTarget, visitedBranchEventIds);
        }
    }

    private EventDefinition? ResolveBranchTarget(EventDefinition definition)
    {
        if (definition.Branches is not { Count: > 0 })
        {
            return null;
        }

        foreach (var branch in definition.Branches)
        {
            if (!EvaluateEventCondition(branch.Condition))
            {
                continue;
            }

            var target = EventPool.SingleOrDefault(e => string.Equals(e.Id, branch.TargetEventId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException(
                    $"Event '{definition.Id}' branch references missing event '{branch.TargetEventId}'.");
            if (target.Once && State.HasSeen(target.Id))
            {
                return null;
            }

            return target;
        }

        return null;
    }

    private bool EvaluateEventCondition(EventConditionExpression condition) =>
        condition switch
        {
            EventConditionAlways => true,
            EventConditionNever => false,
            EventConditionAll all => all.Conditions.All(EvaluateEventCondition),
            EventConditionAny any => any.Conditions.Any(EvaluateEventCondition),
            EventConditionNot not => !EvaluateEventCondition(not.Condition),
            EventLifeAttributeCondition attribute => EvaluateLifeAttributeCondition(attribute),
            EventSeenAnyCondition seen => seen.EventIds.Any(IsSeenEventId),
            EventTraitAnyCondition trait => trait.TraitIds.Any(IsLifeTraitActive),
            _ => throw new InvalidOperationException(
                $"Unsupported event condition '{condition.GetType().Name}'."),
        };

    private bool EvaluateLifeAttributeCondition(EventLifeAttributeCondition condition)
    {
        var current = _session.State.LifeOrigin.GetAttribute(condition.AttributeId);
        return condition.Operator switch
        {
            EventComparisonOperator.LessThan => current < condition.Value,
            EventComparisonOperator.LessThanOrEqual => current <= condition.Value,
            EventComparisonOperator.GreaterThan => current > condition.Value,
            EventComparisonOperator.GreaterThanOrEqual => current >= condition.Value,
            EventComparisonOperator.Equal => current == condition.Value,
            EventComparisonOperator.NotEqual => current != condition.Value,
            _ => throw new InvalidOperationException(
                $"Unsupported event comparison operator '{condition.Operator}'."),
        };
    }

    private bool IsSeenEventId(string eventId) =>
        State.HasSeen(eventId) || _session.State.LifeOrigin.HistoryEventIds.Contains(eventId, StringComparer.Ordinal);

    private bool IsLifeTraitActive(string traitId) =>
        _session.State.LifeOrigin.TraitIds.Contains(traitId, StringComparer.Ordinal);

    private void ApplyEffects(EventEffect fx)
    {
        var currencyChanged = false;
        var adventureChanged = false;
        var storyChanged = false;
        if (fx.LifeAttributeChanges is { Count: > 0 })
        {
            ApplyLifeAttributes(fx.LifeAttributeChanges, ref currencyChanged, ref adventureChanged);
        }

        if (fx.StatChanges is { Count: > 0 })
        {
            ApplyStatChanges(fx.StatChanges);
        }

        if (fx.ResourceChanges is { Count: > 0 })
        {
            foreach (var (resourceId, delta) in fx.ResourceChanges)
            {
                if (ApplyResourceChange(resourceId, delta))
                {
                    currencyChanged = true;
                }
            }
        }

        if (fx.InventoryChanges is { Count: > 0 })
        {
            foreach (var (itemId, delta) in fx.InventoryChanges)
            {
                ApplyInventoryChange(itemId, delta);
            }
        }

        if (!string.IsNullOrWhiteSpace(fx.SetFlag))
        {
            if (fx.SetFlagValue == false)
            {
                _session.State.Story.RemoveVariable(fx.SetFlag);
            }
            else
            {
                _session.State.Story.SetVariable(fx.SetFlag, Game.Core.Story.ExprValue.FromBoolean(true));
            }

            storyChanged = true;
        }

        if (currencyChanged)
        {
            _session.Events.Publish(new CurrencyChangedEvent());
        }

        if (adventureChanged)
        {
            _session.Events.Publish(new AdventureStateChangedEvent());
        }

        if (storyChanged)
        {
            _session.Events.Publish(new StoryStateChangedEvent());
        }

    }

    private void ApplyLifeAttributes(
        IReadOnlyDictionary<string, int> changes,
        ref bool currencyChanged,
        ref bool adventureChanged)
    {
        foreach (var (rawKey, delta) in changes)
        {
            var key = NormalizeLifeAttributeKey(rawKey);
            if (!TryApplyProfileMapping(key, delta, ref currencyChanged, ref adventureChanged))
            {
                _session.State.LifeOrigin.ChangeAttribute(key, delta);
            }
        }
    }

    private bool TryApplyProfileMapping(
        string source,
        int delta,
        ref bool currencyChanged,
        ref bool adventureChanged)
    {
        if (!TryResolveEventEffectProfile(out var profile))
        {
            return false;
        }

        var rule = profile.Rules.FirstOrDefault(candidate =>
            string.Equals(NormalizeLifeAttributeKey(candidate.Source), source, StringComparison.Ordinal));
        if (rule is null)
        {
            return false;
        }

        foreach (var action in rule.Actions)
        {
            ExecuteProfileAction(source, delta, action, ref currencyChanged, ref adventureChanged);
        }

        return true;
    }

    private bool TryResolveEventEffectProfile(out EventEffectProfileDefinition profile)
    {
        profile = null!;
        if (_session.WorldviewService.ActiveWorldview?.Settings.TryGetValue("eventEffectProfile", out var profileId) != true ||
            string.IsNullOrWhiteSpace(profileId))
        {
            return false;
        }

        if (!_session.ContentRepository.TryGetEventEffectProfile(profileId, out var resolvedProfile))
        {
            return false;
        }

        profile = resolvedProfile;
        return true;
    }

    private void ExecuteProfileAction(
        string source,
        int delta,
        EventEffectActionDefinition action,
        ref bool currencyChanged,
        ref bool adventureChanged)
    {
        if (!ShouldExecuteAction(action.When, delta))
        {
            return;
        }

        var scaledDelta = ScaleDelta(delta, action.Scale);
        switch (action.Type)
        {
            case EventEffectActionTypes.LifeAttribute:
                _session.State.LifeOrigin.ChangeAttribute(action.TargetId ?? source, scaledDelta);
                break;
            case EventEffectActionTypes.Silver:
                ChangeSilver(scaledDelta, action.ClampSpendToAvailable);
                currencyChanged = true;
                break;
            case EventEffectActionTypes.Gold:
                ChangeGold(scaledDelta, action.ClampSpendToAvailable);
                currencyChanged = true;
                break;
            case EventEffectActionTypes.Favorability:
                _session.State.Adventure.ChangeFavorability(scaledDelta);
                adventureChanged = true;
                break;
            case EventEffectActionTypes.Morality:
                _session.State.Adventure.ChangeMorality(scaledDelta);
                adventureChanged = true;
                break;
            case EventEffectActionTypes.DeathCount:
                if (scaledDelta > 0)
                {
                    _session.ProfileService.AddDeaths(scaledDelta);
                }
                break;
            case EventEffectActionTypes.StoryFlag:
                if (!string.IsNullOrWhiteSpace(action.TargetId))
                {
                    _session.State.Story.SetVariable(action.TargetId, Game.Core.Story.ExprValue.FromBoolean(scaledDelta != 0));
                    _session.Events.Publish(new StoryStateChangedEvent());
                }
                break;
            case EventEffectActionTypes.HeroStat:
                ApplyStatChanges(new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [action.TargetId ?? source] = scaledDelta,
                });
                break;
            default:
                throw new InvalidOperationException($"Unsupported event effect action type '{action.Type}'.");
        }
    }

    private static bool ShouldExecuteAction(string when, int delta)
    {
        var normalized = string.IsNullOrWhiteSpace(when)
            ? EventEffectActionWhen.Always
            : when.Trim().ToLowerInvariant();
        return normalized switch
        {
            EventEffectActionWhen.Always => true,
            EventEffectActionWhen.Positive => delta > 0,
            EventEffectActionWhen.Negative => delta < 0,
            _ => throw new InvalidOperationException($"Unsupported event effect action condition '{when}'."),
        };
    }

    private void ApplyStatChanges(IReadOnlyDictionary<string, int> changes)
    {
        if (!_session.State.Party.TryGetCharacter(Party.HeroCharacterId, out var hero))
        {
            return;
        }

        foreach (var (statId, delta) in changes)
        {
            if (delta == 0 || !StatCatalog.TryParse(statId, out var statType))
            {
                continue;
            }

            hero.AddBaseStat(statType, delta);
        }

        hero.RebuildSnapshot();
        _session.Events.Publish(new CharacterChangedEvent(hero.Id));
    }

    private bool ApplyResourceChange(string resourceId, int delta)
    {
        switch (resourceId.Trim().ToLowerInvariant())
        {
            case "silver":
            case "money":
            case "mny":
                ChangeSilver(delta, clampSpendToAvailable: true);
                return true;
            case "gold":
            case "yuanbao":
                ChangeGold(delta, clampSpendToAvailable: true);
                return true;
            case "morality":
            case "daode":
                _session.State.Adventure.ChangeMorality(delta);
                _session.Events.Publish(new AdventureStateChangedEvent());
                return false;
            case "favorability":
            case "haogan":
                _session.State.Adventure.ChangeFavorability(delta);
                _session.Events.Publish(new AdventureStateChangedEvent());
                return false;
            default:
                _session.State.LifeOrigin.ChangeAttribute(resourceId, delta);
                return false;
        }
    }

    private void ApplyInventoryChange(string itemId, int delta)
    {
        if (delta > 0)
        {
            _session.InventoryService.AddItem(itemId, delta);
            return;
        }

        if (delta < 0)
        {
            _session.InventoryService.RemoveItem(itemId, -delta);
        }
    }

    private void ChangeSilver(int delta, bool clampSpendToAvailable)
    {
        if (delta >= 0)
        {
            _session.State.Currency.ChangeSilver(delta);
            return;
        }

        var requestedSpend = checked(-delta);
        var spend = clampSpendToAvailable
            ? Math.Min(_session.State.Currency.Silver, requestedSpend)
            : requestedSpend;
        if (spend > 0)
        {
            _session.State.Currency.ChangeSilver(-spend);
        }
    }

    private void ChangeGold(int delta, bool clampSpendToAvailable)
    {
        if (delta >= 0)
        {
            _session.State.Currency.ChangeGold(delta);
            return;
        }

        var requestedSpend = checked(-delta);
        var spend = clampSpendToAvailable
            ? Math.Min(_session.State.Currency.Gold, requestedSpend)
            : requestedSpend;
        if (spend > 0)
        {
            _session.State.Currency.ChangeGold(-spend);
        }
    }

    private static int ScaleDelta(int delta, double scale)
    {
        var value = delta * scale;
        if (value > int.MaxValue || value < int.MinValue)
        {
            throw new OverflowException($"Scaled event effect delta '{value}' is outside Int32 range.");
        }

        return (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static string NormalizeLifeAttributeKey(string rawKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawKey);
        return rawKey.Trim().ToUpperInvariant();
    }
}
