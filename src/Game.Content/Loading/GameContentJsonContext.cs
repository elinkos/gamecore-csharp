using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Game.Content.Games;
using Game.Foundation.Abstractions;
using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Crafting;
using Game.Core.Cultivation;
using Game.Core.Duel;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Dungeon;
using Game.Core.Ending;
using Game.Core.Event;
using Game.Core.Formation;
using Game.Core.Mount;
using Game.Core.Persistence;
using Game.Core.Quest;
using Game.Core.Roster;
using Game.Core.Serialization;
using Game.Core.Story;
using Game.Core.WorldBoss;
using Game.Core.Worldview;

using Game.Foundation.Serialization;

namespace Game.Content.Loading;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ContentPackage))]
[JsonSerializable(typeof(CardDuelContentPackage))]
[JsonSerializable(typeof(CardDuelDeckDefinition))]
[JsonSerializable(typeof(List<CardDuelDeckDefinition>))]
[JsonSerializable(typeof(ContentPackageIdentity))]
[JsonSerializable(typeof(WorldviewCatalogDefinition))]
[JsonSerializable(typeof(BattleDefinition))]
[JsonSerializable(typeof(List<BattleDefinition>))]
[JsonSerializable(typeof(BattleAiProfileDefinition))]
[JsonSerializable(typeof(List<BattleAiProfileDefinition>))]
[JsonSerializable(typeof(BattleEncounterDefinition))]
[JsonSerializable(typeof(List<BattleEncounterDefinition>))]
[JsonSerializable(typeof(CharacterDefinition))]
[JsonSerializable(typeof(List<CharacterDefinition>))]
[JsonSerializable(typeof(ExternalSkillDefinition))]
[JsonSerializable(typeof(List<ExternalSkillDefinition>))]
[JsonSerializable(typeof(GameTipDefinition))]
[JsonSerializable(typeof(List<GameTipDefinition>))]
[JsonSerializable(typeof(GrowTemplateDefinition))]
[JsonSerializable(typeof(List<GrowTemplateDefinition>))]
[JsonSerializable(typeof(InternalSkillDefinition))]
[JsonSerializable(typeof(List<InternalSkillDefinition>))]
[JsonSerializable(typeof(LegendSkillDefinition))]
[JsonSerializable(typeof(List<LegendSkillDefinition>))]
[JsonSerializable(typeof(MapDefinition))]
[JsonSerializable(typeof(List<MapDefinition>))]
[JsonSerializable(typeof(MudRoomDefinition))]
[JsonSerializable(typeof(List<MudRoomDefinition>))]
[JsonSerializable(typeof(WorldNpcBattleDefinition))]
[JsonSerializable(typeof(List<WorldNpcBattleDefinition>))]
[JsonSerializable(typeof(WorldNpcEncounterRuleDefinition))]
[JsonSerializable(typeof(List<WorldNpcEncounterRuleDefinition>))]
[JsonSerializable(typeof(WorldZoneDefinition))]
[JsonSerializable(typeof(List<WorldZoneDefinition>))]
[JsonSerializable(typeof(WorldNpcDefinition))]
[JsonSerializable(typeof(List<WorldNpcDefinition>))]
[JsonSerializable(typeof(WorldTriggerDefinition))]
[JsonSerializable(typeof(List<WorldTriggerDefinition>))]
[JsonSerializable(typeof(EventDefinition))]
[JsonSerializable(typeof(List<EventDefinition>))]
[JsonSerializable(typeof(ResourceDefinition))]
[JsonSerializable(typeof(List<ResourceDefinition>))]
[JsonSerializable(typeof(SectDefinition))]
[JsonSerializable(typeof(List<SectDefinition>))]
[JsonSerializable(typeof(ShopDefinition))]
[JsonSerializable(typeof(List<ShopDefinition>))]
[JsonSerializable(typeof(SpecialSkillDefinition))]
[JsonSerializable(typeof(List<SpecialSkillDefinition>))]
[JsonSerializable(typeof(StoryBeatDefinition))]
[JsonSerializable(typeof(List<StoryBeatDefinition>))]
[JsonSerializable(typeof(EndingDefinition))]
[JsonSerializable(typeof(List<EndingDefinition>))]
[JsonSerializable(typeof(ItemDefinition))]
[JsonSerializable(typeof(List<ItemDefinition>))]
[JsonSerializable(typeof(EquipmentRandomAffixTableDefinition))]
[JsonSerializable(typeof(List<EquipmentRandomAffixTableDefinition>))]
[JsonSerializable(typeof(EventEffectProfileDefinition))]
[JsonSerializable(typeof(List<EventEffectProfileDefinition>))]
[JsonSerializable(typeof(BuffDefinition))]
[JsonSerializable(typeof(List<BuffDefinition>))]
[JsonSerializable(typeof(TalentDefinition))]
[JsonSerializable(typeof(List<TalentDefinition>))]
[JsonSerializable(typeof(LifeOriginTalentDefinition))]
[JsonSerializable(typeof(List<LifeOriginTalentDefinition>))]
[JsonSerializable(typeof(TowerDefinition))]
[JsonSerializable(typeof(List<TowerDefinition>))]
[JsonSerializable(typeof(CultivationPathDefinition))]
[JsonSerializable(typeof(List<CultivationPathDefinition>))]
[JsonSerializable(typeof(CultivationRealmDefinition))]
[JsonSerializable(typeof(List<CultivationRealmDefinition>))]
[JsonSerializable(typeof(AlchemyRecipeDefinition))]
[JsonSerializable(typeof(List<AlchemyRecipeDefinition>))]
[JsonSerializable(typeof(ActivityDefinition))]
[JsonSerializable(typeof(List<ActivityDefinition>))]
[JsonSerializable(typeof(ArtifactDefinition))]
[JsonSerializable(typeof(List<ArtifactDefinition>))]
[JsonSerializable(typeof(MountDefinition))]
[JsonSerializable(typeof(List<MountDefinition>))]
[JsonSerializable(typeof(CompanionTemplate))]
[JsonSerializable(typeof(List<CompanionTemplate>))]
[JsonSerializable(typeof(WorldBossDefinition))]
[JsonSerializable(typeof(List<WorldBossDefinition>))]
[JsonSerializable(typeof(QuestDefinition))]
[JsonSerializable(typeof(List<QuestDefinition>))]
[JsonSerializable(typeof(FormationDefinition))]
[JsonSerializable(typeof(List<FormationDefinition>))]
[JsonSerializable(typeof(DungeonDefinition))]
[JsonSerializable(typeof(List<DungeonDefinition>))]
public partial class GameContentJsonContext : JsonSerializerContext
{
    public static GameContentJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());

    internal static JsonTypeInfo<T>? TryGetTypeInfo<T>() =>
        PortableDefault.GetTypeInfo(typeof(T)) as JsonTypeInfo<T>;
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoryContentDocumentLoader.StoryContentMetadata))]
[JsonSerializable(typeof(WorldDataJsonLoader.WorldZoneJson))]
[JsonSerializable(typeof(List<WorldDataJsonLoader.WorldZoneJson>))]
[JsonSerializable(typeof(WorldDataJsonLoader.WorldNpcJson))]
[JsonSerializable(typeof(List<WorldDataJsonLoader.WorldNpcJson>))]
[JsonSerializable(typeof(WorldEventJsonLoader.WorldEventPackageJson))]
internal partial class GameContentInternalJsonContext : JsonSerializerContext
{
    public static GameContentInternalJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());
}
