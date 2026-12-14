using Game.Core.Cultivation;
using Game.Core.Crafting;
using Game.Core.Activity;
using Game.Core.Artifact;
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
using Game.Core.Story;
using Game.Core.Worldview;
using Game.Core.WorldBoss;

namespace Game.Content.Loading;

public class ContentPackage
{
    public List<BattleDefinition> Battles { get; set; } = [];
    public List<BattleAiProfileDefinition> BattleAiProfiles { get; set; } = [];
    public List<BattleEncounterDefinition> BattleEncounters { get; set; } = [];
    public List<CharacterDefinition> Characters { get; set; } = [];
    public List<ExternalSkillDefinition> ExternalSkills { get; set; } = [];
    public List<GameTipDefinition> GameTips { get; set; } = [];
    public List<GrowTemplateDefinition> GrowTemplates { get; set; } = [];
    public List<InternalSkillDefinition> InternalSkills { get; set; } = [];
    public List<LegendSkillDefinition> LegendSkills { get; set; } = [];
    public List<MapDefinition> Maps { get; set; } = [];
    public List<MudRoomDefinition> MudRooms { get; set; } = [];
    public List<WorldNpcBattleDefinition> WorldNpcBattles { get; set; } = [];
    public List<WorldNpcEncounterRuleDefinition> WorldNpcEncounterRules { get; set; } = [];
    public List<WorldZoneDefinition> WorldZones { get; set; } = [];
    public List<WorldNpcDefinition> WorldNpcs { get; set; } = [];
    public List<WorldTriggerDefinition> WorldTriggers { get; set; } = [];
    public List<EventDefinition> WorldEvents { get; set; } = [];
    public List<ResourceDefinition> Resources { get; set; } = [];
    public List<SectDefinition> Sects { get; set; } = [];
    public List<ShopDefinition> Shops { get; set; } = [];
    public List<SpecialSkillDefinition> SpecialSkills { get; set; } = [];
    public Dictionary<string, StoryDsl.StoryProgram> StoryPrograms { get; set; } = new(StringComparer.Ordinal);
    public List<StoryBeatDefinition> StoryBeats { get; set; } = [];
    public List<EndingDefinition> Endings { get; set; } = [];
    public List<ItemDefinition> Items { get; set; } = [];
    public List<EquipmentRandomAffixTableDefinition> EquipmentRandomAffixTables { get; set; } = [];
    public List<EventEffectProfileDefinition> EventEffectProfiles { get; set; } = [];
    public List<BuffDefinition> Buffs { get; set; } = [];
    public List<TalentDefinition> Talents { get; set; } = [];
    public List<LifeOriginTalentDefinition> LifeOriginTalents { get; set; } = [];
    public List<TowerDefinition> Towers { get; set; } = [];
    public List<CultivationPathDefinition> CultivationPaths { get; set; } = [];
    public List<CultivationRealmDefinition> CultivationRealms { get; set; } = [];
    public List<AlchemyRecipeDefinition> AlchemyRecipes { get; set; } = [];
    public List<ActivityDefinition> Activities { get; set; } = [];
    public List<ArtifactDefinition> Artifacts { get; set; } = [];
    public List<MountDefinition> Mounts { get; set; } = [];
    public List<CompanionTemplate> Companions { get; set; } = [];
    public List<WorldBossDefinition> WorldBosses { get; set; } = [];
    public List<QuestDefinition> Quests { get; set; } = [];
    public List<FormationDefinition> Formations { get; set; } = [];
    public List<DungeonDefinition> Dungeons { get; set; } = [];
    public WorldviewCatalogDefinition? WorldviewCatalog { get; set; }

    /// <summary>包内可选身份声明（content-package.json）；null 表示声明缺失（兼容既有内容目录）。</summary>
    public ContentPackageIdentity? Identity { get; set; }

    /// <summary>来源诊断：本次装载实际读取的内容来源（相对路径 + 类别）。</summary>
    public IReadOnlyList<ContentSourceRecord> LoadedSources { get; set; } = [];
}
