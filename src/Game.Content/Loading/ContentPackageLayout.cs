using System.Text.Json.Serialization.Metadata;
using Game.Core.Activity;
using Game.Core.Artifact;
using Game.Core.Crafting;
using Game.Core.Cultivation;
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

public enum ContentEntryKind
{
    RequiredObject,
    RequiredList,
    OptionalList,
    RequiredListWithFragments,
    OptionalListWithFragments,
    OptionalCustom,
}

/// <summary>
/// 内容清单条目（非泛型基类，用于遍历）。
/// 清单是单一事实源：新增内容文件只改这里，文件系统与 Godot 两个装载器自动一致，
/// 修复此前 JsonContentLoader 与 GodotContentPackageLoader 双清单漂移的问题。
/// </summary>
public abstract class ContentPackageEntry
{
    protected ContentPackageEntry(
        string fileName,
        string? fragmentsDirectoryName,
        ContentEntryKind kind)
    {
        FileName = fileName;
        FragmentsDirectoryName = fragmentsDirectoryName;
        Kind = kind;
    }

    public string FileName { get; }
    public string? FragmentsDirectoryName { get; }
    public ContentEntryKind Kind { get; }

    internal abstract void ReadInto(
        ContentPackage package,
        IContentSource source,
        List<ContentSourceRecord> sources);
}

/// <summary>列表条目：装载结果为 <c>List&lt;T&gt;</c>，经 <see cref="Assign"/> 写入内容包。</summary>
public sealed class ContentPackageEntry<T> : ContentPackageEntry
{
    public ContentPackageEntry(
        string fileName,
        string? fragmentsDirectoryName,
        ContentEntryKind kind,
        Action<ContentPackage, List<T>> assign,
        Func<string, List<T>>? customParser = null,
        JsonTypeInfo<T>? itemTypeInfo = null,
        JsonTypeInfo<List<T>>? listTypeInfo = null)
        : base(fileName, fragmentsDirectoryName, kind)
    {
        Assign = assign ?? throw new ArgumentNullException(nameof(assign));
        CustomParser = customParser;
        _itemTypeInfo = itemTypeInfo;
        _listTypeInfo = listTypeInfo;
    }

    private readonly JsonTypeInfo<T>? _itemTypeInfo;
    private readonly JsonTypeInfo<List<T>>? _listTypeInfo;

    public Action<ContentPackage, List<T>> Assign { get; }

    /// <summary>自定义解析器（世界数据/事件等特殊格式）；null 时走标准 JSON 列表装载。</summary>
    public Func<string, List<T>>? CustomParser { get; }

    internal override void ReadInto(
        ContentPackage package,
        IContentSource source,
        List<ContentSourceRecord> sources)
    {
        if (CustomParser is not null)
        {
            if (source.FileExists(FileName))
            {
                Assign(package, CustomParser(source.ReadText(FileName)));
                sources.Add(new ContentSourceRecord(FileName, Kind.ToString()));
            }

            return;
        }

        var required = Kind is ContentEntryKind.RequiredList or ContentEntryKind.RequiredListWithFragments;
        var items = ContentPackageReader.LoadList(source, FileName, required, _itemTypeInfo, _listTypeInfo);

        if (FragmentsDirectoryName is not null)
        {
            items.AddRange(ContentPackageReader.LoadFragments(source, FragmentsDirectoryName, sources, _itemTypeInfo, _listTypeInfo));
        }

        if (required || source.FileExists(FileName))
        {
            sources.Add(new ContentSourceRecord(FileName, Kind.ToString()));
        }

        Assign(package, items);
    }
}

/// <summary>单对象条目（如 worldview.json）。</summary>
public sealed class ContentPackageEntryObject<T> : ContentPackageEntry
{
    public ContentPackageEntryObject(
        string fileName,
        Action<ContentPackage, T> assign,
        JsonTypeInfo<T>? typeInfo = null)
        : base(fileName, null, ContentEntryKind.RequiredObject)
    {
        Assign = assign ?? throw new ArgumentNullException(nameof(assign));
        _typeInfo = typeInfo;
    }

    private readonly JsonTypeInfo<T>? _typeInfo;

    public Action<ContentPackage, T> Assign { get; }

    internal override void ReadInto(
        ContentPackage package,
        IContentSource source,
        List<ContentSourceRecord> sources)
    {
        Assign(package, ContentPackageReader.LoadRequiredObject(source, FileName, _typeInfo));
        sources.Add(new ContentSourceRecord(FileName, Kind.ToString()));
    }
}

public static class ContentPackageLayout
{
    public const string IdentityFileName = "content-package.json";
    public const string StoryDirectoryName = "story";
    public const string StoryFilePattern = "*.story.json";
    public const string StoryFileSuffix = ".story.json";

    /// <summary>
    /// 内容清单（单一事实源）。顺序与历史装载顺序一致，保证装载结果稳定。
    /// </summary>
    public static IReadOnlyList<ContentPackageEntry> Entries { get; } =
    [
        new ContentPackageEntry<BattleDefinition>(
            "battles.json", "battles", ContentEntryKind.RequiredListWithFragments,
            static (package, value) => package.Battles = value),
        new ContentPackageEntry<BattleAiProfileDefinition>(
            "battle-ai-profiles.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.BattleAiProfiles = value),
        new ContentPackageEntry<BattleEncounterDefinition>(
            "battle-encounters.json", "battle-encounters", ContentEntryKind.OptionalListWithFragments,
            static (package, value) => package.BattleEncounters = value),
        new ContentPackageEntry<CharacterDefinition>(
            "characters.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Characters = value),
        new ContentPackageEntry<ExternalSkillDefinition>(
            "external-skills.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.ExternalSkills = value),
        new ContentPackageEntry<GameTipDefinition>(
            "game-tips.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.GameTips = value),
        new ContentPackageEntry<GrowTemplateDefinition>(
            "grow-templates.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.GrowTemplates = value),
        new ContentPackageEntry<InternalSkillDefinition>(
            "internal-skills.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.InternalSkills = value),
        new ContentPackageEntry<LegendSkillDefinition>(
            "legend-skills.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.LegendSkills = value),
        new ContentPackageEntry<MapDefinition>(
            "maps.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Maps = value),
        new ContentPackageEntry<MudRoomDefinition>(
            "mud-rooms.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.MudRooms = value),
        new ContentPackageEntry<WorldNpcBattleDefinition>(
            "world-npc-battles.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.WorldNpcBattles = value),
        new ContentPackageEntry<WorldNpcEncounterRuleDefinition>(
            "world-npc-encounter-rules.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.WorldNpcEncounterRules = value),
        new ContentPackageEntry<WorldZoneDefinition>(
            "world/zones.json", null, ContentEntryKind.OptionalCustom,
            static (package, value) => package.WorldZones = value,
            customParser: static json => WorldDataJsonLoader.LoadZonesFromJson(json)),
        new ContentPackageEntry<WorldNpcDefinition>(
            "world/npcs.json", null, ContentEntryKind.OptionalCustom,
            static (package, value) => package.WorldNpcs = value,
            customParser: static json => WorldDataJsonLoader.LoadNpcsFromJson(json)),
        new ContentPackageEntry<WorldTriggerDefinition>(
            "world-triggers.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.WorldTriggers = value),
        new ContentPackageEntry<EventDefinition>(
            "world/events.json", null, ContentEntryKind.OptionalCustom,
            static (package, value) => package.WorldEvents = value,
            customParser: static json => WorldEventJsonLoader.LoadFromJson(json).ToList()),
        new ContentPackageEntry<ResourceDefinition>(
            "resources.json", "resources", ContentEntryKind.RequiredListWithFragments,
            static (package, value) => package.Resources = value),
        new ContentPackageEntry<SectDefinition>(
            "sects.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Sects = value),
        new ContentPackageEntry<ShopDefinition>(
            "shops.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Shops = value),
        new ContentPackageEntry<SpecialSkillDefinition>(
            "special-skills.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.SpecialSkills = value),
        new ContentPackageEntry<StoryBeatDefinition>(
            "story-beats.json", "story-arcs", ContentEntryKind.OptionalListWithFragments,
            static (package, value) => package.StoryBeats = value),
        new ContentPackageEntry<EndingDefinition>(
            "endings.json", "endings", ContentEntryKind.OptionalListWithFragments,
            static (package, value) => package.Endings = value),
        new ContentPackageEntry<ItemDefinition>(
            "items.json", "items", ContentEntryKind.RequiredListWithFragments,
            static (package, value) => package.Items = value),
        new ContentPackageEntry<EquipmentRandomAffixTableDefinition>(
            "equipment-random-affixes.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.EquipmentRandomAffixTables = value),
        new ContentPackageEntry<EventEffectProfileDefinition>(
            "event-effect-profiles.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.EventEffectProfiles = value),
        new ContentPackageEntry<BuffDefinition>(
            "buffs.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Buffs = value),
        new ContentPackageEntry<TalentDefinition>(
            "talents.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Talents = value),
        new ContentPackageEntry<LifeOriginTalentDefinition>(
            "life-origin-talents.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.LifeOriginTalents = value),
        new ContentPackageEntry<TowerDefinition>(
            "towers.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.Towers = value),
        new ContentPackageEntry<CultivationPathDefinition>(
            "cultivation-paths.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.CultivationPaths = value),
        new ContentPackageEntry<CultivationRealmDefinition>(
            "cultivation-realms.json", null, ContentEntryKind.RequiredList,
            static (package, value) => package.CultivationRealms = value),
        new ContentPackageEntry<AlchemyRecipeDefinition>(
            "alchemy-recipes.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.AlchemyRecipes = value),
        new ContentPackageEntry<ActivityDefinition>(
            "activities.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Activities = value),
        new ContentPackageEntry<ArtifactDefinition>(
            "artifacts.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Artifacts = value),
        new ContentPackageEntry<MountDefinition>(
            "mounts.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Mounts = value),
        new ContentPackageEntry<CompanionTemplate>(
            "companions.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Companions = value),
        new ContentPackageEntry<WorldBossDefinition>(
            "world-bosses.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.WorldBosses = value),
        new ContentPackageEntry<QuestDefinition>(
            "quests.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Quests = value),
        new ContentPackageEntry<FormationDefinition>(
            "formations.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Formations = value),
        new ContentPackageEntry<DungeonDefinition>(
            "dungeons.json", null, ContentEntryKind.OptionalList,
            static (package, value) => package.Dungeons = value),
        new ContentPackageEntryObject<WorldviewCatalogDefinition>(
            "worldview.json",
            static (package, value) => package.WorldviewCatalog = value),
    ];
}
