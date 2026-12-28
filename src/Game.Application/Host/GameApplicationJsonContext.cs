using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Core.Serialization;
using StoryDsl;

using Game.Foundation.Serialization;

namespace Game.Application;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(EngineHostCommand))]
[JsonSerializable(typeof(EngineHostResponse))]
[JsonSerializable(typeof(EngineRuntimeSnapshot))]
[JsonSerializable(typeof(EngineDomainEvent))]
[JsonSerializable(typeof(EngineActionSummary))]
[JsonSerializable(typeof(EngineStoryPromptSnapshot))]
[JsonSerializable(typeof(EngineStoryDialogueSnapshot))]
[JsonSerializable(typeof(EngineStoryChoiceSnapshot))]
[JsonSerializable(typeof(EngineStoryInteractionSnapshot))]
[JsonSerializable(typeof(EngineStoryCursorEnvelope))]
[JsonSerializable(typeof(EnginePartyMemberSummary))]
[JsonSerializable(typeof(EnginePartySnapshot))]
[JsonSerializable(typeof(EngineInventoryEntrySummary))]
[JsonSerializable(typeof(EngineInventorySnapshot))]
[JsonSerializable(typeof(EngineShopProductSummary))]
[JsonSerializable(typeof(EngineShopSnapshot))]
[JsonSerializable(typeof(EngineShopBuyPayload))]
[JsonSerializable(typeof(EngineCardDuelSnapshot))]
[JsonSerializable(typeof(StoryCursorSnapshot))]
[JsonSerializable(typeof(OnlineIdentityRecord))]
public partial class GameApplicationJsonContext : JsonSerializerContext
{
    public static GameApplicationJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());
}
