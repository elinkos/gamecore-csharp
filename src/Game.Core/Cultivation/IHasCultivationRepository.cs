namespace Game.Core.Cultivation;

/// <summary>
/// 标记接口：拥有 CultivationRepository 的对象。
/// 用于从 IContentRepository 向下转型。
/// </summary>
public interface IHasCultivationRepository
{
    ICultivationRepository? CultivationRepository { get; }
}
