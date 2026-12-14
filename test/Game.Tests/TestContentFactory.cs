using Game.Content.Loading;
using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Crafting;
using Game.Core.Ending;
using Game.Core.Event;
using Game.Core.Dungeon;
using Game.Core.Formation;
using Game.Core.Mount;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Model.Skills;
using Game.Core.Quest;
using Game.Core.Roster;
using Game.Core.Story;
using Game.Core.WorldBoss;
using SkillAffixDefinition = Game.Core.Affix.SkillAffixDefinition;

namespace Game.Tests;

internal static class TestContentFactory
{
    public static CharacterInstance CreateCharacterInstance(string id, CharacterDefinition definition) =>
        CharacterMapper.CreateInitial(id, definition, new EquipmentInstanceFactory());

    public static CharacterInstance CreateCharacterInstance(
        string id,
        CharacterDefinition definition,
        EquipmentInstanceFactory equipmentInstanceFactory) =>
        CharacterMapper.CreateInitial(id, definition, equipmentInstanceFactory);

    public static ExternalSkillDefinition CreateExternalSkill(
        string id,
        int mpCost = 0,
        int rageCost = 0,
        int cooldown = 0,
        IReadOnlyList<SkillBuffDefinition>? buffs = null,
        IReadOnlyList<FormSkillDefinition>? formSkills = null,
        double powerBase = 0d,
        double powerStep = 0d,
        string description = "",
        string icon = "",
        WeaponType type = WeaponType.Quanzhang,
        bool isHarmony = false,
        double affinity = 0d,
        double hard = 1d,
        SkillImpactType? impactType = null,
        int? impactSize = null,
        int? castSize = null,
        string audio = "",
        string animation = "",
        IReadOnlyList<ExternalSkillLevelDefinition>? levelOverrides = null,
        IReadOnlyList<SkillAffixDefinition>? affixes = null,
        DamageType damageType = DamageType.Slash,
        DamageCategory? damageCategory = null) =>
        new()
        {
            Id = id,
            Name = id,
            Description = description,
            Icon = icon,
            Type = type,
            IsHarmony = isHarmony,
            Affinity = affinity,
            Hard = hard,
            Cooldown = cooldown,
            Cost = new SkillCostDefinition(mpCost, rageCost),
            Targeting = new SkillTargetingDefinition(CastSize: castSize, ImpactType: impactType, ImpactSize: impactSize),
            PowerBase = powerBase,
            PowerStep = powerStep,
            Audio = audio,
            Animation = animation,
            Buffs = buffs ?? [],
            RawLevelOverrides = levelOverrides ?? [],
            FormSkills = formSkills ?? [],
            Affixes = affixes ?? [],
            DamageType = damageType,
            DamageCategory = damageCategory,
        };

    public static InternalSkillDefinition CreateInternalSkill(
        string id,
        string description = "",
        string icon = "",
        int yin = 0,
        int yang = 0,
        double attackScale = 0d,
        double criticalScale = 0d,
        double defenceScale = 0d,
        double hard = 1d,
        IReadOnlyList<FormSkillDefinition>? formSkills = null,
        IReadOnlyList<SkillAffixDefinition>? affixes = null) =>
        new()
        {
            Id = id,
            Name = id,
            Description = description,
            Icon = icon,
            Yin = yin,
            Yang = yang,
            AttackScale = attackScale,
            CriticalScale = criticalScale,
            DefenceScale = defenceScale,
            Hard = hard,
            FormSkills = formSkills ?? [],
            Affixes = affixes ?? [],
        };

    public static CharacterDefinition CreateCharacterDefinition(
        string id,
        IReadOnlyDictionary<StatType, int>? stats = null,
        IReadOnlyList<InitialExternalSkillEntryDefinition>? externalSkills = null,
        IReadOnlyList<InitialInternalSkillEntryDefinition>? internalSkills = null,
        IReadOnlyList<TalentDefinition>? talents = null,
        IReadOnlyList<EquipmentDefinition>? equipment = null,
        int level = 1,
        string? portrait = null,
        string? model = null,
        CharacterGender gender = CharacterGender.Neutral,
        string? growTemplate = null,
        bool arenaEnabled = false,
        IReadOnlyList<SpecialSkillDefinition>? specialSkills = null,
        CharacterAppearanceDefinition? appearance = null,
        FiveElement? fiveElement = null)
    {
        var definition = new CharacterDefinition(
            id,
            id,
            stats ?? new Dictionary<StatType, int>(),
            externalSkills ?? [],
            internalSkills ?? [],
            (talents ?? []).Select(static talent => talent.Id).ToList(),
            (equipment ?? []).Select(static item => item.Id).ToList(),
            level,
            portrait,
            model,
            gender,
            growTemplate,
            arenaEnabled,
            (specialSkills ?? []).Select(static skill => skill.Id).ToList(),
            appearance,
            fiveElement);

        definition.Resolve(CreateRepository(
            externalSkills: (externalSkills ?? []).Select(static entry => entry.Skill),
            internalSkills: (internalSkills ?? []).Select(static entry => entry.Skill),
            specialSkills: specialSkills ?? [],
            talents: talents ?? [],
            equipment: equipment ?? []));

        return definition;
    }

    public static InMemoryContentRepository CreateRepository(
        IEnumerable<CharacterDefinition>? characters = null,
        IEnumerable<ExternalSkillDefinition>? externalSkills = null,
        IEnumerable<InternalSkillDefinition>? internalSkills = null,
        IEnumerable<GrowTemplateDefinition>? growTemplates = null,
        IEnumerable<LegendSkillDefinition>? legendSkills = null,
        IEnumerable<SpecialSkillDefinition>? specialSkills = null,
        IEnumerable<StoryScript>? storyScripts = null,
        IEnumerable<StoryBeatDefinition>? storyBeats = null,
        IEnumerable<TalentDefinition>? talents = null,
        IEnumerable<EquipmentDefinition>? equipment = null,
        IEnumerable<EquipmentRandomAffixTableDefinition>? equipmentRandomAffixTables = null,
        IEnumerable<EventEffectProfileDefinition>? eventEffectProfiles = null,
        IEnumerable<ItemDefinition>? items = null,
        IEnumerable<BuffDefinition>? buffs = null,
        IEnumerable<LifeOriginTalentDefinition>? lifeOriginTalents = null,
        IEnumerable<MapDefinition>? maps = null,
        IEnumerable<WorldTriggerDefinition>? worldTriggers = null,
        IEnumerable<WorldZoneDefinition>? worldZones = null,
        IEnumerable<WorldNpcDefinition>? worldNpcs = null,
        IEnumerable<MudRoomDefinition>? mudRooms = null,
        IEnumerable<WorldNpcBattleDefinition>? worldNpcBattles = null,
        IEnumerable<WorldNpcEncounterRuleDefinition>? worldNpcEncounterRules = null,
        IEnumerable<EventDefinition>? worldEvents = null,
        IEnumerable<ResourceDefinition>? resources = null,
        IEnumerable<ShopDefinition>? shops = null,
        IEnumerable<BattleDefinition>? battles = null,
        IEnumerable<BattleAiProfileDefinition>? battleAiProfiles = null,
        IEnumerable<BattleEncounterDefinition>? battleEncounters = null,
        IEnumerable<TowerDefinition>? towers = null,
        IEnumerable<QuestDefinition>? quests = null,
        InMemoryWorldviewRepository? worldviewRepository = null,
        IEnumerable<EndingDefinition>? endings = null,
        IEnumerable<ArtifactDefinition>? artifacts = null,
        IEnumerable<MountDefinition>? mounts = null,
        IEnumerable<CompanionTemplate>? companions = null,
        IEnumerable<WorldBossDefinition>? worldBosses = null) =>
        CreateRepositoryInternal(
            characters,
            externalSkills,
            internalSkills,
            growTemplates,
            legendSkills,
            specialSkills,
            storyScripts,
            storyBeats,
            talents,
            equipment,
            equipmentRandomAffixTables,
            eventEffectProfiles,
            items,
            buffs,
            lifeOriginTalents,
            maps,
            worldTriggers,
            worldZones,
            worldNpcs,
            mudRooms,
            worldNpcBattles,
            worldNpcEncounterRules,
            worldEvents,
            resources,
            shops,
            battles,
            battleAiProfiles,
            battleEncounters,
            towers,
            quests,
            worldviewRepository,
            endings,
            artifacts,
            mounts,
            companions,
            worldBosses);

    private static InMemoryContentRepository CreateRepositoryInternal(
        IEnumerable<CharacterDefinition>? characters,
        IEnumerable<ExternalSkillDefinition>? externalSkills,
        IEnumerable<InternalSkillDefinition>? internalSkills,
        IEnumerable<GrowTemplateDefinition>? growTemplates,
        IEnumerable<LegendSkillDefinition>? legendSkills,
        IEnumerable<SpecialSkillDefinition>? specialSkills,
        IEnumerable<StoryScript>? storyScripts,
        IEnumerable<StoryBeatDefinition>? storyBeats,
        IEnumerable<TalentDefinition>? talents,
        IEnumerable<EquipmentDefinition>? equipment,
        IEnumerable<EquipmentRandomAffixTableDefinition>? equipmentRandomAffixTables,
        IEnumerable<EventEffectProfileDefinition>? eventEffectProfiles,
        IEnumerable<ItemDefinition>? items,
        IEnumerable<BuffDefinition>? buffs,
        IEnumerable<LifeOriginTalentDefinition>? lifeOriginTalents,
        IEnumerable<MapDefinition>? maps,
        IEnumerable<WorldTriggerDefinition>? worldTriggers,
        IEnumerable<WorldZoneDefinition>? worldZones,
        IEnumerable<WorldNpcDefinition>? worldNpcs,
        IEnumerable<MudRoomDefinition>? mudRooms,
        IEnumerable<WorldNpcBattleDefinition>? worldNpcBattles,
        IEnumerable<WorldNpcEncounterRuleDefinition>? worldNpcEncounterRules,
        IEnumerable<EventDefinition>? worldEvents,
        IEnumerable<ResourceDefinition>? resources,
        IEnumerable<ShopDefinition>? shops,
        IEnumerable<BattleDefinition>? battles,
        IEnumerable<BattleAiProfileDefinition>? battleAiProfiles,
        IEnumerable<BattleEncounterDefinition>? battleEncounters,
        IEnumerable<TowerDefinition>? towers,
        IEnumerable<QuestDefinition>? quests,
        InMemoryWorldviewRepository? worldviewRepository,
        IEnumerable<EndingDefinition>? endings,
        IEnumerable<ArtifactDefinition>? artifacts,
        IEnumerable<MountDefinition>? mounts,
        IEnumerable<CompanionTemplate>? companions,
        IEnumerable<WorldBossDefinition>? worldBosses)
    {
        var storyScriptMap = (storyScripts ?? [])
            .Select((script, index) => (Key: $"story_{index}", Script: script))
            .ToDictionary(entry => entry.Key, entry => entry.Script, StringComparer.Ordinal);
        var compiledPrograms = storyScriptMap.ToDictionary(
            entry => entry.Key,
            entry => CompileTestStory(entry.Key, entry.Value),
            StringComparer.Ordinal);
        var combinedCompiledProgram = new StoryDsl.StoryProgram(
            compiledPrograms.Values.FirstOrDefault()?.Version ?? 1,
            compiledPrograms.Values.SelectMany(static program => program.Segments)
                .ToDictionary(static entry => entry.Key, static entry => entry.Value, StringComparer.Ordinal));
        var storySegments = new Dictionary<string, StorySegmentEntry>(StringComparer.Ordinal);
        foreach (var (scriptId, program) in compiledPrograms)
        {
            foreach (var segment in program.Segments.Values)
            {
                storySegments.Add(
                    segment.Id,
                    new StorySegmentEntry(segment.Id, scriptId, combinedCompiledProgram, segment));
            }
        }

        var battleMap = (battles ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal);
        var battleEncounterMap = (battleEncounters ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal);
        foreach (var battle in battleMap.Values)
        {
            if (!battleEncounterMap.ContainsKey(battle.Id))
            {
                battleEncounterMap.Add(battle.Id, BattleEncounterDefinition.FromBattle(battle));
            }
        }

        var battleAiProfileMap = (battleAiProfiles ?? [new BattleAiProfileDefinition
            {
                Id = BattleAiProfileIds.Default,
                Name = "Default",
            }])
            .ToDictionary(definition => definition.Id, StringComparer.Ordinal);
        return new InMemoryContentRepository
        {
            Battles = battleMap,
            BattleAiProfiles = battleAiProfileMap,
            BattleEncounters = battleEncounterMap,
            AlchemyRecipes = new Dictionary<string, AlchemyRecipeDefinition>(StringComparer.Ordinal),
            Activities = new Dictionary<string, ActivityDefinition>(StringComparer.Ordinal),
            Artifacts = (artifacts ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Characters = (characters ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            ExternalSkills = (externalSkills ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            GameTips = new Dictionary<string, GameTipDefinition>(StringComparer.Ordinal),
            GrowTemplates = (growTemplates ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            InternalSkills = (internalSkills ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            LegendSkills = (legendSkills ?? []).ToList(),
            Maps = (maps ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            MudRooms = (mudRooms ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            WorldNpcBattles = (worldNpcBattles ?? []).ToDictionary(definition => definition.NpcId, StringComparer.Ordinal),
            WorldNpcEncounterRules = (worldNpcEncounterRules ?? []).ToList(),
            WorldZones = (worldZones ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            WorldNpcs = (worldNpcs ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            WorldTriggers = (worldTriggers ?? []).ToList(),
            WorldEvents = (worldEvents ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Resources = (resources ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Sects = new OrderedDictionary<string, SectDefinition>(StringComparer.Ordinal),
            Shops = (shops ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            SpecialSkills = (specialSkills ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            StoryPrograms = compiledPrograms,
            StorySegments = storySegments,
            StoryBeats = (storyBeats ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Endings = (endings ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Items = (items ?? []).Concat(equipment ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            EquipmentRandomAffixTables = (equipmentRandomAffixTables ?? []).ToList(),
            EventEffectProfiles = (eventEffectProfiles ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Buffs = (buffs ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Talents = (talents ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            LifeOriginTalents = (lifeOriginTalents ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Equipments = (equipment ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Towers = (towers ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Mounts = (mounts ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Companions = (companions ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            WorldBosses = (worldBosses ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Quests = (quests ?? []).ToDictionary(definition => definition.Id, StringComparer.Ordinal),
            Formations = new Dictionary<string, FormationDefinition>(StringComparer.Ordinal),
            Dungeons = new Dictionary<string, DungeonDefinition>(StringComparer.Ordinal),
            WorldviewRepository = worldviewRepository,
        };
    }

    private static StoryDsl.StoryProgram CompileTestStory(string scriptId, StoryScript script)
    {
        var segments = script.Segments.ToDictionary(
            segment => segment.Name,
            segment => new StoryDsl.StorySegment(
                segment.Name,
                ConvertSteps(scriptId, segment.Name, segment.Steps)),
            StringComparer.Ordinal);
        return new StoryDsl.StoryProgram(script.Version, segments);
    }

    private static IReadOnlyList<StoryDsl.StoryStep> ConvertSteps(
        string scriptId,
        string segmentId,
        IReadOnlyList<Step> steps) =>
        steps.Select((step, index) => ConvertStep(
            scriptId,
            segmentId,
            step,
            $"/segments/{segmentId}/steps/{index}")).ToArray();

    private static StoryDsl.StoryStep ConvertStep(
        string scriptId,
        string segmentId,
        Step step,
        string pointer)
    {
        var location = new StoryDsl.StoryLocation(scriptId, pointer, segmentId);
        return step switch
        {
            DialogueStep dialogue => new StoryDsl.DialogueStep(null, location, dialogue.Speaker, dialogue.Text),
            CommandStep command => new StoryDsl.CommandStep(
                null,
                location,
                command.Name,
                command.Args.Select(ConvertExpression).ToArray()),
            JumpStep jump => new StoryDsl.JumpStep(null, location, jump.Target),
            ChoiceStep choice => new StoryDsl.ChoiceStep(
                null,
                location,
                choice.Prompt.Speaker,
                choice.Prompt.Text,
                choice.Options.Select((option, index) => new StoryDsl.StoryChoiceOption(
                    option.Text,
                    option.Steps.Select((child, childIndex) => ConvertStep(
                        scriptId,
                        segmentId,
                        child,
                        $"{pointer}/options/{index}/steps/{childIndex}")).ToArray(),
                    location with { JsonPointer = $"{pointer}/options/{index}" })).ToArray()),
            BranchStep branch => new StoryDsl.BranchStep(
                null,
                location,
                branch.Cases.Select((branchCase, index) => new StoryDsl.StoryBranchCase(
                    ConvertExpression(branchCase.When),
                    branchCase.Steps.Select((child, childIndex) => ConvertStep(
                        scriptId,
                        segmentId,
                        child,
                        $"{pointer}/cases/{index}/steps/{childIndex}")).ToArray(),
                    location with { JsonPointer = $"{pointer}/cases/{index}" })).ToArray(),
                branch.Fallback?.Select((child, childIndex) => ConvertStep(
                    scriptId,
                    segmentId,
                    child,
                    $"{pointer}/fallback/{childIndex}")).ToArray()),
            BattleStep battle => new StoryDsl.InteractionStep(
                null,
                location,
                "battle",
                new Dictionary<string, StoryDsl.StoryValue>(StringComparer.Ordinal)
                {
                    ["encounterId"] = StoryDsl.StoryValue.FromString(battle.EncounterId),
                    ["applyResultProjection"] = StoryDsl.StoryValue.FromBoolean(battle.ApplyResultProjection),
                },
                battle.Outcomes.ToDictionary(
                    outcome => outcome.Key switch
                    {
                        BattleOutcome.Win => "win",
                        BattleOutcome.Lose => "lose",
                        BattleOutcome.Timeout => "timeout",
                        _ => throw new InvalidOperationException($"Unsupported test battle outcome '{outcome.Key}'."),
                    },
                    outcome => (IReadOnlyList<StoryDsl.StoryStep>)outcome.Value.Select((child, childIndex) => ConvertStep(
                        scriptId,
                        segmentId,
                        child,
                        $"{pointer}/outcomes/{outcome.Key}/{childIndex}")).ToArray(),
                    StringComparer.Ordinal)),
            _ => throw new InvalidOperationException($"Unsupported test story step '{step.GetType().Name}'."),
        };
    }

    private static StoryDsl.StoryExpression ConvertExpression(ExprNode expression) => expression switch
    {
        LiteralExprNode literal => new StoryDsl.LiteralExpression(literal.Value.Kind switch
        {
            ExprValueKind.Boolean => StoryDsl.StoryValue.FromBoolean(literal.Value.Boolean),
            ExprValueKind.Number => StoryDsl.StoryValue.FromNumber(literal.Value.Number),
            ExprValueKind.String => StoryDsl.StoryValue.FromString(literal.Value.Text ?? ""),
            _ => throw new InvalidOperationException($"Unsupported test expression value '{literal.Value.Kind}'."),
        }),
        VariableExprNode variable => new StoryDsl.VariableExpression(variable.Name),
        PredicateExprNode predicate => new StoryDsl.PredicateExpression(
            predicate.Name,
            predicate.Arguments.Select(ConvertExpression).ToArray()),
        NotExprNode not => new StoryDsl.UnaryExpression("not", ConvertExpression(not.Operand)),
        BinaryExprNode binary => new StoryDsl.BinaryExpression(
            binary.Operator switch
            {
                ExprBinaryOperator.And => "and",
                ExprBinaryOperator.Or => "or",
                ExprBinaryOperator.Equal => "==",
                ExprBinaryOperator.NotEqual => "!=",
                ExprBinaryOperator.GreaterThan => ">",
                ExprBinaryOperator.GreaterThanOrEqual => ">=",
                ExprBinaryOperator.LessThan => "<",
                ExprBinaryOperator.LessThanOrEqual => "<=",
                _ => throw new InvalidOperationException($"Unsupported test expression operator '{binary.Operator}'."),
            },
            ConvertExpression(binary.Left),
            ConvertExpression(binary.Right)),
        _ => throw new InvalidOperationException($"Unsupported test expression '{expression.GetType().Name}'."),
    };

    public static GrowTemplateDefinition CreateGrowTemplate(
        string id,
        IReadOnlyDictionary<StatType, int>? statGrowth = null) =>
        new()
        {
            Id = id,
            Name = id,
            StatGrowth = statGrowth ?? new Dictionary<StatType, int>(),
        };

    public static EquipmentDefinition CreateEquipment(
        string id,
        EquipmentSlotType slotType = EquipmentSlotType.Weapon,
        int level = 1,
        bool canDrop = true) =>
        new()
        {
            Id = id,
            Name = id,
            Type = ItemType.Equipment,
            Level = level,
            CanDrop = canDrop,
            SlotType = slotType,
        };
}
