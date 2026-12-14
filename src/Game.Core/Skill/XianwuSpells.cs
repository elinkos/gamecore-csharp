using Game.Core.Skill;

namespace Game.Core.Skill;

/// <summary>
/// MHSJ 修仙法术参考数据（完整版：炼气→化神 + 门派特色技）。
/// 来源：mhsj/修仙.md 第8节。
/// </summary>
/// <remarks>
/// 仅供旧版/示例参考；核心运行时完全通过 <c>IContentRepository</c> 从数据驱动配置加载技能，不直接引用本静态表。
/// </remarks>
public static class MhsjSpells
{
    // ═══════════════ 炼气期（5 系基础） ═══════════════
    public static readonly SkillDefinition PanTengShu = new(
        Id: "spell_panteng", Name: "盘藤术",
        Description: "绿色藤蔓从掌心飞速抽出，缠绕敌人，藤叶刺入皮肤。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 3,
        EffectType: SkillEffectType.Damage, BasePower: 30, ScalingStat: 0.8, CooldownTurns: 1);

    public static readonly SkillDefinition FenTianHuoQiu = new(
        Id: "spell_fentian", Name: "焚天火球",
        Description: "双手聚出火焰拳印，轰出炽热火球，烈焰燃尽护甲。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 4,
        EffectType: SkillEffectType.Damage, BasePower: 45, ScalingStat: 1.0, CooldownTurns: 1);

    public static readonly SkillDefinition QingDiShi = new(
        Id: "spell_qingdi", Name: "擎地石",
        Description: "大地隆起巨石，崩碎成石块如天降陨石砸向敌人。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 4,
        EffectType: SkillEffectType.Damage, BasePower: 40, ScalingStat: 0.9, CooldownTurns: 1);

    public static readonly SkillDefinition YuanJinJian = new(
        Id: "spell_yuanjin", Name: "元金剑",
        Description: "金光凝剑，如长矛刺向敌人，剑尖刮出裂口。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 3,
        EffectType: SkillEffectType.Damage, BasePower: 35, ScalingStat: 0.9, CooldownTurns: 1);

    public static readonly SkillDefinition FeiPuShuiJi = new(
        Id: "spell_feipu", Name: "飞瀑水击",
        Description: "凝聚激流水柱，从天坠下冲击敌人胸口。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 3,
        EffectType: SkillEffectType.Damage, BasePower: 35, ScalingStat: 0.8, CooldownTurns: 1);

    // ═══════════════ 筑基期（元素压缩·强烈版） ═══════════════
    public static readonly SkillDefinition QingMuTengBian = new(
        Id: "spell_qingmu", Name: "青木藤鞭",
        Description: "粗大绿色藤蔓如活物飞出，绞杀敌人，附毒汁。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 5,
        EffectType: SkillEffectType.DoT, BasePower: 65, ScalingStat: 1.1, CooldownTurns: 2);

    public static readonly SkillDefinition ChiYanHuoQiu2 = new(
        Id: "spell_chiyan", Name: "赤炎火球",
        Description: "炽热红火聚成巨大火球，爆裂后火焰蔓延全身。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 6,
        EffectType: SkillEffectType.Damage, BasePower: 80, ScalingStat: 1.2, CooldownTurns: 2);

    public static readonly SkillDefinition HanBingJian = new(
        Id: "spell_hanbing", Name: "寒冰箭",
        Description: "晶莹冰箭破空射出，冰屑射入伤口。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 5,
        EffectType: SkillEffectType.Damage, BasePower: 70, ScalingStat: 1.1, CooldownTurns: 2);

    public static readonly SkillDefinition LeiTingDianHu = new(
        Id: "spell_leiting", Name: "雷霆电弧",
        Description: "百万伏级电弧劈入敌人体内，焦黑生烟，全身抽搐。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 6,
        EffectType: SkillEffectType.Damage, BasePower: 85, ScalingStat: 1.3, CooldownTurns: 2);

    public static readonly SkillDefinition KuangFengZhu = new(
        Id: "spell_kuangfeng", Name: "狂风柱",
        Description: "旋转风柱将敌人卷入其中，沙石撞击骨裂。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 5,
        EffectType: SkillEffectType.Damage, BasePower: 75, ScalingStat: 1.0, CooldownTurns: 2);

    // ═══════════════ 金丹期（范围·群体攻击） ═══════════════
    public static readonly SkillDefinition CangXuJuJian = new(
        Id: "spell_cangxu", Name: "苍虚巨剑",
        Description: "冰冷长剑自天而降，斩入敌人胸膛三寸深。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 8,
        EffectType: SkillEffectType.Damage, BasePower: 150, ScalingStat: 1.5, CooldownTurns: 3);

    public static readonly SkillDefinition FenTianLiuXing = new(
        Id: "spell_liuxing", Name: "焚天流星",
        Description: "漫天流星火雨，覆盖一丈范围，焚烧一切。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 10,
        EffectType: SkillEffectType.Damage, BasePower: 200, ScalingStat: 1.8, CooldownTurns: 3);

    public static readonly SkillDefinition ZhenShanYunShi = new(
        Id: "spell_zhenshan", Name: "镇山陨石",
        Description: "巨大陨石从天而降，粉碎范围内一切。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 10,
        EffectType: SkillEffectType.Damage, BasePower: 220, ScalingStat: 1.8, CooldownTurns: 4);

    public static readonly SkillDefinition JiBingShan = new(
        Id: "spell_jibing", Name: "极冰山",
        Description: "召唤极冰山峰，冰封十里，冻结敌人。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 9,
        EffectType: SkillEffectType.Control, BasePower: 180, ScalingStat: 1.6, CooldownTurns: 3);

    // ═══════════════ 元婴期（领域·改变战场） ═══════════════
    public static readonly SkillDefinition QianKunLingYu = new(
        Id: "spell_qiankun", Name: "乾坤领域",
        Description: "展开自身领域，范围内敌人全属性下降，自身全属性上升。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 12,
        EffectType: SkillEffectType.Buff, BasePower: 300, ScalingStat: 2.0, CooldownTurns: 5);

    public static readonly SkillDefinition WanJianGuiZong = new(
        Id: "spell_wanjian", Name: "万剑归宗",
        Description: "蜀山剑修绝技，万柄飞剑齐发，贯穿一切。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 14,
        EffectType: SkillEffectType.Damage, BasePower: 350, ScalingStat: 2.2, CooldownTurns: 4);

    public static readonly SkillDefinition FoGuangPuZhao = new(
        Id: "spell_foguang", Name: "佛光普照",
        Description: "少林禅修绝技，佛光驱散邪恶，治疗全体队友。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 12,
        EffectType: SkillEffectType.Heal, BasePower: 250, ScalingStat: 1.8, CooldownTurns: 4);

    public static readonly SkillDefinition TianDiFaXiang = new(
        Id: "spell_tiandi", Name: "天地法相",
        Description: "玄修绝技，化身天地法相，大幅提升攻防。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 14,
        EffectType: SkillEffectType.Shield, BasePower: 400, ScalingStat: 2.0, CooldownTurns: 5);

    // ═══════════════ 化神期（终极·全屏） ═══════════════
    // 各门派 10 阶异象终极技
    public static readonly SkillDefinition HuanLingZhuYan = new(
        Id: "spell_zhuyan", Name: "幻灵朱厌",
        Description: "方寸山化神异象，召唤远古巨猿朱厌，十阶形态碾压一切。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 20,
        EffectType: SkillEffectType.Damage, BasePower: 600, ScalingStat: 3.0, CooldownTurns: 6);

    public static readonly SkillDefinition TaiJiBaGua = new(
        Id: "spell_taiji", Name: "太极八卦",
        Description: "武当化神绝技，阴阳二气与八卦阵联动，改变法则。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 20,
        EffectType: SkillEffectType.Control, BasePower: 500, ScalingStat: 2.8, CooldownTurns: 6);

    public static readonly SkillDefinition YueXiangLiuZhuan = new(
        Id: "spell_yuexiang", Name: "月相流转",
        Description: "月宫化神异象，朔→望→晦三月相，每形态不同效果。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 18,
        EffectType: SkillEffectType.Buff, BasePower: 500, ScalingStat: 2.5, CooldownTurns: 6);

    public static readonly SkillDefinition YuYanTianXingTu = new(
        Id: "spell_yuyan", Name: "狱炎天刑图",
        Description: "地府化神异象，十八层地狱之力压制一切敌人。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 22,
        EffectType: SkillEffectType.Debuff, BasePower: 550, ScalingStat: 2.8, CooldownTurns: 6);

    public static readonly SkillDefinition JinGangNuMu = new(
        Id: "spell_jingang", Name: "金刚怒目",
        Description: "少林化神绝技，金身不坏，反弹所有伤害。",
        Type: SkillType.Active, EnergyAction: Skill.EnergyAction.Consume, EnergyCost: 20,
        EffectType: SkillEffectType.Shield, BasePower: 700, ScalingStat: 2.5, CooldownTurns: 6);

    /// <summary>全部法术字典。</summary>
    public static IReadOnlyDictionary<string, SkillDefinition> All { get; } = new Dictionary<string, SkillDefinition>
    {
        // 炼气
        ["spell_panteng"] = PanTengShu,
        ["spell_fentian"] = FenTianHuoQiu,
        ["spell_qingdi"] = QingDiShi,
        ["spell_yuanjin"] = YuanJinJian,
        ["spell_feipu"] = FeiPuShuiJi,
        // 筑基
        ["spell_qingmu"] = QingMuTengBian,
        ["spell_chiyan"] = ChiYanHuoQiu2,
        ["spell_hanbing"] = HanBingJian,
        ["spell_leiting"] = LeiTingDianHu,
        ["spell_kuangfeng"] = KuangFengZhu,
        // 金丹
        ["spell_cangxu"] = CangXuJuJian,
        ["spell_liuxing"] = FenTianLiuXing,
        ["spell_zhenshan"] = ZhenShanYunShi,
        ["spell_jibing"] = JiBingShan,
        // 元婴
        ["spell_qiankun"] = QianKunLingYu,
        ["spell_wanjian"] = WanJianGuiZong,
        ["spell_foguang"] = FoGuangPuZhao,
        ["spell_tiandi"] = TianDiFaXiang,
        // 化神
        ["spell_zhuyan"] = HuanLingZhuYan,
        ["spell_taiji"] = TaiJiBaGua,
        ["spell_yuexiang"] = YueXiangLiuZhuan,
        ["spell_yuyan"] = YuYanTianXingTu,
        ["spell_jingang"] = JinGangNuMu,
    };

    /// <summary>按修炼路线推荐法术。</summary>
    public static IReadOnlyList<SkillDefinition> GetSpellsForPath(string pathId) => pathId switch
    {
        "tong" => [YuanJinJian, QingDiShi, PanTengShu],       // 武道九境
        "renxiu" => [YuanJinJian, FeiPuShuiJi, CangXuJuJian], // 人修
        "chanxiu" => [FoGuangPuZhao, JinGangNuMu, JiBingShan], // 禅修
        "xuanxiu" => [FenTianHuoQiu, FenTianLiuXing, QianKunLingYu], // 玄修
        "moxiu" => [ChiYanHuoQiu2, ZhenShanYunShi, YuYanTianXingTu], // 魔修
        "yaoxiu" => [QingMuTengBian, KuangFengZhu, HuanLingZhuYan], // 妖修
        "xiexiu" => [LeiTingDianHu, HanBingJian, TianDiFaXiang], // 邪修
        "guixiu" => [TaiJiBaGua, YueXiangLiuZhuan, JiBingShan], // 诡修
        _ => [FenTianHuoQiu, PanTengShu, QingDiShi],
    };
}
