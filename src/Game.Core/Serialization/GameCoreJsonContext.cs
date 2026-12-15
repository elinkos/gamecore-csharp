using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Core.Abilities;
using Game.Core.Localization;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Runtime;
using Game.Core.Simulation;
using Game.Core.StatusEffects;

namespace Game.Core.Serialization;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(GameConfig))]
[JsonSerializable(typeof(ContentPackageIdentity))]
[JsonSerializable(typeof(GameExtensionStateRecord))]
[JsonSerializable(typeof(SaveGame))]
[JsonSerializable(typeof(GameProfileRecord))]
[JsonSerializable(typeof(GameProfile))]
[JsonSerializable(typeof(FixedStepSnapshot))]
[JsonSerializable(typeof(StatusEffectSnapshot))]
[JsonSerializable(typeof(LocalizationSnapshot))]
[JsonSerializable(typeof(AbilitySystemSnapshot))]
[JsonSerializable(typeof(ModularSaveEnvelope))]
[JsonSerializable(typeof(ModularSectionPayload))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, ModularSectionPayload>))]
public partial class GameCoreJsonContext : JsonSerializerContext
{
    public static GameCoreJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());
}
