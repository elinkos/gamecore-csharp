using Game.Core.Affix;
using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Crafting;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Dungeon;
using Game.Core.Ending;
using Game.Core.Formation;
using Game.Core.Mount;
using Game.Core.Model;
using Game.Core.Quest;
using Game.Core.Roster;
using Game.Core.Story;
using Game.Core.Worldview;
using Game.Core.WorldBoss;

namespace Game.Content.Loading;

public sealed partial class JsonContentLoader
{
    private const int UnlimitedWuxueStatValue = 9999;

    private static InMemoryContentRepository BuildRepository(ContentPackage package)
    {
        NormalizeCharacterStats(package.Characters);
        var battles = IndexById(package.Battles, static d => d.Id, "Battle");
        var battleAiProfiles = BuildBattleAiProfiles(package.BattleAiProfiles);

        var repository = new InMemoryContentRepository
        {
            Battles = battles,
            BattleAiProfiles = battleAiProfiles,
            BattleEncounters = BuildBattleEncounters(package.BattleEncounters, battles),
            Characters = IndexById(package.Characters, static d => d.Id, "Character"),
            ExternalSkills = IndexById(package.ExternalSkills, static d => d.Id, "ExternalSkill"),
            GameTips = IndexById(package.GameTips, static d => d.Id, "GameTip"),
            GrowTemplates = IndexById(package.GrowTemplates, static d => d.Id, "GrowTemplate"),
            InternalSkills = IndexById(package.InternalSkills, static d => d.Id, "InternalSkill"),
            LegendSkills = package.LegendSkills.ToList(),
            Maps = IndexById(package.Maps, static d => d.Id, "Map"),
            MudRooms = IndexById(package.MudRooms, static d => d.Id, "MudRoom"),
            WorldNpcBattles = IndexWorldNpcBattles(package.WorldNpcBattles),
            WorldNpcEncounterRules = package.WorldNpcEncounterRules.ToList(),
            WorldZones = IndexById(package.WorldZones, static d => d.Id, "WorldZone"),
            WorldNpcs = IndexById(package.WorldNpcs, static d => d.Id, "WorldNpc"),
            WorldTriggers = package.WorldTriggers.ToList(),
            WorldEvents = IndexById(package.WorldEvents, static d => d.Id, "WorldEvent"),
            Resources = IndexById(package.Resources, static d => d.Id, "Resource"),
            Sects = IndexOrderedById(package.Sects, static d => d.Id, "Sect"),
            Shops = IndexById(package.Shops, static d => d.Id, "Shop"),
            SpecialSkills = IndexById(package.SpecialSkills, static d => d.Id, "SpecialSkill"),
            StoryPrograms = new Dictionary<string, StoryDsl.StoryProgram>(package.StoryPrograms, StringComparer.Ordinal),
            StorySegments = BuildStorySegments(package.StoryPrograms),
            StoryBeats = IndexById(package.StoryBeats, static d => d.Id, "StoryBeat"),
            Endings = IndexById(package.Endings, static d => d.Id, "Ending"),
            Items = BuildItems(package),
            EquipmentRandomAffixTables = package.EquipmentRandomAffixTables.ToList(),
            EventEffectProfiles = IndexById(package.EventEffectProfiles, static d => d.Id, "EventEffectProfile"),
            Buffs = IndexById(package.Buffs, static d => d.Id, "Buff"),
            Talents = IndexById(package.Talents, static d => d.Id, "Talent"),
            LifeOriginTalents = IndexById(package.LifeOriginTalents, static d => d.Id, "LifeOriginTalent"),
            Equipments = IndexById(package.Items.OfType<EquipmentDefinition>(), static d => d.Id, "Equipment"),
            Towers = IndexById(package.Towers, static d => d.Id, "Tower"),
            AlchemyRecipes = IndexById(package.AlchemyRecipes, static d => d.Id, "AlchemyRecipe"),
            Activities = IndexById(package.Activities, static d => d.Id, "Activity"),
            Artifacts = IndexById(package.Artifacts, static d => d.Id, "Artifact"),
            Mounts = IndexById(package.Mounts, static d => d.Id, "Mount"),
            Companions = IndexById(package.Companions, static d => d.Id, "Companion"),
            WorldBosses = IndexById(package.WorldBosses, static d => d.Id, "WorldBoss"),
            Quests = IndexById(package.Quests, static d => d.Id, "Quest"),
            Formations = IndexById(package.Formations, static d => d.Id, "Formation"),
            Dungeons = IndexById(package.Dungeons, static d => d.Id, "Dungeon"),
        };

        ResolveAffixes(repository);
        ResolveBattleEffects(repository);

        foreach (var definition in repository.SpecialSkills.Values)
        {
            definition.Resolve(repository);
        }

        foreach (var definition in repository.ExternalSkills.Values)
        {
            definition.Resolve(repository);
        }

        foreach (var definition in repository.InternalSkills.Values)
        {
            definition.Resolve(repository);
        }

        foreach (var definition in repository.Characters.Values)
        {
            definition.Resolve(repository);
        }

        foreach (var definition in repository.LegendSkills)
        {
            definition.Resolve(repository);
        }

        repository.CultivationRepository = BuildCultivationRepository(package);
        repository.WorldviewRepository = BuildWorldviewRepository(package.WorldviewCatalog);

        return repository;
    }

    private static InMemoryCultivationRepository? BuildCultivationRepository(ContentPackage package)
    {
        if (package.CultivationPaths.Count == 0 && package.CultivationRealms.Count == 0)
        {
            return null;
        }

        return CultivationJsonLoader.BuildRepository(package);
    }

    private static InMemoryWorldviewRepository? BuildWorldviewRepository(WorldviewCatalogDefinition? catalog)
    {
        if (catalog is null)
        {
            return null;
        }

        return new InMemoryWorldviewRepository
        {
            ActiveWorldviewId = catalog.ActiveWorldviewId,
            Worldviews = new Dictionary<string, WorldviewDefinition>(catalog.Worldviews, StringComparer.Ordinal),
        };
    }

    private static Dictionary<string, BattleAiProfileDefinition> BuildBattleAiProfiles(
        IEnumerable<BattleAiProfileDefinition> definitions)
    {
        var indexed = IndexById(definitions, static d => d.Id, "BattleAiProfile");
        if (!indexed.ContainsKey(BattleAiProfileIds.Default))
        {
            indexed.Add(BattleAiProfileIds.Default, new BattleAiProfileDefinition
            {
                Id = BattleAiProfileIds.Default,
                Name = "Default",
            });
        }

        return indexed;
    }

    private static void ResolveAffixes(InMemoryContentRepository repository)
    {
        var providers = repository.Talents.Values
            .Cast<IAffixProvider>()
            .Concat(repository.Buffs.Values)
            .Concat(repository.Equipments.Values);

        foreach (var provider in providers)
        {
            foreach (var affix in provider.Affixes)
            {
                affix.Resolve(repository);
            }
        }

        foreach (var skill in repository.ExternalSkills.Values)
        {
            foreach (var affix in skill.Affixes)
            {
                var effect = affix.Effect;
                Ensure(effect is not null, ContentDiagnosticCodes.UnresolvedAffix, $"ExternalSkill '{skill.Id}' has skill affix without effect.");
                effect!.Resolve(repository);
            }
        }

        foreach (var skill in repository.InternalSkills.Values)
        {
            foreach (var affix in skill.Affixes)
            {
                var effect = affix.Effect;
                Ensure(effect is not null, ContentDiagnosticCodes.UnresolvedAffix, $"InternalSkill '{skill.Id}' has skill affix without effect.");
                effect!.Resolve(repository);
            }
        }
    }

    private static void ResolveBattleEffects(InMemoryContentRepository repository)
    {
        foreach (var battle in repository.Battles.Values)
        {
            foreach (var battleObject in battle.Field.Objects)
            {
                foreach (var effect in battleObject.Effects)
                {
                    effect.Resolve(repository);
                }
            }

            foreach (var trigger in battle.Field.Triggers)
            {
                foreach (var effect in trigger.Effects)
                {
                    effect.Resolve(repository);
                }
            }

            foreach (var reaction in battle.Reactions)
            {
                foreach (var effect in reaction.Effects)
                {
                    effect.Resolve(repository);
                }
            }

            foreach (var chain in battle.Chains)
            {
                foreach (var effect in chain.Effects)
                {
                    effect.Resolve(repository);
                }
            }
        }
    }

    private static Dictionary<string, ItemDefinition> BuildItems(ContentPackage package) =>
        package.Items.ToDictionary(
            definition => definition.Id,
            StringComparer.Ordinal);

    private static Dictionary<string, BattleEncounterDefinition> BuildBattleEncounters(
        IEnumerable<BattleEncounterDefinition> definitions,
        IReadOnlyDictionary<string, BattleDefinition> battles)
    {
        var indexed = IndexById(definitions, static d => d.Id, "BattleEncounter");
        foreach (var battle in battles.Values)
        {
            if (!indexed.ContainsKey(battle.Id))
            {
                indexed.Add(battle.Id, BattleEncounterDefinition.FromBattle(battle));
            }
        }

        return indexed;
    }

    private static Dictionary<string, WorldNpcBattleDefinition> IndexWorldNpcBattles(
        IEnumerable<WorldNpcBattleDefinition> definitions)
    {
        var indexed = new Dictionary<string, WorldNpcBattleDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            Ensure(!string.IsNullOrWhiteSpace(definition.NpcId), "WorldNpcBattle definition has empty npcId.");
            Ensure(indexed.TryAdd(definition.NpcId, definition),
                $"WorldNpcBattle for npc '{definition.NpcId}' is duplicated.");
        }

        return indexed;
    }

    // Legacy character data uses wuxue = -1 as an "unlimited martial aptitude" sentinel.
    private static void NormalizeCharacterStats(List<CharacterDefinition> characters)
    {
        for (var index = 0; index < characters.Count; index++)
        {
            var character = characters[index];
            if (!character.Stats.TryGetValue(StatType.Wuxue, out var wuxue) || wuxue != -1)
            {
                continue;
            }

            var stats = character.Stats.ToDictionary(
                entry => entry.Key,
                entry => entry.Value,
                EqualityComparer<StatType>.Default);
            stats[StatType.Wuxue] = UnlimitedWuxueStatValue;
            characters[index] = character with { Stats = stats };
        }
    }

    private static Dictionary<string, StorySegmentEntry> BuildStorySegments(
        IReadOnlyDictionary<string, StoryDsl.StoryProgram> storyPrograms)
    {
        var segments = new Dictionary<string, StorySegmentEntry>(StringComparer.Ordinal);
        var allSegments = new Dictionary<string, StoryDsl.StorySegment>(StringComparer.Ordinal);
        foreach (var program in storyPrograms.Values)
        {
            foreach (var segment in program.Segments.Values)
            {
                Ensure(allSegments.TryAdd(segment.Id, segment),
                    ContentDiagnosticCodes.DuplicateStorySegment,
                    $"Story segment '{segment.Id}' is duplicated.");
            }
        }

        var combinedProgram = new StoryDsl.StoryProgram(
            storyPrograms.Values.FirstOrDefault()?.Version ?? 1,
            allSegments);

        foreach (var (scriptId, program) in storyPrograms)
        {
            foreach (var segment in program.Segments.Values)
            {
                segments.Add(
                    segment.Id,
                    new StorySegmentEntry(segment.Id, scriptId, combinedProgram, segment));
            }
        }

        return segments;
    }

    private static Dictionary<string, TDefinition> IndexById<TDefinition>(
        IEnumerable<TDefinition> definitions,
        Func<TDefinition, string?> getId,
        string typeName)
        where TDefinition : class
    {
        var indexed = new Dictionary<string, TDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var id = getId(definition);
            Ensure(!string.IsNullOrWhiteSpace(id), ContentDiagnosticCodes.EmptyDefinitionId, $"{typeName} definition has empty id.");
            Ensure(indexed.TryAdd(id!, definition), ContentDiagnosticCodes.DuplicateDefinitionId, $"{typeName} '{id}' is duplicated.");
        }

        return indexed;
    }

    private static OrderedDictionary<string, TDefinition> IndexOrderedById<TDefinition>(
        IEnumerable<TDefinition> definitions,
        Func<TDefinition, string?> getId,
        string typeName)
        where TDefinition : class
    {
        var indexed = new OrderedDictionary<string, TDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var id = getId(definition);
            Ensure(!string.IsNullOrWhiteSpace(id), ContentDiagnosticCodes.EmptyDefinitionId, $"{typeName} definition has empty id.");
            Ensure(indexed.TryAdd(id!, definition), ContentDiagnosticCodes.DuplicateDefinitionId, $"{typeName} '{id}' is duplicated.");
        }

        return indexed;
    }
}
