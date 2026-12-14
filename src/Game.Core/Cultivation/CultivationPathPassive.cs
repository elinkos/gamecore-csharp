using Game.Core.Affix;
using Game.Core.Model;

namespace Game.Core.Cultivation;

/// <summary>
/// 七道战斗被动加成。依据仙武世界观·七道体系最终版.md:189。
/// 每道在战斗中根据修炼路线获得被动属性加成，体现修行特色。
/// 只取主路线（境界最高路线）的被动，不与多道境界加成叠加。
/// </summary>
public static class CultivationPathPassive
{
    public static IReadOnlyList<AffixDefinition> GetPassives(string? pathId) => pathId switch
    {
        // 人修·文明证道：全属性 +3%（近似为攻/防/身法/气血/真气）
        "renxiu" =>
        [
            new StatModifierAffix(StatType.Attack, ModifierValue.Increase(0.03)),
            new StatModifierAffix(StatType.Defence, ModifierValue.Increase(0.03)),
            new StatModifierAffix(StatType.Shenfa, ModifierValue.Increase(0.03)),
            new StatModifierAffix(StatType.MaxHp, ModifierValue.Increase(0.03)),
            new StatModifierAffix(StatType.MaxMp, ModifierValue.Increase(0.03)),
        ],
        // 禅修·寂灭超脱：防御 +15%、招架 +10%、耐性 +10%，攻击 -10%
        "chanxiu" =>
        [
            new StatModifierAffix(StatType.Defence, ModifierValue.Increase(0.15)),
            new StatModifierAffix(StatType.Zhaojia, ModifierValue.Increase(0.10)),
            new StatModifierAffix(StatType.Naixing, ModifierValue.Increase(0.10)),
            new StatModifierAffix(StatType.Attack, ModifierValue.Increase(-0.10)),
        ],
        // 玄修·乾坤炼气：真气上限 +20%（五行伤害 +8% 由伤害结算五行乘数处理）
        "xuanxiu" =>
        [
            new StatModifierAffix(StatType.MaxMp, ModifierValue.Increase(0.20)),
        ],
        // 魔修·逆乱杀伐：攻击 +12%、暴击 +5%，防御 -10%
        "moxiu" =>
        [
            new StatModifierAffix(StatType.Attack, ModifierValue.Increase(0.12)),
            new StatModifierAffix(StatType.CritChance, ModifierValue.Increase(0.05)),
            new StatModifierAffix(StatType.Defence, ModifierValue.Increase(-0.10)),
        ],
        // 妖修·血脉返祖：气血上限 +15%、身法 +10%，真气上限 -20%
        "yaoxiu" =>
        [
            new StatModifierAffix(StatType.MaxHp, ModifierValue.Increase(0.15)),
            new StatModifierAffix(StatType.Shenfa, ModifierValue.Increase(0.10)),
            new StatModifierAffix(StatType.MaxMp, ModifierValue.Increase(-0.20)),
        ],
        // 邪修·窃天篡命：命中 +10%、闪避 +8%
        "xiexiu" =>
        [
            new StatModifierAffix(StatType.Accuracy, ModifierValue.Increase(0.10)),
            new StatModifierAffix(StatType.Evasion, ModifierValue.Increase(0.08)),
        ],
        // 诡修·因果执棋：会心 +8%、洞察 +10%，防御 -8%
        "guixiu" =>
        [
            new StatModifierAffix(StatType.CritChance, ModifierValue.Increase(0.08)),
            new StatModifierAffix(StatType.Dongcha, ModifierValue.Increase(0.10)),
            new StatModifierAffix(StatType.Defence, ModifierValue.Increase(-0.08)),
        ],
        _ => [],
    };
}
