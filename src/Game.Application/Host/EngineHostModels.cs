using System.Text.Json.Serialization;
using StoryDsl;

namespace Game.Application;

public static class EngineCommandKinds
{
    public const string StartNewGame = "session.start_new";
    public const string StartCampaign = "session.start_campaign";
    public const string StartPostStorySandbox = "session.start_sandbox";
    public const string StartNextRound = "session.start_next_round";
    public const string ExportSaveJson = "session.save_export";
    public const string ImportSaveJson = "session.save_load";
    public const string ExportProfileJson = "profile.export";
    public const string ImportProfileJson = "profile.load";
    public const string GetSnapshot = "gameplay.get_snapshot";
    public const string QueryParty = "gameplay.query_party";
    public const string QueryInventory = "gameplay.query_inventory";
    public const string UseItem = "gameplay.use_item";
    public const string ExecuteAction = "gameplay.execute_action";
    public const string ExecuteMudCommand = "gameplay.mud_command";
    public const string EnterMap = "world.enter_map";
    public const string EnterWorldLocation = "world.enter_location";
    public const string InteractWorldLocation = "world.interact_location";
    public const string RequestBattle = "battle.request";
    public const string SetWorldview = "worldview.set";
    public const string OpenShop = "shop.open";
    public const string BuyShopItem = "shop.buy";
    public const string SellInventoryItem = "shop.sell";
    public const string DispatchCardDuel = "card_duel.dispatch";
    public const string StartStory = "story.start";
    public const string AdvanceStory = "story.advance";
    public const string ContinueStoryDialogue = "story.continue_dialogue";
    public const string SubmitStoryChoice = "story.submit_choice";
    public const string SubmitStoryInteraction = "story.submit_interaction";
    public const string CaptureStoryCursor = "story.capture_cursor";
    public const string RestoreStoryCursor = "story.restore_cursor";
    public const string ExecuteStoryCommandLine = "story.execute_command_line";
    public const string GetExtensionState = "extensions.get";
    public const string SetExtensionState = "extensions.set";
    public const string RemoveExtensionState = "extensions.remove";
    public const string DrainEvents = "events.drain";
}

public sealed record EngineHostCommand(
    string Kind,
    string? TargetId = null,
    string? Argument = null,
    int? IndexValue = null,
    string? PayloadJson = null);

public sealed record EngineDomainEvent(
    long Sequence,
    string EventType);

public sealed record EngineActionSummary(
    string Id,
    string Surface,
    string Kind,
    string Name,
    string Description,
    bool IsAvailable,
    string? BlockedReason,
    int ConsumedTimeSlots);

public sealed record EngineStoryDialogueSnapshot(
    string Speaker,
    string Text);

public sealed record EngineStoryChoiceSnapshot(
    string Speaker,
    string Text,
    IReadOnlyList<string> Options);

public sealed record EngineStoryInteractionSnapshot(
    string Kind,
    IReadOnlyList<string> AvailableOutcomes);

public sealed record EngineStoryPromptSnapshot(
    StoryCursorStatus Status,
    string StoryId,
    string SegmentId,
    int ExecutedSteps,
    EngineStoryDialogueSnapshot? Dialogue = null,
    EngineStoryChoiceSnapshot? Choice = null,
    EngineStoryInteractionSnapshot? Interaction = null);

public sealed record EngineStoryCursorEnvelope(
    string StoryId,
    StoryCursorSnapshot Cursor);

public sealed record EngineRuntimeSnapshot(
    string GameId,
    string WorldviewId,
    [property: JsonConverter(typeof(JsonStringEnumConverter<GameplayLoopPhase>))] GameplayLoopPhase Phase,
    int Round,
    string Difficulty,
    int Day,
    string TimeSlot,
    string CurrentMapId,
    string CurrentMudRoomId,
    string? LastStoryId,
    int Silver,
    int Gold,
    IReadOnlyList<string> PartyMemberIds,
    IReadOnlyList<EngineActionSummary> AvailableActions,
    EngineStoryPromptSnapshot? ActiveStory,
    IReadOnlyList<string> ExtensionModuleIds,
    int QueuedEventCount);

public sealed record EnginePartyMemberSummary(
    string Id,
    string Name,
    string Placement,
    int Level,
    int CurrentHp,
    int MaxHp,
    int CurrentMp,
    int MaxMp,
    bool IsAlive);

public sealed record EnginePartySnapshot(
    IReadOnlyList<EnginePartyMemberSummary> Members,
    IReadOnlyList<EnginePartyMemberSummary> Followers,
    IReadOnlyList<EnginePartyMemberSummary> Reserves);

public sealed record EngineInventoryEntrySummary(
    long EntryNumber,
    string Kind,
    string ItemId,
    string Name,
    string ItemType,
    int Quantity,
    bool CanDrop,
    string? EquipmentInstanceId = null);

public sealed record EngineInventorySnapshot(
    int Silver,
    int Gold,
    long NextEntryNumber,
    IReadOnlyList<EngineInventoryEntrySummary> Entries);

public sealed record EngineShopProductSummary(
    int ProductIndex,
    string ItemId,
    string DisplayName,
    string ItemType,
    int? Price,
    int? PremiumPrice,
    int PurchasedQuantity,
    int? RemainingLimit);

public sealed record EngineShopSnapshot(
    string ShopId,
    string Name,
    IReadOnlyList<EngineShopProductSummary> Products);

public sealed record EngineShopBuyPayload(
    int ProductIndex,
    int Quantity = 1,
    string? Currency = null);

public sealed record EngineCardDuelSnapshot(
    string? ActivityPhase,
    string? DuelPhase,
    string? Outcome,
    IReadOnlyList<int> PlayerHand,
    IReadOnlyList<int> DealerHand,
    int DeckCount);

public sealed record EngineHostResponse(
    bool Success,
    string CommandKind,
    string Message,
    EngineRuntimeSnapshot Snapshot,
    IReadOnlyList<EngineDomainEvent> Events,
    string? PayloadJson = null);
