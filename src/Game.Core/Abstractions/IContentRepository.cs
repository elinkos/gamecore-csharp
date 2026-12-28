using System.Diagnostics.CodeAnalysis;
using Game.Core.Artifact;
using Game.Core.Crafting;
using Game.Core.Activity;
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
using Game.Core.WorldBoss;

namespace Game.Foundation.Abstractions;

public interface IContentRepository :
    IBattleContent, IStoryContent, IWorldContent, IItemContent, IShopContent, IProgressionContent
{
    OrderedDictionary<string, SectDefinition> Sects { get; }

    CharacterDefinition GetCharacter(string id);
    bool TryGetCharacter(string id, [NotNullWhen(true)] out CharacterDefinition? definition);
    IReadOnlyCollection<CharacterDefinition> GetCharacters();
    ExternalSkillDefinition GetExternalSkill(string id);
    IReadOnlyCollection<ExternalSkillDefinition> GetExternalSkills();
    GameTipDefinition GetGameTip(string id);
    bool TryGetGameTip(string id, [NotNullWhen(true)] out GameTipDefinition? definition);
    GrowTemplateDefinition GetGrowTemplate(string id);
    bool TryGetGrowTemplate(string id, [NotNullWhen(true)] out GrowTemplateDefinition? definition);
    InternalSkillDefinition GetInternalSkill(string id);
    IReadOnlyCollection<InternalSkillDefinition> GetInternalSkills();
    EventDefinition GetWorldEvent(string id);
    bool TryGetWorldEvent(string id, [NotNullWhen(true)] out EventDefinition? definition);
    IReadOnlyCollection<EventDefinition> GetWorldEvents();
    ResourceDefinition GetResource(string id);
    bool TryGetResource(string id, [NotNullWhen(true)] out ResourceDefinition? definition);
    SectDefinition GetSect(string id);
    bool TryGetSect(string id, [NotNullWhen(true)] out SectDefinition? definition);
    SpecialSkillDefinition GetSpecialSkill(string id);
    bool TryGetSpecialSkill(string id, [NotNullWhen(true)] out SpecialSkillDefinition? definition);
    EndingDefinition GetEnding(string id);
    bool TryGetEnding(string id, [NotNullWhen(true)] out EndingDefinition? definition);
    IReadOnlyCollection<EndingDefinition> GetEndings();
    EventEffectProfileDefinition GetEventEffectProfile(string id);
    bool TryGetEventEffectProfile(string id, [NotNullWhen(true)] out EventEffectProfileDefinition? definition);
    BuffDefinition GetBuff(string id);
    bool TryGetBuff(string id, [NotNullWhen(true)] out BuffDefinition? definition);
    TalentDefinition GetTalent(string id);
    bool TryGetTalent(string id, [NotNullWhen(true)] out TalentDefinition? definition);
    IReadOnlyList<EquipmentRandomAffixTableDefinition> GetEquipmentRandomAffixTables();
    IReadOnlyList<LegendSkillDefinition> GetLegendSkills();
    IReadOnlyList<ResourceDefinition> GetResourcesByGroup(string group);
    TowerDefinition GetTower(string id);
    bool TryGetTower(string id, [NotNullWhen(true)] out TowerDefinition? definition);
    IReadOnlyCollection<TowerDefinition> GetTowers();
    AlchemyRecipeDefinition GetAlchemyRecipe(string id);
    bool TryGetAlchemyRecipe(string id, [NotNullWhen(true)] out AlchemyRecipeDefinition? definition);
    IReadOnlyCollection<AlchemyRecipeDefinition> GetAlchemyRecipes();
    IReadOnlyCollection<ActivityDefinition> GetActivities();
    ArtifactDefinition GetArtifact(string id);
    bool TryGetArtifact(string id, [NotNullWhen(true)] out ArtifactDefinition? definition);
    IReadOnlyCollection<ArtifactDefinition> GetArtifacts();
    MountDefinition GetMount(string id);
    bool TryGetMount(string id, [NotNullWhen(true)] out MountDefinition? definition);
    IReadOnlyCollection<MountDefinition> GetMounts();
    CompanionTemplate GetCompanion(string id);
    bool TryGetCompanion(string id, [NotNullWhen(true)] out CompanionTemplate? definition);
    IReadOnlyCollection<CompanionTemplate> GetCompanions();
    WorldBossDefinition GetWorldBoss(string id);
    bool TryGetWorldBoss(string id, [NotNullWhen(true)] out WorldBossDefinition? definition);
    IReadOnlyCollection<WorldBossDefinition> GetWorldBosses();
    QuestDefinition GetQuest(string id);
    bool TryGetQuest(string id, [NotNullWhen(true)] out QuestDefinition? definition);
    IReadOnlyCollection<QuestDefinition> GetQuests();
    FormationDefinition GetFormation(string id);
    bool TryGetFormation(string id, [NotNullWhen(true)] out FormationDefinition? definition);
    IReadOnlyCollection<FormationDefinition> GetFormations();
    DungeonDefinition GetDungeon(string id);
    bool TryGetDungeon(string id, [NotNullWhen(true)] out DungeonDefinition? definition);
    IReadOnlyCollection<DungeonDefinition> GetDungeons();
}
