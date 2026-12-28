using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Foundation.Abilities;
using Game.Foundation.Localization;
using Game.Foundation.Persistence;
using Game.Foundation.Runtime;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;


namespace Game.Foundation.Serialization;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GameExtensionStateRecord))]
[JsonSerializable(typeof(FixedStepSnapshot))]
[JsonSerializable(typeof(StatusEffectSnapshot))]
[JsonSerializable(typeof(LocalizationSnapshot))]
[JsonSerializable(typeof(AbilitySystemSnapshot))]
[JsonSerializable(typeof(ModularSaveEnvelope))]
[JsonSerializable(typeof(ModularSectionPayload))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, ModularSectionPayload>))]
public partial class FoundationJsonContext : JsonSerializerContext
{
    public static FoundationJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());

    public static FoundationJsonContext PortableIndented { get; } = new(
        new JsonSerializerOptions(GameJson.CreateOptionsWithoutResolver()) { WriteIndented = true });
}
