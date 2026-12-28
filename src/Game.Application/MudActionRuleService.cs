using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;
using Game.Core.Rules;

namespace Game.Application;

internal sealed class MudActionRuleService
{
    private readonly GameSession _session;

    public MudActionRuleService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;
    private IContentRepository ContentRepository => _session.ContentRepository;

    public RuleEvaluation Evaluate(MudInteractableDefinition interactable)
    {
        ArgumentNullException.ThrowIfNull(interactable);

        var lines = new List<string>();
        string? blockedReason = null;

        foreach (var condition in interactable.Conditions)
        {
            lines.Add(DescribeCondition(condition));
            var result = EvaluateCondition(condition);
            if (!result.IsAvailable && blockedReason is null)
            {
                blockedReason = result.BlockedReason;
            }
        }

        var consumedTimeSlots = 0;
        foreach (var effect in interactable.Effects)
        {
            lines.Add(DescribeEffect(effect));
            consumedTimeSlots = checked(consumedTimeSlots + GetConsumedTimeSlots(effect));

            var result = EvaluateEffectCost(effect);
            if (!result.IsAvailable && blockedReason is null)
            {
                blockedReason = result.BlockedReason;
            }
        }

        return new RuleEvaluation
        {
            IsAvailable = blockedReason is null,
            FailureCode = blockedReason is null ? null : RuleFailureCodes.ConditionNotMet,
            BlockedReason = blockedReason,
            ConsumedTimeSlots = consumedTimeSlots,
            PreviewLines = lines,
        };
    }

    public RuleEvaluation EvaluateConditions(IReadOnlyList<MudActionConditionDefinition> conditions)
    {
        ArgumentNullException.ThrowIfNull(conditions);

        var lines = new List<string>();
        string? blockedReason = null;
        foreach (var condition in conditions)
        {
            lines.Add(DescribeCondition(condition));
            var result = EvaluateCondition(condition);
            if (!result.IsAvailable && blockedReason is null)
            {
                blockedReason = result.BlockedReason;
            }
        }

        return new RuleEvaluation
        {
            IsAvailable = blockedReason is null,
            FailureCode = blockedReason is null ? null : RuleFailureCodes.ConditionNotMet,
            BlockedReason = blockedReason,
            PreviewLines = lines,
        };
    }

    public RuleExecutionResult Apply(MudInteractableDefinition interactable)
    {
        ArgumentNullException.ThrowIfNull(interactable);

        var evaluation = Evaluate(interactable);
        if (!evaluation.IsAvailable)
        {
            return new RuleExecutionResult
            {
                Success = false,
                FailureCode = evaluation.FailureCode,
                BlockedReason = evaluation.BlockedReason,
                ConsumedTimeSlots = evaluation.ConsumedTimeSlots,
            };
        }

        var lines = new List<string>();
        var clockChanged = false;
        var currencyChanged = false;
        var storyChanged = false;
        var journalChanged = false;

        foreach (var effect in interactable.Effects)
        {
            switch (NormalizeType(effect.Type))
            {
				case MudActionEffectTypes.Text:
					break;
                case MudActionEffectTypes.AdvanceTime:
                    ApplyAdvanceTime(effect);
                    clockChanged = true;
                    break;
                case MudActionEffectTypes.AddItem:
                    ApplyAddItem(effect);
                    break;
                case MudActionEffectTypes.RemoveItem:
                    ApplyRemoveItem(effect);
                    break;
                case MudActionEffectTypes.AddSilver:
                    State.Currency.AddSilver(effect.Amount);
                    currencyChanged = true;
                    break;
                case MudActionEffectTypes.SpendSilver:
                    State.Currency.SpendSilver(effect.Amount);
                    currencyChanged = true;
                    break;
                case MudActionEffectTypes.AddGold:
                    State.Currency.AddGold(effect.Amount);
                    currencyChanged = true;
                    break;
                case MudActionEffectTypes.SpendGold:
                    State.Currency.SpendGold(effect.Amount);
                    currencyChanged = true;
                    break;
                case MudActionEffectTypes.SetStoryFlag:
                    State.Story.SetVariable(effect.TargetId, ExprValue.FromBoolean(true));
                    storyChanged = true;
                    break;
                case MudActionEffectTypes.ClearStoryFlag:
                    if (State.Story.RemoveVariable(effect.TargetId))
                    {
                        storyChanged = true;
                    }

                    break;
                case MudActionEffectTypes.Journal:
                    State.Journal.Append(State.Clock, effect.Text!);
                    journalChanged = true;
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported MUD action effect '{effect.Type}'.");
            }

            lines.Add(DescribeAppliedEffect(effect));
        }

        if (clockChanged)
        {
            _session.Events.Publish(new ClockChangedEvent());
        }

        if (currencyChanged)
        {
            _session.Events.Publish(new CurrencyChangedEvent());
        }

        if (storyChanged)
        {
            _session.Events.Publish(new StoryStateChangedEvent());
        }

        if (journalChanged)
        {
            _session.Events.Publish(new JournalChangedEvent());
        }

        return new RuleExecutionResult
        {
            Success = true,
            ConsumedTimeSlots = evaluation.ConsumedTimeSlots,
            Lines = lines,
        };
    }

    private MudActionAvailability EvaluateCondition(MudActionConditionDefinition condition)
    {
        var type = NormalizeType(condition.Type);
        return type switch
        {
            MudActionConditionTypes.HasStoryFlag => HasStoryFlag(condition.TargetId)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(condition.Message ?? $"Story flag '{condition.TargetId}' is not set."),
            MudActionConditionTypes.MissingStoryFlag => HasStoryFlag(condition.TargetId)
                ? MudActionAvailability.Blocked(condition.Message ?? $"Story flag '{condition.TargetId}' is already set.")
                : MudActionAvailability.Available,
            MudActionConditionTypes.HasItem => CanCheckItem(condition.TargetId, condition.Quantity, out var itemConditionReason) &&
                                                HasItem(condition.TargetId, condition.Quantity)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(condition.Message ?? itemConditionReason ?? $"Item '{condition.TargetId}' x{condition.Quantity} is required."),
            MudActionConditionTypes.HasSilver => condition.Amount > 0 && State.Currency.CanSpendSilver(condition.Amount)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(condition.Message ?? $"Silver {condition.Amount} is required."),
            MudActionConditionTypes.HasGold => condition.Amount > 0 && State.Currency.CanSpendGold(condition.Amount)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(condition.Message ?? $"Gold {condition.Amount} is required."),
            MudActionConditionTypes.TimeSlot => condition.TimeSlots.Count > 0 && condition.TimeSlots.Contains(State.Clock.TimeSlot)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(condition.Message ?? $"Current time slot must be one of: {FormatTimeSlots(condition.TimeSlots)}."),
            _ => MudActionAvailability.Blocked($"Unsupported MUD action condition '{condition.Type}'."),
        };
    }

    private MudActionAvailability EvaluateEffectCost(MudActionEffectDefinition effect)
    {
        return NormalizeType(effect.Type) switch
        {
			MudActionEffectTypes.Text => !string.IsNullOrWhiteSpace(effect.Text)
				? MudActionAvailability.Available
				: MudActionAvailability.Blocked("Text effect requires text."),
            MudActionEffectTypes.AdvanceTime => effect.TimeSlots >= 0 && effect.Days >= 0 &&
                                                (effect.TimeSlots > 0 || effect.Days > 0)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Advance time effect must declare a positive time cost."),
            MudActionEffectTypes.AddItem => CanCheckItem(effect.TargetId, effect.Quantity, out var addItemReason)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(addItemReason!),
            MudActionEffectTypes.RemoveItem => CanCheckItem(effect.TargetId, effect.Quantity, out var removeItemReason) &&
                                                HasItem(effect.TargetId, effect.Quantity)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked(removeItemReason ?? $"Item '{effect.TargetId}' x{effect.Quantity} is required."),
            MudActionEffectTypes.AddSilver => effect.Amount > 0
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Silver gain must be positive."),
            MudActionEffectTypes.SpendSilver => effect.Amount > 0 && State.Currency.CanSpendSilver(effect.Amount)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Not enough silver."),
            MudActionEffectTypes.AddGold => effect.Amount > 0
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Gold gain must be positive."),
            MudActionEffectTypes.SpendGold => effect.Amount > 0 && State.Currency.CanSpendGold(effect.Amount)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Not enough gold."),
            MudActionEffectTypes.SetStoryFlag or MudActionEffectTypes.ClearStoryFlag => !string.IsNullOrWhiteSpace(effect.TargetId)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Story flag effect requires targetId."),
            MudActionEffectTypes.Journal => !string.IsNullOrWhiteSpace(effect.Text)
                ? MudActionAvailability.Available
                : MudActionAvailability.Blocked("Journal effect requires text."),
            _ => MudActionAvailability.Blocked($"Unsupported MUD action effect '{effect.Type}'."),
        };
    }

    private bool CanCheckItem(string itemId, int quantity, out string? blockedReason)
    {
        blockedReason = null;
        if (string.IsNullOrWhiteSpace(itemId))
        {
            blockedReason = "Item rule requires targetId.";
            return false;
        }

        if (quantity <= 0)
        {
            blockedReason = $"Item '{itemId}' quantity must be positive.";
            return false;
        }

        if (!ContentRepository.TryGetItem(itemId, out _))
        {
            blockedReason = $"Item '{itemId}' does not exist.";
            return false;
        }

        return true;
    }

    private bool HasStoryFlag(string flagId)
    {
        if (!State.Story.TryGetVariable(flagId, out var value))
        {
            return false;
        }

        return value.Kind != ExprValueKind.Boolean || value.Boolean;
    }

    private bool HasItem(string itemId, int quantity)
    {
        if (!ContentRepository.TryGetItem(itemId, out var item))
        {
            return false;
        }

        return State.Inventory.ContainsStack(item, quantity);
    }

    private void ApplyAdvanceTime(MudActionEffectDefinition effect)
    {
        if (effect.Days > 0)
        {
            State.Clock.AdvanceDays(effect.Days);
        }

        if (effect.TimeSlots > 0)
        {
            State.Clock.AdvanceTimeSlots(effect.TimeSlots);
        }
    }

    private void ApplyAddItem(MudActionEffectDefinition effect) =>
        _session.InventoryService.AddItem(effect.TargetId, effect.Quantity);

    private void ApplyRemoveItem(MudActionEffectDefinition effect) =>
        _session.InventoryService.RemoveItem(effect.TargetId, effect.Quantity);

    private static int GetConsumedTimeSlots(MudActionEffectDefinition effect) =>
        NormalizeType(effect.Type) == MudActionEffectTypes.AdvanceTime
            ? checked(effect.TimeSlots + effect.Days * ClockState.TimeSlotsPerDay)
            : 0;

    private static string DescribeCondition(MudActionConditionDefinition condition) =>
        NormalizeType(condition.Type) switch
        {
            MudActionConditionTypes.HasStoryFlag => $"Requires flag: {condition.TargetId}",
            MudActionConditionTypes.MissingStoryFlag => $"Requires missing flag: {condition.TargetId}",
            MudActionConditionTypes.HasItem => $"Requires item: {condition.TargetId} x{condition.Quantity}",
            MudActionConditionTypes.HasSilver => $"Requires silver: {condition.Amount}",
            MudActionConditionTypes.HasGold => $"Requires gold: {condition.Amount}",
            MudActionConditionTypes.TimeSlot => $"Requires time slot: {FormatTimeSlots(condition.TimeSlots)}",
            _ => $"Requires: {condition.Type}",
        };

    private static string DescribeEffect(MudActionEffectDefinition effect) =>
        NormalizeType(effect.Type) switch
        {
			MudActionEffectTypes.Text => "Shows narrative text.",
            MudActionEffectTypes.AdvanceTime => $"Effect time: {FormatTimeCost(effect)}",
            MudActionEffectTypes.AddItem => $"Effect item: +{effect.TargetId} x{effect.Quantity}",
            MudActionEffectTypes.RemoveItem => $"Effect item: -{effect.TargetId} x{effect.Quantity}",
            MudActionEffectTypes.AddSilver => $"Effect silver: +{effect.Amount}",
            MudActionEffectTypes.SpendSilver => $"Effect silver: -{effect.Amount}",
            MudActionEffectTypes.AddGold => $"Effect gold: +{effect.Amount}",
            MudActionEffectTypes.SpendGold => $"Effect gold: -{effect.Amount}",
            MudActionEffectTypes.SetStoryFlag => $"Effect flag: set {effect.TargetId}",
            MudActionEffectTypes.ClearStoryFlag => $"Effect flag: clear {effect.TargetId}",
            MudActionEffectTypes.Journal => $"Effect journal: {effect.Text}",
            _ => $"Effect: {effect.Type}",
        };

    private static string DescribeAppliedEffect(MudActionEffectDefinition effect) =>
        NormalizeType(effect.Type) switch
        {
			MudActionEffectTypes.Text => effect.Text!,
            MudActionEffectTypes.AdvanceTime => $"Time advanced: {FormatTimeCost(effect)}",
            MudActionEffectTypes.AddItem => $"Item gained: {effect.TargetId} x{effect.Quantity}",
            MudActionEffectTypes.RemoveItem => $"Item spent: {effect.TargetId} x{effect.Quantity}",
            MudActionEffectTypes.AddSilver => $"Silver gained: {effect.Amount}",
            MudActionEffectTypes.SpendSilver => $"Silver spent: {effect.Amount}",
            MudActionEffectTypes.AddGold => $"Gold gained: {effect.Amount}",
            MudActionEffectTypes.SpendGold => $"Gold spent: {effect.Amount}",
            MudActionEffectTypes.SetStoryFlag => $"Flag set: {effect.TargetId}",
            MudActionEffectTypes.ClearStoryFlag => $"Flag cleared: {effect.TargetId}",
            MudActionEffectTypes.Journal => $"Journal: {effect.Text}",
            _ => $"Effect applied: {effect.Type}",
        };

    private static string FormatTimeCost(MudActionEffectDefinition effect)
    {
        var parts = new List<string>();
        if (effect.Days > 0)
        {
            parts.Add($"{effect.Days} day(s)");
        }

        if (effect.TimeSlots > 0)
        {
            parts.Add($"{effect.TimeSlots} slot(s)");
        }

        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    private static string FormatTimeSlots(IReadOnlyList<TimeSlot> timeSlots) =>
        timeSlots.Count == 0
            ? "none"
            : string.Join(", ", timeSlots);

    private static string NormalizeType(string type) =>
        string.IsNullOrWhiteSpace(type)
            ? ""
            : type.Trim().ToLowerInvariant();

    private readonly record struct MudActionAvailability(bool IsAvailable, string? BlockedReason)
    {
        public static MudActionAvailability Available { get; } = new(true, null);

        public static MudActionAvailability Blocked(string reason) => new(false, reason);
    }
}
