using Game.Core.Cultivation;
using Game.Core.DeathPenalty;
using Game.Core.Model.Character;

namespace Game.Application;

/// <summary>
/// 死亡惩罚服务。处理角色死亡后的修为损失、虚弱状态与复活流程。
/// </summary>
public sealed class DeathPenaltyService
{
    private readonly GameSession _session;

    public DeathPenaltyService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    /// <summary>
    /// 处理角色死亡惩罚。
    /// </summary>
    /// <param name="character">阵亡角色。</param>
    /// <param name="playTimeHours">当前游玩时长（小时），用于新手保护判断。</param>
    public void HandleCharacterDeath(CharacterInstance character, double playTimeHours)
    {
        ArgumentNullException.ThrowIfNull(character);

        var highestOrder = GetHighestRealmOrder(character);

        // 新手保护判断
        var isProtected = DeathPenaltyCalculator.IsNewbieProtected(
            playTimeHours < DeathPenaltyCalculator.NewbieProtectionHours,
            highestOrder);

        // 对各修炼路线施加修为损失
        var hasLoss = false;
        foreach (var (pathId, state) in character.CultivationStates)
        {
            // 获取该境界的序号
            var realmOrder = GetRealmOrderForState(state);
            var newState = DeathPenaltyCalculator.ApplyProgressLoss(state, realmOrder, isProtected);
            if (!ReferenceEquals(newState, state))
            {
                character.CultivationStates[pathId] = newState;
                hasLoss = true;
            }
        }

        // 如果修为有损失，刷新属性加成
        if (hasLoss)
        {
            character.RebuildSnapshot();
        }

        // 增长死亡计数
        _session.ProfileService.AddDeaths();

        // 发布死亡惩罚事件
        _session.Events.Publish(new DeathPenaltyAppliedEvent(
            character.Id,
            isProtected,
            hasLoss));
    }

    /// <summary>
    /// 给角色施加虚弱状态（由复活方式决定时长）。
    /// </summary>
    public void ApplyWeaknessState(CharacterInstance character, bool isInstantRevive)
    {
        var duration = DeathPenaltyCalculator.GetWeaknessDuration(isInstantRevive);
        if (duration <= 0) return;

        // TODO: 虚弱状态作为 buff 施加。
        // 当前 buff 系统在 BattleEngine 内，场景外暂不直接使用。
        // 后续可通过 SessionEvent 通知 UI 展示虚弱标识。
        _session.Events.Publish(new WeaknessStateAppliedEvent(
            character.Id,
            duration,
            DeathPenaltyCalculator.WeaknessStatPenalty));
    }

    /// <summary>
    /// 原地复活角色（使用复活丹或技能）。
    /// </summary>
    public void InstantRevive(CharacterInstance character)
    {
        ArgumentNullException.ThrowIfNull(character);

        var hp = (int)Math.Ceiling(character.MaxHp * DeathPenaltyCalculator.RevivePillHpRatio);
        var mp = (int)Math.Ceiling(character.MaxMp * DeathPenaltyCalculator.RevivePillMpRatio);
        character.SetCurrentResources(hp, mp);
        ApplyWeaknessState(character, isInstantRevive: true);
    }

    /// <summary>
    /// 安全点复活（免费复活，恢复全部资源并带虚弱）。
    /// </summary>
    public void SafeRevive(CharacterInstance character)
    {
        ArgumentNullException.ThrowIfNull(character);

        character.RefillResources();
        ApplyWeaknessState(character, isInstantRevive: false);
    }

    private int GetHighestRealmOrder(CharacterInstance character)
    {
        // 从 CultivationService 获取境界序号
        if (_session.ContentRepository is IHasCultivationRepository hasCult
            && hasCult.CultivationRepository is { } repo)
        {
            return CultivationBattleHookInjector.GetHighestRealmOrder(
                character.CultivationStates, repo);
        }
        return 0;
    }

    private int GetRealmOrderForState(CharacterCultivationState state)
    {
        if (_session.ContentRepository is IHasCultivationRepository hasCult
            && hasCult.CultivationRepository is { } repo)
        {
            if (repo.TryGetRealm(state.RealmId, out var realm))
            {
                return realm.Order;
            }
        }
        return 0;
    }
}
