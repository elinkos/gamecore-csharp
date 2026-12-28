using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;

namespace Game.Foundation.Abstractions;

/// <summary>
/// 成长/角色培养领域的内容端口（boundaries §5 目标端口之一）。
/// 只暴露成长规则需要的读取方法；由总仓储实现，成长服务不得依赖完整 IContentRepository。
/// </summary>
public interface IProgressionContent
{
    bool TryGetExternalSkill(string id, [NotNullWhen(true)] out ExternalSkillDefinition? definition);
    bool TryGetInternalSkill(string id, [NotNullWhen(true)] out InternalSkillDefinition? definition);
    LifeOriginTalentDefinition GetLifeOriginTalent(string id);
    bool TryGetLifeOriginTalent(string id, [NotNullWhen(true)] out LifeOriginTalentDefinition? definition);
    IReadOnlyCollection<LifeOriginTalentDefinition> GetLifeOriginTalents();
}
