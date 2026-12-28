using System.Diagnostics.CodeAnalysis;
using Game.Foundation.Abstractions;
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
using Game.Core.Quest;
using Game.Core.Roster;
using Game.Core.Story;
using Game.Core.Worldview;
using Game.Core.WorldBoss;

namespace Game.Content.Loading;

public sealed class InMemoryContentRepository : IContentRepository, IHasCultivationRepository, IHasWorldviewRepository
{
    /// <summary>修炼数据仓储（伴生对象，非 IContentRepository 的一部分）。</summary>
    public InMemoryCultivationRepository? CultivationRepository { get; set; }
    ICultivationRepository? IHasCultivationRepository.CultivationRepository => CultivationRepository;

    public InMemoryWorldviewRepository? WorldviewRepository { get; set; }
    IWorldviewRepository? IHasWorldviewRepository.WorldviewRepository => WorldviewRepository;

	public required Dictionary<string, BattleDefinition> Battles { get; init; }
	public required Dictionary<string, BattleAiProfileDefinition> BattleAiProfiles { get; init; }
	public required Dictionary<string, BattleEncounterDefinition> BattleEncounters { get; init; }
	public required Dictionary<string, CharacterDefinition> Characters { get; init; }
	public required Dictionary<string, ExternalSkillDefinition> ExternalSkills { get; init; }
	public required Dictionary<string, GameTipDefinition> GameTips { get; init; }
	public required Dictionary<string, GrowTemplateDefinition> GrowTemplates { get; init; }
	public required Dictionary<string, InternalSkillDefinition> InternalSkills { get; init; }
	public required Dictionary<string, MapDefinition> Maps { get; init; }
	public required Dictionary<string, MudRoomDefinition> MudRooms { get; init; }
	public required Dictionary<string, WorldNpcBattleDefinition> WorldNpcBattles { get; init; }
	public required List<WorldNpcEncounterRuleDefinition> WorldNpcEncounterRules { get; init; }
	public required Dictionary<string, WorldZoneDefinition> WorldZones { get; init; }
	public required Dictionary<string, WorldNpcDefinition> WorldNpcs { get; init; }
	public required List<WorldTriggerDefinition> WorldTriggers { get; init; }
	public required Dictionary<string, EventDefinition> WorldEvents { get; init; }
	public required Dictionary<string, ResourceDefinition> Resources { get; init; }
	public required OrderedDictionary<string, SectDefinition> Sects { get; init; }
	public required Dictionary<string, ShopDefinition> Shops { get; init; }
	public required Dictionary<string, SpecialSkillDefinition> SpecialSkills { get; init; }
	public required Dictionary<string, StorySegmentEntry> StorySegments { get; init; }
	public required Dictionary<string, StoryDsl.StoryProgram> StoryPrograms { get; init; }
	public required Dictionary<string, StoryBeatDefinition> StoryBeats { get; init; }
	public required Dictionary<string, EndingDefinition> Endings { get; init; }
	public required Dictionary<string, ItemDefinition> Items { get; init; }
	public required List<EquipmentRandomAffixTableDefinition> EquipmentRandomAffixTables { get; init; }
	public required Dictionary<string, EventEffectProfileDefinition> EventEffectProfiles { get; init; }
	public required Dictionary<string, BuffDefinition> Buffs { get; init; }
	public required Dictionary<string, TalentDefinition> Talents { get; init; }
	public required Dictionary<string, LifeOriginTalentDefinition> LifeOriginTalents { get; init; }
	public required Dictionary<string, EquipmentDefinition> Equipments { get; init; }
	public required List<LegendSkillDefinition> LegendSkills { get; init; }
	public required Dictionary<string, TowerDefinition> Towers { get; init; }
	public required Dictionary<string, AlchemyRecipeDefinition> AlchemyRecipes { get; init; }
	public required Dictionary<string, ActivityDefinition> Activities { get; init; }
	public required Dictionary<string, ArtifactDefinition> Artifacts { get; init; }
	public required Dictionary<string, MountDefinition> Mounts { get; init; }
	public required Dictionary<string, CompanionTemplate> Companions { get; init; }
	public required Dictionary<string, WorldBossDefinition> WorldBosses { get; init; }
	public required Dictionary<string, QuestDefinition> Quests { get; init; }
	public required Dictionary<string, FormationDefinition> Formations { get; init; }
	public required Dictionary<string, DungeonDefinition> Dungeons { get; init; }

	public BattleAiProfileDefinition GetBattleAiProfile(string id) => BattleAiProfiles[id];
	public bool TryGetBattleAiProfile(string id, [NotNullWhen(true)] out BattleAiProfileDefinition? definition) =>
		BattleAiProfiles.TryGetValue(id, out definition);
	public IReadOnlyCollection<BattleAiProfileDefinition> GetBattleAiProfiles() => BattleAiProfiles.Values;

	public BattleDefinition GetBattle(string id) => Battles[id];
	public bool TryGetBattle(string id, [NotNullWhen(true)] out BattleDefinition? definition) =>
		Battles.TryGetValue(id, out definition);
	public IReadOnlyCollection<BattleDefinition> GetBattles() => Battles.Values;
	public BattleEncounterDefinition GetBattleEncounter(string id) => BattleEncounters[id];
	public bool TryGetBattleEncounter(string id, [NotNullWhen(true)] out BattleEncounterDefinition? definition) =>
		BattleEncounters.TryGetValue(id, out definition);
	public IReadOnlyCollection<BattleEncounterDefinition> GetBattleEncounters() => BattleEncounters.Values;

	public CharacterDefinition GetCharacter(string id) => Characters[id];
	public bool TryGetCharacter(string id, [NotNullWhen(true)] out CharacterDefinition? definition) =>
		Characters.TryGetValue(id, out definition);
	public IReadOnlyCollection<CharacterDefinition> GetCharacters() => Characters.Values;
	public IReadOnlyCollection<ItemDefinition> GetItems() => Items.Values;

	public ExternalSkillDefinition GetExternalSkill(string id) => ExternalSkills[id];
	public bool TryGetExternalSkill(string id, [NotNullWhen(true)] out ExternalSkillDefinition? definition) =>
		ExternalSkills.TryGetValue(id, out definition);
	public IReadOnlyCollection<ExternalSkillDefinition> GetExternalSkills() => ExternalSkills.Values;

	public GameTipDefinition GetGameTip(string id) => GameTips[id];
	public bool TryGetGameTip(string id, [NotNullWhen(true)] out GameTipDefinition? definition) =>
		GameTips.TryGetValue(id, out definition);

	public GrowTemplateDefinition GetGrowTemplate(string id) => GrowTemplates[id];
	public bool TryGetGrowTemplate(string id, [NotNullWhen(true)] out GrowTemplateDefinition? definition) =>
		GrowTemplates.TryGetValue(id, out definition);

	public InternalSkillDefinition GetInternalSkill(string id) => InternalSkills[id];
	public bool TryGetInternalSkill(string id, [NotNullWhen(true)] out InternalSkillDefinition? definition) =>
		InternalSkills.TryGetValue(id, out definition);
	public IReadOnlyCollection<InternalSkillDefinition> GetInternalSkills() => InternalSkills.Values;

	public MapDefinition GetMap(string id) => Maps[id];
	public bool TryGetMap(string id, [NotNullWhen(true)] out MapDefinition? definition) =>
		Maps.TryGetValue(id, out definition);
	public IReadOnlyCollection<MapDefinition> GetMaps() => Maps.Values;

	public MudRoomDefinition GetMudRoom(string id) => MudRooms[id];
	public bool TryGetMudRoom(string id, [NotNullWhen(true)] out MudRoomDefinition? definition) =>
		MudRooms.TryGetValue(id, out definition);
	public IReadOnlyCollection<MudRoomDefinition> GetMudRooms() => MudRooms.Values;

	public WorldNpcBattleDefinition GetWorldNpcBattle(string npcId) => WorldNpcBattles[npcId];
	public bool TryGetWorldNpcBattle(string npcId, [NotNullWhen(true)] out WorldNpcBattleDefinition? definition) =>
		WorldNpcBattles.TryGetValue(npcId, out definition);
	public IReadOnlyCollection<WorldNpcBattleDefinition> GetWorldNpcBattles() => WorldNpcBattles.Values;
	public IReadOnlyList<WorldNpcEncounterRuleDefinition> GetWorldNpcEncounterRules() => WorldNpcEncounterRules;

	public WorldZoneDefinition GetWorldZone(string id) => WorldZones[id];
	public bool TryGetWorldZone(string id, [NotNullWhen(true)] out WorldZoneDefinition? definition) =>
		WorldZones.TryGetValue(id, out definition);
	public IReadOnlyCollection<WorldZoneDefinition> GetWorldZones() => WorldZones.Values;

	public WorldNpcDefinition GetWorldNpc(string id) => WorldNpcs[id];
	public bool TryGetWorldNpc(string id, [NotNullWhen(true)] out WorldNpcDefinition? definition) =>
		WorldNpcs.TryGetValue(id, out definition);
	public IReadOnlyCollection<WorldNpcDefinition> GetWorldNpcs() => WorldNpcs.Values;
	public IReadOnlyCollection<WorldNpcDefinition> GetWorldNpcsByZone(string zoneId) =>
		WorldNpcs.Values
			.Where(npc => string.Equals(npc.ZoneId, zoneId, StringComparison.Ordinal))
			.ToArray();

	public IReadOnlyList<WorldTriggerDefinition> GetWorldTriggers() => WorldTriggers;

	public EventDefinition GetWorldEvent(string id) => WorldEvents[id];
	public bool TryGetWorldEvent(string id, [NotNullWhen(true)] out EventDefinition? definition) =>
		WorldEvents.TryGetValue(id, out definition);
	public IReadOnlyCollection<EventDefinition> GetWorldEvents() => WorldEvents.Values;

	public ResourceDefinition GetResource(string id) => Resources[id];
	public bool TryGetResource(string id, [NotNullWhen(true)] out ResourceDefinition? definition) =>
		Resources.TryGetValue(id, out definition);

	public SectDefinition GetSect(string id) => Sects[id];
	public bool TryGetSect(string id, [NotNullWhen(true)] out SectDefinition? definition) =>
		Sects.TryGetValue(id, out definition);

	public ShopDefinition GetShop(string id) => Shops[id];
	public bool TryGetShop(string id, [NotNullWhen(true)] out ShopDefinition? definition) =>
		Shops.TryGetValue(id, out definition);
	public IReadOnlyCollection<ShopDefinition> GetShops() => Shops.Values;

	public SpecialSkillDefinition GetSpecialSkill(string id) => SpecialSkills[id];
	public bool TryGetSpecialSkill(string id, [NotNullWhen(true)] out SpecialSkillDefinition? definition) =>
		SpecialSkills.TryGetValue(id, out definition);

	public StoryDsl.StoryProgram GetStoryProgram(string id) => StoryPrograms[id];
	public bool TryGetStoryProgram(string id, [NotNullWhen(true)] out StoryDsl.StoryProgram? program) =>
		StoryPrograms.TryGetValue(id, out program);
	public IReadOnlyCollection<StoryDsl.StoryProgram> GetStoryPrograms() => StoryPrograms.Values;

	public StorySegmentEntry GetStorySegment(string id) => StorySegments[id];
	public bool TryGetStorySegment(string id, [NotNullWhen(true)] out StorySegmentEntry? entry) =>
		StorySegments.TryGetValue(id, out entry);
	public IReadOnlyCollection<StorySegmentEntry> GetStorySegments() => StorySegments.Values;


	public StoryBeatDefinition GetStoryBeat(string id) => StoryBeats[id];
	public bool TryGetStoryBeat(string id, [NotNullWhen(true)] out StoryBeatDefinition? definition) =>
		StoryBeats.TryGetValue(id, out definition);
	public IReadOnlyCollection<StoryBeatDefinition> GetStoryBeats() => StoryBeats.Values;

	public EndingDefinition GetEnding(string id) => Endings[id];
	public bool TryGetEnding(string id, [NotNullWhen(true)] out EndingDefinition? definition) =>
		Endings.TryGetValue(id, out definition);
	public IReadOnlyCollection<EndingDefinition> GetEndings() => Endings.Values;

	public ItemDefinition GetItem(string id) => Items[id];
	public bool TryGetItem(string id, [NotNullWhen(true)] out ItemDefinition? definition) =>
		Items.TryGetValue(id, out definition);

	public EventEffectProfileDefinition GetEventEffectProfile(string id) => EventEffectProfiles[id];
	public bool TryGetEventEffectProfile(string id, [NotNullWhen(true)] out EventEffectProfileDefinition? definition) =>
		EventEffectProfiles.TryGetValue(id, out definition);

	public BuffDefinition GetBuff(string id) => Buffs[id];
	public bool TryGetBuff(string id, [NotNullWhen(true)] out BuffDefinition? definition) =>
		Buffs.TryGetValue(id, out definition);

	public TalentDefinition GetTalent(string id) => Talents[id];
	public bool TryGetTalent(string id, [NotNullWhen(true)] out TalentDefinition? definition) =>
		Talents.TryGetValue(id, out definition);

	public LifeOriginTalentDefinition GetLifeOriginTalent(string id) => LifeOriginTalents[id];
	public bool TryGetLifeOriginTalent(string id, [NotNullWhen(true)] out LifeOriginTalentDefinition? definition) =>
		LifeOriginTalents.TryGetValue(id, out definition);
	public IReadOnlyCollection<LifeOriginTalentDefinition> GetLifeOriginTalents() => LifeOriginTalents.Values;

	public EquipmentDefinition GetEquipment(string id) => Equipments[id];
	public bool TryGetEquipment(string id, [NotNullWhen(true)] out EquipmentDefinition? definition) =>
		Equipments.TryGetValue(id, out definition);
	public IReadOnlyList<EquipmentRandomAffixTableDefinition> GetEquipmentRandomAffixTables() => EquipmentRandomAffixTables;

	public IReadOnlyList<LegendSkillDefinition> GetLegendSkills() => LegendSkills;
	public IReadOnlyList<ResourceDefinition> GetResourcesByGroup(string group)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(group);

		return Resources.Values
			.Where(resource => string.Equals(resource.Group, group, StringComparison.Ordinal))
			.ToList();
	}

	public TowerDefinition GetTower(string id) => Towers[id];
	public bool TryGetTower(string id, [NotNullWhen(true)] out TowerDefinition? definition) =>
		Towers.TryGetValue(id, out definition);
	public IReadOnlyCollection<TowerDefinition> GetTowers() => Towers.Values;

	public AlchemyRecipeDefinition GetAlchemyRecipe(string id) => AlchemyRecipes[id];
	public bool TryGetAlchemyRecipe(string id, [NotNullWhen(true)] out AlchemyRecipeDefinition? definition) =>
		AlchemyRecipes.TryGetValue(id, out definition);
	public IReadOnlyCollection<AlchemyRecipeDefinition> GetAlchemyRecipes() => AlchemyRecipes.Values;

	public IReadOnlyCollection<ActivityDefinition> GetActivities() => Activities.Values;
	public ArtifactDefinition GetArtifact(string id) => Artifacts[id];
	public bool TryGetArtifact(string id, [NotNullWhen(true)] out ArtifactDefinition? definition) =>
		Artifacts.TryGetValue(id, out definition);
	public IReadOnlyCollection<ArtifactDefinition> GetArtifacts() => Artifacts.Values;

	public MountDefinition GetMount(string id) => Mounts[id];
	public bool TryGetMount(string id, [NotNullWhen(true)] out MountDefinition? definition) =>
		Mounts.TryGetValue(id, out definition);
	public IReadOnlyCollection<MountDefinition> GetMounts() => Mounts.Values;
	public CompanionTemplate GetCompanion(string id) => Companions[id];
	public bool TryGetCompanion(string id, [NotNullWhen(true)] out CompanionTemplate? definition) =>
		Companions.TryGetValue(id, out definition);
	public IReadOnlyCollection<CompanionTemplate> GetCompanions() => Companions.Values;
	public WorldBossDefinition GetWorldBoss(string id) => WorldBosses[id];
	public bool TryGetWorldBoss(string id, [NotNullWhen(true)] out WorldBossDefinition? definition) =>
		WorldBosses.TryGetValue(id, out definition);
	public IReadOnlyCollection<WorldBossDefinition> GetWorldBosses() => WorldBosses.Values;

	public QuestDefinition GetQuest(string id) => Quests[id];
	public bool TryGetQuest(string id, [NotNullWhen(true)] out QuestDefinition? definition) =>
		Quests.TryGetValue(id, out definition);
	public IReadOnlyCollection<QuestDefinition> GetQuests() => Quests.Values;

	public FormationDefinition GetFormation(string id) => Formations[id];
	public bool TryGetFormation(string id, [NotNullWhen(true)] out FormationDefinition? definition) =>
		Formations.TryGetValue(id, out definition);
	public IReadOnlyCollection<FormationDefinition> GetFormations() => Formations.Values;

	public DungeonDefinition GetDungeon(string id) => Dungeons[id];
	public bool TryGetDungeon(string id, [NotNullWhen(true)] out DungeonDefinition? definition) =>
		Dungeons.TryGetValue(id, out definition);
	public IReadOnlyCollection<DungeonDefinition> GetDungeons() => Dungeons.Values;
}
