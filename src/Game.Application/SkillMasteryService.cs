using Game.Foundation.Abstractions;
using Game.Core.Model;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 技能熟练度服务。依赖成长模块上下文（状态 + 配置 + 成长内容端口 + 事件），不持有完整 GameSession。
/// </summary>
public sealed class SkillMasteryService
{
    private readonly ProgressionModuleContext _context;

    public SkillMasteryService(ProgressionModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    public int GetEffectiveMaxLevel(string skillId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        var baseCap = _context.Content.TryGetExternalSkill(skillId, out _)
            ? _context.Config.MaxExternalSkillLevel
            : _context.Content.TryGetInternalSkill(skillId, out _)
                ? _context.Config.MaxInternalSkillLevel
                : throw new InvalidOperationException($"Unknown external/internal skill '{skillId}'.");
        return checked(baseCap + _context.State.SkillMastery.GetMaxLevelBonus(skillId));
    }

    public int GrantMaxLevelBonus(string skillId, int levels)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(levels);
        var newBonus = _context.State.SkillMastery.AddMaxLevelBonus(skillId, levels);
        foreach (var character in _context.State.Party.GetAllCharacters())
        {
            var changed = false;
            var cap = GetEffectiveMaxLevel(skillId);
            var external = character.GetExternalSkills().FirstOrDefault(skill => skill.Id == skillId);
            if (external is not null)
            {
                external.MaxLevel = cap;
                changed = true;
            }

            var internalSkill = character.GetInternalSkills().FirstOrDefault(skill => skill.Id == skillId);
            if (internalSkill is not null)
            {
                internalSkill.MaxLevel = cap;
                changed = true;
            }

            if (changed)
            {
                _context.Events.Publish(new CharacterChangedEvent(character.Id));
            }
        }

        _context.Events.Publish(new AdventureStateChangedEvent());
        return newBonus;
    }

    public void ReconcilePartySkillCaps()
    {
        foreach (var character in _context.State.Party.GetAllCharacters())
        {
            foreach (var skill in character.GetExternalSkills())
            {
                skill.MaxLevel = GetEffectiveMaxLevel(skill.Id);
            }

            foreach (var skill in character.GetInternalSkills())
            {
                skill.MaxLevel = GetEffectiveMaxLevel(skill.Id);
            }
        }
    }
}

