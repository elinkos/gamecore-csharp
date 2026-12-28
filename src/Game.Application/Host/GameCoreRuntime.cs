using System.Globalization;
using System.Text.Json;
using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Persistence;
using Game.Core.Serialization;
using StoryDsl;

namespace Game.Application;

/// <summary>
/// 面向多引擎（Godot / Unity / Unreal / Lua / WASM / Headless）的粗粒度统一宿主边界。
/// 通过单次命令分发、有序事件排队、以及可序列化的剧情游标与扩展状态，
/// 避免引擎胶水层直接耦合 90+ 细粒度业务服务。
/// </summary>
public sealed class GameCoreRuntime : IDisposable
{
    public const string DefaultStoryCursorExtensionKey = "story.cursor";

    private readonly GameSession _session;
    private readonly string _storyCursorExtensionKey;
    private readonly IDisposable _subscription;
    private readonly object _eventGate = new();
    private readonly List<EngineDomainEvent> _eventQueue = [];
    private long _nextEventSequence;
    private string? _activeStoryId;
    private StorySession? _activeStorySession;
    private bool _disposed;

    public GameCoreRuntime(
        GameSession session,
        string storyCursorExtensionKey = DefaultStoryCursorExtensionKey)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(storyCursorExtensionKey);
        _session = session;
        _storyCursorExtensionKey = storyCursorExtensionKey.Trim();
        _subscription = session.Events.SubscribeAll(OnSessionEvent);
    }

    public EngineRuntimeSnapshot GetSnapshot() => BuildSnapshot();

    public IReadOnlyList<EngineDomainEvent> DrainEvents()
    {
        lock (_eventGate)
        {
            if (_eventQueue.Count == 0)
            {
                return [];
            }

            var drained = _eventQueue.ToArray();
            _eventQueue.Clear();
            return drained;
        }
    }

    public ValueTask<EngineHostResponse> ExecuteAsync(
        EngineHostCommand command,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Kind);

        return ExecuteCoreAsync(command, cancellationToken);
    }

    public async ValueTask<string> ExecuteJsonAsync(
        string commandJson,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(commandJson);

        var command = JsonSerializer.Deserialize(
            commandJson,
            GameApplicationJsonContext.PortableDefault.EngineHostCommand)
            ?? throw new InvalidOperationException("Engine host command JSON could not be deserialized.");

        var response = await ExecuteAsync(command, cancellationToken);
        return JsonSerializer.Serialize(
            response,
            GameApplicationJsonContext.PortableDefault.EngineHostResponse);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _activeStorySession = null;
        _activeStoryId = null;
        _subscription.Dispose();
    }

    private async ValueTask<EngineHostResponse> ExecuteCoreAsync(
        EngineHostCommand command,
        CancellationToken cancellationToken)
    {
        var kind = command.Kind.Trim();
        var success = true;
        var message = "OK";
        string? payloadJson = null;

        switch (kind)
        {
            case EngineCommandKinds.StartNewGame:
                ClearActiveStory();
                _session.SessionFlowService.StartNewGame();
                break;

            case EngineCommandKinds.StartCampaign:
                ClearActiveStory();
                _session.SessionFlowService.StartCampaign();
                break;

            case EngineCommandKinds.StartPostStorySandbox:
                ClearActiveStory();
                _session.SessionFlowService.StartPostStorySandbox();
                break;

            case EngineCommandKinds.StartNextRound:
                ClearActiveStory();
                _session.SessionFlowService.StartNextRound();
                break;

            case EngineCommandKinds.ExportSaveJson:
                (success, message, payloadJson) = ExportSaveJson();
                break;

            case EngineCommandKinds.ImportSaveJson:
                (success, message) = ImportSaveJson(command.PayloadJson);
                break;

            case EngineCommandKinds.ExportProfileJson:
                payloadJson = JsonSerializer.Serialize(
                    GameProfileRecord.Create(_session.Profile),
                    GameCoreJsonContext.PortableDefault.GameProfileRecord);
                break;

            case EngineCommandKinds.ImportProfileJson:
                (success, message) = ImportProfileJson(command.PayloadJson);
                break;

            case EngineCommandKinds.GetSnapshot:
                break;

            case EngineCommandKinds.QueryParty:
                payloadJson = JsonSerializer.Serialize(
                    BuildPartySnapshot(),
                    GameApplicationJsonContext.PortableDefault.EnginePartySnapshot);
                break;

            case EngineCommandKinds.QueryInventory:
                payloadJson = JsonSerializer.Serialize(
                    BuildInventorySnapshot(),
                    GameApplicationJsonContext.PortableDefault.EngineInventorySnapshot);
                break;

            case EngineCommandKinds.UseItem:
                (success, message) = UseInventoryItem(command.TargetId, command.Argument);
                break;

            case EngineCommandKinds.ExecuteAction:
            {
                var step = _session.GameplayLoopService.ExecuteAction(RequireTargetId(command, kind));
                success = step.Success;
                message = step.Message;
                break;
            }

            case EngineCommandKinds.ExecuteMudCommand:
            {
                var step = _session.GameplayLoopService.ExecuteMudCommand(RequireTargetId(command, kind));
                success = step.Success;
                message = step.Message;
                break;
            }

            case EngineCommandKinds.EnterMap:
            {
                var actionResult = _session.GameActionDispatcher.Dispatch(new EnterMapAction(RequireTargetId(command, kind)));
                success = actionResult.Success;
                message = actionResult.Message ?? actionResult.Outcome.ToString();
                break;
            }

            case EngineCommandKinds.EnterWorldLocation:
            {
                var actionResult = _session.GameActionDispatcher.Dispatch(
                    new EnterWorldLocationAction(RequireTargetId(command, kind)));
                success = actionResult.Success;
                message = actionResult.Message ?? actionResult.Outcome.ToString();
                break;
            }

            case EngineCommandKinds.InteractWorldLocation:
            {
                var actionResult = _session.GameActionDispatcher.Dispatch(
                    new InteractWorldLocationAction(RequireTargetId(command, kind)));
                success = actionResult.Success;
                message = actionResult.Message ?? actionResult.Outcome.ToString();
                break;
            }

            case EngineCommandKinds.RequestBattle:
            {
                var actionResult = _session.GameActionDispatcher.Dispatch(
                    new RequestBattleAction(RequireTargetId(command, kind), command.Argument));
                success = actionResult.Success;
                message = actionResult.Message ?? actionResult.Outcome.ToString();
                break;
            }

            case EngineCommandKinds.SetWorldview:
                _session.WorldviewService.SetActiveWorldview(RequireTargetId(command, kind));
                break;

            case EngineCommandKinds.OpenShop:
                payloadJson = JsonSerializer.Serialize(
                    BuildShopSnapshot(RequireTargetId(command, kind)),
                    GameApplicationJsonContext.PortableDefault.EngineShopSnapshot);
                break;

            case EngineCommandKinds.BuyShopItem:
                (success, message) = BuyFromShop(command);
                break;

            case EngineCommandKinds.SellInventoryItem:
                (success, message) = SellInventoryItem(command.TargetId, command.IndexValue ?? 1);
                break;

            case EngineCommandKinds.DispatchCardDuel:
                (success, message, payloadJson) = DispatchCardDuel(command);
                break;

            case EngineCommandKinds.StartStory:
                (success, message) = await StartStoryAsync(RequireTargetId(command, kind), cancellationToken);
                break;

            case EngineCommandKinds.AdvanceStory:
                (success, message) = await AdvanceActiveStoryAsync(cancellationToken);
                break;

            case EngineCommandKinds.ContinueStoryDialogue:
                (success, message) = await ContinueStoryDialogueAsync(cancellationToken);
                break;

            case EngineCommandKinds.SubmitStoryChoice:
                (success, message) = await SubmitStoryChoiceAsync(command.IndexValue, cancellationToken);
                break;

            case EngineCommandKinds.SubmitStoryInteraction:
                (success, message) = await SubmitStoryInteractionAsync(command.Argument, cancellationToken);
                break;

            case EngineCommandKinds.CaptureStoryCursor:
                (success, message, payloadJson) = CaptureStoryCursor(command.TargetId);
                break;

            case EngineCommandKinds.RestoreStoryCursor:
                (success, message) = RestoreStoryCursor(command.TargetId, command.PayloadJson);
                break;

            case EngineCommandKinds.ExecuteStoryCommandLine:
                await _session.StoryService.CommandLine.ExecuteAsync(RequireTargetId(command, kind), cancellationToken);
                break;

            case EngineCommandKinds.GetExtensionState:
                success = _session.State.Extensions.TryGetRaw(RequireTargetId(command, kind), out payloadJson);
                message = success ? "OK" : $"Extension state '{command.TargetId}' was not found.";
                break;

            case EngineCommandKinds.SetExtensionState:
                _session.State.Extensions.SetRaw(
                    RequireTargetId(command, kind),
                    command.PayloadJson ?? command.Argument ?? string.Empty);
                break;

            case EngineCommandKinds.RemoveExtensionState:
                success = _session.State.Extensions.Remove(RequireTargetId(command, kind));
                message = success ? "OK" : $"Extension state '{command.TargetId}' was not found.";
                break;

            case EngineCommandKinds.DrainEvents:
                break;

            default:
                success = false;
                message = $"Unsupported engine command '{kind}'.";
                break;
        }

        return new EngineHostResponse(
            success,
            kind,
            message,
            BuildSnapshot(),
            DrainEvents(),
            payloadJson);
    }

    private async ValueTask<(bool Success, string Message)> StartStoryAsync(
        string storyId,
        CancellationToken cancellationToken)
    {
        _activeStoryId = storyId;
        _activeStorySession = _session.StoryService.StartSession(storyId);
        return await AdvanceActiveStoryAsync(cancellationToken);
    }

    private async ValueTask<(bool Success, string Message)> ContinueStoryDialogueAsync(
        CancellationToken cancellationToken)
    {
        if (_activeStorySession is null || _activeStorySession.Status != StoryCursorStatus.AwaitingDialogue)
        {
            return (false, "No active dialogue prompt to continue.");
        }

        await _activeStorySession.ContinueDialogueAsync(
            _session.StoryService.CompletionObserverInstance,
            cancellationToken);
        return await AdvanceActiveStoryAsync(cancellationToken);
    }

    private async ValueTask<(bool Success, string Message)> SubmitStoryChoiceAsync(
        int? selectedIndex,
        CancellationToken cancellationToken)
    {
        if (_activeStorySession is null || _activeStorySession.Status != StoryCursorStatus.AwaitingChoice)
        {
            return (false, "No active choice prompt to submit.");
        }

        if (selectedIndex is null)
        {
            return (false, "Story choice submission requires IndexValue.");
        }

        await _activeStorySession.SubmitChoiceAsync(
            selectedIndex.Value,
            _session.StoryService.CompletionObserverInstance,
            cancellationToken);
        return await AdvanceActiveStoryAsync(cancellationToken);
    }

    private async ValueTask<(bool Success, string Message)> SubmitStoryInteractionAsync(
        string? outcome,
        CancellationToken cancellationToken)
    {
        if (_activeStorySession is null || _activeStorySession.Status != StoryCursorStatus.AwaitingInteraction)
        {
            return (false, "No active interaction prompt to submit.");
        }

        if (string.IsNullOrWhiteSpace(outcome))
        {
            return (false, "Story interaction submission requires Argument outcome.");
        }

        await _activeStorySession.SubmitInteractionResultAsync(
            new StoryInteractionResult(outcome.Trim()),
            _session.StoryService.CompletionObserverInstance,
            cancellationToken);
        return await AdvanceActiveStoryAsync(cancellationToken);
    }

    private async ValueTask<(bool Success, string Message)> AdvanceActiveStoryAsync(
        CancellationToken cancellationToken)
    {
        if (_activeStorySession is null || _activeStoryId is null)
        {
            return (false, "No active story session.");
        }

        var step = await _activeStorySession.AdvanceAsync(
            _session.StoryService.RuntimeHost,
            _session.StoryService.CompletionObserverInstance,
            cancellationToken);
        if (step.IsFinished)
        {
            var finishedStatus = step.Status;
            ClearActiveStory();
            _session.State.Extensions.Remove(_storyCursorExtensionKey);
            return finishedStatus == StoryCursorStatus.Completed
                ? (true, "Completed")
                : (false, $"Story ended with status '{finishedStatus}'.");
        }

        return (true, step.Status.ToString());
    }

    private (bool Success, string Message, string? PayloadJson) CaptureStoryCursor(string? extensionKey)
    {
        if (_activeStorySession is null || _activeStoryId is null)
        {
            return (false, "No active story session to capture.", null);
        }

        var envelope = new EngineStoryCursorEnvelope(_activeStoryId, _activeStorySession.CaptureSnapshot());
        var key = string.IsNullOrWhiteSpace(extensionKey) ? _storyCursorExtensionKey : extensionKey.Trim();
        _session.State.Extensions.Set(
            key,
            envelope,
            GameApplicationJsonContext.PortableDefault.EngineStoryCursorEnvelope);
        var json = JsonSerializer.Serialize(
            envelope,
            GameApplicationJsonContext.PortableDefault.EngineStoryCursorEnvelope);
        return (true, "OK", json);
    }

    private (bool Success, string Message) RestoreStoryCursor(string? extensionKey, string? payloadJson)
    {
        EngineStoryCursorEnvelope? envelope;
        if (!string.IsNullOrWhiteSpace(payloadJson))
        {
            envelope = JsonSerializer.Deserialize(
                payloadJson,
                GameApplicationJsonContext.PortableDefault.EngineStoryCursorEnvelope);
        }
        else
        {
            var key = string.IsNullOrWhiteSpace(extensionKey) ? _storyCursorExtensionKey : extensionKey.Trim();
            if (!_session.State.Extensions.TryGet(
                key,
                GameApplicationJsonContext.PortableDefault.EngineStoryCursorEnvelope,
                out envelope))
            {
                return (false, $"Story cursor extension '{key}' was not found.");
            }
        }

        if (envelope is null || string.IsNullOrWhiteSpace(envelope.StoryId))
        {
            return (false, "Invalid story cursor envelope.");
        }

        _activeStoryId = envelope.StoryId;
        _activeStorySession = _session.StoryService.RestoreSession(envelope.StoryId, envelope.Cursor);
        return (true, "OK");
    }

    private (bool Success, string Message, string? PayloadJson) ExportSaveJson()
    {
        if (_activeStorySession is not null)
        {
            var capture = CaptureStoryCursor(extensionKey: null);
            if (!capture.Success)
            {
                return capture;
            }
        }

        var save = _session.SaveGameService.CreateSave();
        var json = JsonSerializer.Serialize(save, GameCoreJsonContext.PortableDefault.SaveGame);
        return (true, "OK", json);
    }

    private (bool Success, string Message) ImportSaveJson(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return (false, "Save import requires PayloadJson.");
        }

        SaveGame? save;
        try
        {
            save = JsonSerializer.Deserialize(payloadJson, GameCoreJsonContext.PortableDefault.SaveGame);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return (false, $"Invalid save JSON: {exception.Message}");
        }

        if (save is null)
        {
            return (false, "Save JSON could not be deserialized.");
        }

        var upgraded = save.UpgradeToCurrent();
        if (!SaveGameValidation.TryValidate(upgraded, out var errors))
        {
            return (false, "Save validation failed: " + string.Join("; ", errors.Take(5)));
        }

        _session.SaveGameService.LoadSave(upgraded);
        if (_session.State.Extensions.Contains(_storyCursorExtensionKey))
        {
            var restored = RestoreStoryCursor(_storyCursorExtensionKey, payloadJson: null);
            if (!restored.Success)
            {
                return restored;
            }
        }

        return (true, "OK");
    }

    private (bool Success, string Message) ImportProfileJson(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return (false, "Profile import requires PayloadJson.");
        }

        GameProfileRecord? record;
        try
        {
            record = JsonSerializer.Deserialize(payloadJson, GameCoreJsonContext.PortableDefault.GameProfileRecord);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return (false, $"Invalid profile JSON: {exception.Message}");
        }

        if (record is null || record.Version is < 2 or > GameProfileRecord.CurrentVersion)
        {
            return (false, "Unsupported or empty profile record.");
        }

        _session.ReplaceProfile(record.Restore());
        return (true, "OK");
    }

    private EnginePartySnapshot BuildPartySnapshot()
    {
        static EnginePartyMemberSummary ToSummary(CharacterInstance member, string placement) => new(
            member.Id,
            member.Name,
            placement,
            member.Level,
            member.CurrentHp,
            member.MaxHp,
            member.CurrentMp,
            member.MaxMp,
            member.CurrentHp > 0);

        var party = _session.State.Party;
        return new EnginePartySnapshot(
            party.Members.Select(member => ToSummary(member, "Member")).ToArray(),
            party.Followers.Select(member => ToSummary(member, "Follower")).ToArray(),
            party.Reserves.Select(member => ToSummary(member, "Reserve")).ToArray());
    }

    private EngineInventorySnapshot BuildInventorySnapshot()
    {
        var inventory = _session.State.Inventory;
        var entries = inventory.Entries.Select(entry => entry switch
        {
            StackInventoryEntry stack => new EngineInventoryEntrySummary(
                stack.EntryNumber,
                "stack",
                stack.Item.Id,
                stack.Item.Name,
                stack.Item.Type.ToString(),
                stack.Quantity,
                stack.Item.CanDrop),
            EquipmentInstanceInventoryEntry equipment => new EngineInventoryEntrySummary(
                equipment.EntryNumber,
                "equipment_instance",
                equipment.Definition.Id,
                equipment.Definition.Name,
                equipment.Definition.Type.ToString(),
                1,
                equipment.Definition.CanDrop,
                equipment.Equipment.Id),
            _ => new EngineInventoryEntrySummary(
                entry.EntryNumber,
                entry.GetType().Name,
                entry.Definition.Id,
                entry.Definition.Name,
                entry.Definition.Type.ToString(),
                1,
                entry.Definition.CanDrop),
        }).ToArray();

        return new EngineInventorySnapshot(
            _session.State.Currency.Silver,
            _session.State.Currency.Gold,
            inventory.NextEntryNumber,
            entries);
    }

    private (bool Success, string Message) UseInventoryItem(string? targetEntryOrItemId, string? targetCharacterId)
    {
        var entry = ResolveInventoryEntry(targetEntryOrItemId);
        if (entry is null)
        {
            return (false, $"Inventory entry '{targetEntryOrItemId}' was not found.");
        }

        var characterId = string.IsNullOrWhiteSpace(targetCharacterId)
            ? _session.State.Party.Members.FirstOrDefault()?.Id ?? string.Empty
            : targetCharacterId.Trim();
        if (string.IsNullOrWhiteSpace(characterId) || !_session.State.Party.TryGetMember(characterId, out _))
        {
            return (false, $"Party member '{characterId}' was not found.");
        }

        var result = _session.ItemUseService.Use(entry, characterId);
        return (result.Success, result.Message);
    }

    private EngineShopSnapshot BuildShopSnapshot(string shopId)
    {
        var view = _session.ShopService.Open(shopId);
        return new EngineShopSnapshot(
            view.Definition.Id,
            view.Definition.Name,
            view.Products.Select(static p => new EngineShopProductSummary(
                p.ProductIndex,
                p.Item.Id,
                p.DisplayName,
                p.ItemType.ToString(),
                p.Price,
                p.PremiumPrice,
                p.PurchasedQuantity,
                p.RemainingLimit)).ToArray());
    }

    private (bool Success, string Message) BuyFromShop(EngineHostCommand command)
    {
        var shopId = RequireTargetId(command, EngineCommandKinds.BuyShopItem);
        var productIndex = command.IndexValue;
        var quantity = 1;
        ShopCurrencyKind? currencyKind = null;

        if (!string.IsNullOrWhiteSpace(command.PayloadJson))
        {
            var payload = JsonSerializer.Deserialize(
                command.PayloadJson,
                GameApplicationJsonContext.PortableDefault.EngineShopBuyPayload);
            if (payload is not null)
            {
                productIndex ??= payload.ProductIndex;
                quantity = payload.Quantity;
                if (!string.IsNullOrWhiteSpace(payload.Currency) &&
                    Enum.TryParse<ShopCurrencyKind>(payload.Currency.Trim(), ignoreCase: true, out var parsedCurrency))
                {
                    currencyKind = parsedCurrency;
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(command.Argument))
        {
            if (int.TryParse(command.Argument.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedQty))
            {
                quantity = parsedQty;
            }
            else if (Enum.TryParse<ShopCurrencyKind>(command.Argument.Trim(), ignoreCase: true, out var parsedCurrency))
            {
                currencyKind = parsedCurrency;
            }
        }

        if (productIndex is null)
        {
            return (false, "Shop purchase requires IndexValue or PayloadJson.ProductIndex.");
        }

        var result = _session.ShopService.Buy(shopId, productIndex.Value, quantity, currencyKind);
        return (result.Success, result.Message);
    }

    private (bool Success, string Message) SellInventoryItem(string? targetEntryOrItemId, int quantity)
    {
        var entry = ResolveInventoryEntry(targetEntryOrItemId);
        if (entry is null)
        {
            return (false, $"Inventory entry '{targetEntryOrItemId}' was not found.");
        }

        var result = _session.ShopService.Sell(entry, quantity);
        return (result.Success, result.Message);
    }

    private (bool Success, string Message, string? PayloadJson) DispatchCardDuel(EngineHostCommand command)
    {
        var action = RequireTargetId(command, EngineCommandKinds.DispatchCardDuel).ToLowerInvariant();
        switch (action)
        {
            case "start":
                _session.CardDuelService.StartDuel(command.Argument);
                break;
            case "restore":
                _session.CardDuelService.RestoreDuel();
                break;
            case "cancel":
                _session.CardDuelService.CancelDuel();
                break;
            case CardDuelCommand.Draw:
            case CardDuelCommand.Stand:
            {
                var result = _session.CardDuelService.Dispatch(new CardDuelCommand(action));
                if (!result.Accepted)
                {
                    return (
                        false,
                        result.RejectionCode ?? GameplayCommandResult.RejectionNotAcceptingCommands,
                        JsonSerializer.Serialize(BuildCardDuelSnapshot(), GameApplicationJsonContext.PortableDefault.EngineCardDuelSnapshot));
                }

                break;
            }
            case "status":
                break;
            default:
                return (false, $"Unsupported card duel action '{action}'.", null);
        }

        return (
            true,
            "OK",
            JsonSerializer.Serialize(BuildCardDuelSnapshot(), GameApplicationJsonContext.PortableDefault.EngineCardDuelSnapshot));
    }

    private EngineCardDuelSnapshot BuildCardDuelSnapshot()
    {
        var active = _session.CardDuelService.Active;
        var state = active?.State ?? _session.State.CardDuel;
        return new EngineCardDuelSnapshot(
            active?.Phase.ToString(),
            state?.Phase.ToString(),
            state?.Outcome?.ToString(),
            state?.PlayerHand.ToArray() ?? [],
            state?.DealerHand.ToArray() ?? [],
            state?.Deck.Count ?? 0);
    }

    private InventoryEntry? ResolveInventoryEntry(string? targetEntryOrItemId)
    {
        if (string.IsNullOrWhiteSpace(targetEntryOrItemId))
        {
            return null;
        }

        var key = targetEntryOrItemId.Trim();
        var entries = _session.State.Inventory.Entries;
        if (long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var entryNumber))
        {
            return entries.FirstOrDefault(e => e.EntryNumber == entryNumber);
        }

        return entries.FirstOrDefault(e =>
                   e is EquipmentInstanceInventoryEntry equipment &&
                   string.Equals(equipment.Equipment.Id, key, StringComparison.Ordinal))
               ?? entries.FirstOrDefault(e => string.Equals(e.Definition.Id, key, StringComparison.Ordinal));
    }

    private EngineRuntimeSnapshot BuildSnapshot()
    {
        var loop = _session.GameplayLoopService.GetSnapshot();
        var state = _session.State;
        var partyIds = state.Party.Members.Select(static member => member.Id).ToArray();
        var actions = loop.Actions
            .Select(static action => new EngineActionSummary(
                action.Id,
                action.Surface,
                action.Kind,
                action.Name,
                action.Description,
                action.IsAvailable,
                action.BlockedReason,
                action.ConsumedTimeSlots))
            .ToArray();
        var extensionIds = state.Extensions.Entries.Keys
            .OrderBy(static key => key, StringComparer.Ordinal)
            .ToArray();

        int queuedCount;
        lock (_eventGate)
        {
            queuedCount = _eventQueue.Count;
        }

        return new EngineRuntimeSnapshot(
            _session.GameId,
            loop.WorldviewId,
            loop.CurrentPhase,
            loop.Round,
            loop.Difficulty,
            state.Clock.TotalDays,
            state.Clock.TimeSlot.ToString(),
            loop.CurrentMapId,
            loop.CurrentMudRoomId,
            loop.LastStoryId,
            state.Currency.Silver,
            state.Currency.Gold,
            partyIds,
            actions,
            BuildStoryPromptSnapshot(),
            extensionIds,
            queuedCount);
    }

    private EngineStoryPromptSnapshot? BuildStoryPromptSnapshot()
    {
        if (_activeStorySession is null || _activeStoryId is null)
        {
            return null;
        }

        var step = _activeStorySession.CurrentState;
        return new EngineStoryPromptSnapshot(
            step.Status,
            _activeStoryId,
            step.SegmentId,
            step.ExecutedSteps,
            Dialogue: step.Dialogue is { } dialogue
                ? new EngineStoryDialogueSnapshot(
                    _session.StoryService.InterpolateText(dialogue.Speaker),
                    _session.StoryService.InterpolateText(dialogue.Text))
                : null,
            Choice: step.Choice is { } choice
                ? new EngineStoryChoiceSnapshot(
                    _session.StoryService.InterpolateText(choice.Speaker),
                    _session.StoryService.InterpolateText(choice.Text),
                    choice.Options.Select(_session.StoryService.InterpolateText).ToArray())
                : null,
            Interaction: step.Interaction is { } interaction
                ? new EngineStoryInteractionSnapshot(
                    interaction.Kind,
                    interaction.AvailableOutcomes.ToArray())
                : null);
    }

    private void OnSessionEvent(ISessionEvent sessionEvent)
    {
        if (sessionEvent is SaveLoadedEvent)
        {
            ClearActiveStory();
        }

        lock (_eventGate)
        {
            _nextEventSequence += 1;
            _eventQueue.Add(new EngineDomainEvent(_nextEventSequence, sessionEvent.GetType().Name));
        }
    }

    private void ClearActiveStory()
    {
        _activeStorySession = null;
        _activeStoryId = null;
    }

    private static string RequireTargetId(EngineHostCommand command, string kind)
    {
        if (string.IsNullOrWhiteSpace(command.TargetId))
        {
            throw new InvalidOperationException($"Engine command '{kind}' requires TargetId.");
        }

        return command.TargetId.Trim();
    }
}
