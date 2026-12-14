using System.Text.Json.Serialization;

namespace Game.Core.Definitions.Skills;

/// <summary>
/// 武功九维：一门功法所修炼的道。依据仙武世界观·属性系统.md:323。
/// 与技能载体分类（外功/内功/招式/绝技）正交，是跨类型的叠加标签。
/// </summary>
public enum SkillDimension
{
    /// <summary>体修——根基之道，强化气血体魄。</summary>
    [JsonStringEnumMemberName("body")]
    Body,

    /// <summary>内蕴——源泉之道，真气与五行内力修炼。</summary>
    [JsonStringEnumMemberName("qi")]
    Qi,

    /// <summary>心法——运转之道，真气运转法门与内功心法。</summary>
    [JsonStringEnumMemberName("mind")]
    Mind,

    /// <summary>招式——表现之道，具体的攻防武技套路。</summary>
    [JsonStringEnumMemberName("technique")]
    Technique,

    /// <summary>绝学——极致之道，门派秘传与独门武学精髓。</summary>
    [JsonStringEnumMemberName("ultimate")]
    Ultimate,

    /// <summary>秘术——辅助之道，奇门遁甲、阵法禁制与特殊规则。</summary>
    [JsonStringEnumMemberName("arcane")]
    Arcane,

    /// <summary>轻功——身法之道，移动、闪避、突进与纵跃。</summary>
    [JsonStringEnumMemberName("movement")]
    Movement,

    /// <summary>技艺——巧思之道，暗器、点穴、擒拿与机关巧术。</summary>
    [JsonStringEnumMemberName("craft")]
    Craft,

    /// <summary>兵诀——器道之道，神兵专属绝技与人器合一。</summary>
    [JsonStringEnumMemberName("weapon")]
    Weapon,
}

/// <summary>
/// 技能施展方式：技能与目标/自身的空间交互形态。
/// 与战棋射程（targeting.castSize）互补：delivery 是语义标签，castSize 是数值。
/// </summary>
public enum SkillDelivery
{
    /// <summary>近战——贴身/短程攻击，落点紧邻施放者。</summary>
    [JsonStringEnumMemberName("melee")]
    Melee,

    /// <summary>远程——投射物/剑气/暗器等隔空攻击。</summary>
    [JsonStringEnumMemberName("ranged")]
    Ranged,

    /// <summary>自身——以自身为目标或中心，无外部落点。</summary>
    [JsonStringEnumMemberName("self")]
    Self,

    /// <summary>地面——指定落点/范围的地面技能。</summary>
    [JsonStringEnumMemberName("ground")]
    Ground,
}

/// <summary>
/// 兵器类型：按攻击方式分类的兵器种类。依据仙武世界观·属性系统.md:200。
/// 与现有 WeaponType（流派 + 属性绑定）正交：WeaponType 决定“吃哪个属性”，
/// WeaponCategory 决定“用什么器物攻击”，二者互不混叠。
/// </summary>
public enum WeaponCategory
{
    /// <summary>斩类——刀、剑、斧、钺，切割劈砍。</summary>
    [JsonStringEnumMemberName("slash")]
    Slash,

    /// <summary>打类——锤、棍、棒、鞭，击打敲击。</summary>
    [JsonStringEnumMemberName("bludgeon")]
    Bludgeon,

    /// <summary>扎类——枪、戟、叉、矛，刺击穿透。</summary>
    [JsonStringEnumMemberName("pierce")]
    Pierce,

    /// <summary>射类——弓、弩、标、镖，远程射击。</summary>
    [JsonStringEnumMemberName("shoot")]
    Shoot,

    /// <summary>城类——大型攻城器械、投石车、冲车。</summary>
    [JsonStringEnumMemberName("siege")]
    Siege,

    /// <summary>火类——火铳、火炮、火箭等火器。</summary>
    [JsonStringEnumMemberName("firearm")]
    Firearm,

    /// <summary>暗类——暗器、飞刀、飞针、机关等隐蔽武器。</summary>
    [JsonStringEnumMemberName("hidden")]
    Hidden,

    /// <summary>甲类——盔甲、护具等防御装备。</summary>
    [JsonStringEnumMemberName("armor")]
    Armor,

    /// <summary>无类——徒手、拳法、特殊武学。</summary>
    [JsonStringEnumMemberName("none")]
    None,
}
