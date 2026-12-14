using Game.Core.Definitions;
using Game.Core.Quest;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

public sealed record BattleEncounterResultProjectionResult(
    string EncounterId,
    string BattleId,
    string Outcome,
    BattleResultProjectionDefinition? Projection,
    GameActionResult? ActionResult,
    IReadOnlyList<BattleResultAppliedEffect> AppliedEffects,
    BattleHistoryEntry? HistoryEntry)
{
    public bool HasProjection => Projection is not null;

    public bool HasActionResult => ActionResult is not null;
}

public sealed record BattleResultAppliedEffect(
    string Kind,
    string? TargetId,
    int Amount);

public sealed record BattleResultWritebackResult(
    string EncounterId,
    string BattleId,
    string Outcome,
    bool HasProjection,
    IReadOnlyList<BattleResultAppliedEffect> AppliedEffects,
    GameActionResult? ActionResult,
    BattleHistoryEntry HistoryEntry)
{
    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    public bool HasActionResult => ActionResult is not null;
}

public sealed class BattleEncounterResultProjectionService
{
    private readonly GameSession _session;

    public BattleEncounterResultProjectionService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public BattleEncounterResultProjectionResult Apply(
        BattleEncounterRequest request,
        bool isWin,
        IReadOnlyList<string>? selectedCharacterIds = null,
        string source = BattleHistorySources.Encounter,
        string? runId = null) =>
        Apply(
            request,
            isWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose,
            selectedCharacterIds,
            source,
            runId);

    public BattleEncounterResultProjectionResult Apply(
        BattleEncounterRequest request,
        string outcome,
        IReadOnlyList<string>? selectedCharacterIds = null,
        string source = BattleHistorySources.Encounter,
        string? runId = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalizedOutcome))
        {
            throw new InvalidOperationException($"Unsupported battle encounter outcome '{outcome}'.");
        }

        var projection = request.Encounter.ResultProjections.FirstOrDefault(candidate =>
            string.Equals(
                BattleResultProjectionOutcomes.Normalize(candidate.Outcome),
                normalizedOutcome,
                StringComparison.Ordinal));
        if (projection is null)
        {
            var result = new BattleEncounterResultProjectionResult(
                request.EncounterId,
                request.BattleId,
                normalizedOutcome,
                Projection: null,
                ActionResult: null,
                AppliedEffects: [],
                HistoryEntry: null);
            var entry = _session.BattleHistoryService.RecordProjection(
                request,
                result,
                selectedCharacterIds,
                source,
                runId);
            return result with { HistoryEntry = entry };
        }

        if (!string.IsNullOrWhiteSpace(projection.JournalLog))
        {
            _session.State.Journal.Append(_session.State.Clock, projection.JournalLog!);
            _session.Events.Publish(new JournalChangedEvent());
        }

        var appliedEffects = ApplyEffects(projection.Effects);

        if (string.Equals(normalizedOutcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal))
        {
            _session.QuestService.AdvanceObjective(nameof(ObjectiveType.Kill), request.BattleId);
            _session.QuestService.AdvanceObjective(nameof(ObjectiveType.Kill), request.EncounterId);
            _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.Kill), request.BattleId);
            _session.OnlineQuestService.RecordFact(nameof(ObjectiveType.Kill), request.EncounterId);
        }

        var actionResult = projection.Flow is null
            ? null
            : _session.GameActionDispatcher.Dispatch(new RequestFlowAction(projection.Flow));

        var projectedResult = new BattleEncounterResultProjectionResult(
            request.EncounterId,
            request.BattleId,
            normalizedOutcome,
            projection,
            actionResult,
            appliedEffects,
            HistoryEntry: null);
        var projectedEntry = _session.BattleHistoryService.RecordProjection(
            request,
            projectedResult,
            selectedCharacterIds,
            source,
            runId);
        return projectedResult with { HistoryEntry = projectedEntry };
    }

    public BattleResultWritebackResult ApplyWriteback(
        BattleEncounterRequest request,
        string outcome,
        IReadOnlyList<string>? selectedCharacterIds = null,
        string source = BattleHistorySources.Encounter,
        string? runId = null)
    {
        var projection = Apply(request, outcome, selectedCharacterIds, source, runId);
        return new BattleResultWritebackResult(
            projection.EncounterId,
            projection.BattleId,
            projection.Outcome,
            projection.HasProjection,
            projection.AppliedEffects,
            projection.ActionResult,
            projection.HistoryEntry
            ?? throw new InvalidOperationException("Battle result projection did not write a history entry."));
    }

    public BattleResultWritebackResult ApplyWriteback(
        BattleEncounterRequest request,
        bool isWin,
        IReadOnlyList<string>? selectedCharacterIds = null,
        string source = BattleHistorySources.Encounter,
        string? runId = null) =>
        ApplyWriteback(
            request,
            isWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose,
            selectedCharacterIds,
            source,
            runId);

    private IReadOnlyList<BattleResultAppliedEffect> ApplyEffects(IReadOnlyList<BattleResultProjectionEffectDefinition> effects)
    {
        var appliedEffects = new List<BattleResultAppliedEffect>(effects.Count);
        foreach (var effect in effects)
        {
            if (ApplyEffect(effect) is { } appliedEffect)
            {
                appliedEffects.Add(appliedEffect);
            }
        }

        return appliedEffects;
    }

    private BattleResultAppliedEffect? ApplyEffect(BattleResultProjectionEffectDefinition effect)
    {
        ArgumentNullException.ThrowIfNull(effect);

        return effect switch
        {
            BattleResultCurrencyEffectDefinition currency => ApplyCurrencyEffect(currency),
            BattleResultItemEffectDefinition item => ApplyItemEffect(item),
            BattleResultSetStoryFlagEffectDefinition flag => ApplySetStoryFlagEffect(flag),
            BattleResultClearStoryFlagEffectDefinition flag => ApplyClearStoryFlagEffect(flag),
            _ => throw new InvalidOperationException(
                $"Unsupported battle result projection effect '{effect.GetType().Name}'."),
        };
    }

    private BattleResultAppliedEffect? ApplyCurrencyEffect(BattleResultCurrencyEffectDefinition effect)
    {
        var currency = BattleResultProjectionCurrencies.Normalize(effect.Currency);
        if (!BattleResultProjectionCurrencies.IsKnown(currency))
        {
            throw new InvalidOperationException($"Unsupported battle result projection currency '{effect.Currency}'.");
        }

        var amount = ResolveCurrencyDelta(effect);
        if (amount == 0)
        {
            return null;
        }

        switch (currency)
        {
            case BattleResultProjectionCurrencies.Silver:
                _session.State.Currency.ChangeSilver(amount);
                break;
            case BattleResultProjectionCurrencies.Gold:
                _session.State.Currency.ChangeGold(amount);
                break;
        }

        _session.Events.Publish(new CurrencyChangedEvent());
        return new BattleResultAppliedEffect("currency", currency, amount);
    }

    private int ResolveCurrencyDelta(BattleResultCurrencyEffectDefinition effect)
    {
        if (effect.Amount >= 0 || !effect.ClampSpendToAvailable)
        {
            return effect.Amount;
        }

        if (effect.Amount == int.MinValue)
        {
            throw new InvalidOperationException("Battle result projection currency amount is outside supported range.");
        }

        var requestedSpend = -effect.Amount;
        var available = BattleResultProjectionCurrencies.Normalize(effect.Currency) switch
        {
            BattleResultProjectionCurrencies.Silver => _session.State.Currency.Silver,
            BattleResultProjectionCurrencies.Gold => _session.State.Currency.Gold,
            _ => 0,
        };
        return -Math.Min(available, requestedSpend);
    }

    private BattleResultAppliedEffect? ApplyItemEffect(BattleResultItemEffectDefinition effect)
    {
        if (effect.Quantity == int.MinValue)
        {
            throw new InvalidOperationException("Battle result projection item quantity is outside supported range.");
        }

        var item = _session.ContentRepository.GetItem(effect.ItemId);
        if (effect.Quantity > 0)
        {
            _session.InventoryService.AddItem(item, effect.Quantity);
            return new BattleResultAppliedEffect("item", item.Id, effect.Quantity);
        }

        if (effect.Quantity < 0)
        {
            _session.InventoryService.RemoveItem(item, -effect.Quantity);
            return new BattleResultAppliedEffect("item", item.Id, effect.Quantity);
        }

        return null;
    }

    private BattleResultAppliedEffect ApplySetStoryFlagEffect(BattleResultSetStoryFlagEffectDefinition effect)
    {
        _session.State.Story.SetVariable(effect.Flag, ExprValue.FromBoolean(true));
        _session.Events.Publish(new StoryStateChangedEvent());
        return new BattleResultAppliedEffect("set_flag", effect.Flag, 1);
    }

    private BattleResultAppliedEffect? ApplyClearStoryFlagEffect(BattleResultClearStoryFlagEffectDefinition effect)
    {
        if (_session.State.Story.RemoveVariable(effect.Flag))
        {
            _session.Events.Publish(new StoryStateChangedEvent());
            return new BattleResultAppliedEffect("clear_flag", effect.Flag, 1);
        }

        return null;
    }
}
