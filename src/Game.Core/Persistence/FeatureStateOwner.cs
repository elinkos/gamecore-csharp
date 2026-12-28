using Game.Foundation.Abstractions;
using Game.Core.Activity;
using Game.Core.Duel;

namespace Game.Core.Persistence;

/// <summary>
/// 存档 feature owner：一个游戏功能的存档 record 由其 owner 定义 Save/Restore 映射
/// （roadmap §8.2：feature state 由功能 owner 定义、创建、恢复和迁移），
/// 中央 SaveGame/RunFeatureStatesRecord 只委托，不再内联各 feature 的字段映射。
/// 垂直切片（roadmap Step 6）：ActivityState 走通 owner 路径；其余 feature 逐步迁移。
/// </summary>
public interface IFeatureStateOwner<TState, TRecord>
    where TState : class, new()
    where TRecord : class
{
    string FeatureId { get; }

    TRecord Save(TState state);

    /// <summary>record 缺失（旧档无该 feature）时返回结构化的默认状态。</summary>
    TState Restore(TRecord? record);
}

/// <summary>
/// 恢复期需要内容仓储解析内容引用的 feature owner（神器/坐骑/伙伴/世界首领）。
/// Save 侧与 <see cref="IFeatureStateOwner{TState,TRecord}"/> 相同；Restore 额外接收
/// <see cref="IContentRepository"/>，把 record 里的内容 id 还原为实例。
/// </summary>
public interface IContentFeatureStateOwner<TState, TRecord>
    where TState : class, new()
    where TRecord : class
{
    string FeatureId { get; }

    TRecord Save(TState state);

    /// <summary>record 缺失（旧档无该 feature）时返回结构化的默认状态。</summary>
    TState Restore(TRecord? record, IContentRepository contentRepository);
}

/// <summary>
/// 活动系统（日常/周常/签到）的存档 owner。
/// Save/Restore 映射唯一来源：RunFeatureStatesRecord 通过本 owner 读写 Activities。
/// </summary>
public sealed class ActivityStateOwner : IFeatureStateOwner<ActivityState, ActivityStateRecord>
{
    public const string FeatureIdValue = "activity";

    public string FeatureId => FeatureIdValue;

    public ActivityStateRecord Save(ActivityState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new ActivityStateRecord(
            state.Records.ToDictionary(
                static pair => pair.Key,
                static pair => new ActivityProgressRecord(
                    pair.Value.ActivityId,
                    pair.Value.CompletionCount,
                    pair.Value.HasClaimed),
                StringComparer.Ordinal),
            state.DailyActivityPoints,
            state.WeeklyActivityPoints,
            state.TotalDailyPointsEarned,
            state.TotalWeeklyPointsEarned,
            state.LastDailyReset,
            state.LastWeeklyReset,
            state.ConsecutiveSignInDays,
            state.TotalSignInDays,
            state.LastSignInDate);
    }

    public ActivityState Restore(ActivityStateRecord? record)
    {
        if (record is null)
        {
            return new ActivityState();
        }

        var state = new ActivityState
        {
            DailyActivityPoints = record.DailyActivityPoints,
            WeeklyActivityPoints = record.WeeklyActivityPoints,
            TotalDailyPointsEarned = record.TotalDailyPointsEarned,
            TotalWeeklyPointsEarned = record.TotalWeeklyPointsEarned,
            LastDailyReset = record.LastDailyReset,
            LastWeeklyReset = record.LastWeeklyReset,
            ConsecutiveSignInDays = record.ConsecutiveSignInDays,
            TotalSignInDays = record.TotalSignInDays,
            LastSignInDate = record.LastSignInDate,
        };
        foreach (var pair in record.Records)
        {
            state.Records[pair.Key] = new ActivityRecord(pair.Value.ActivityId)
            {
                CompletionCount = pair.Value.CompletionCount,
                HasClaimed = pair.Value.HasClaimed,
            };
        }

        return state;
    }
}

/// <summary>
/// 卡牌对决的存档 owner（roadmap Step 8 第二玩法切片）。
/// 语义差异：卡局缺失表示"当前没有进行中的活动"（返回 null），而不是默认状态——
/// 因此不实现 <see cref="IFeatureStateOwner{TState,TRecord}"/> 的 new() 约束。
/// </summary>
public sealed class CardDuelStateOwner
{
    public const string FeatureIdValue = "card_duel";

    public CardDuelStateRecord? Save(CardDuelState? state)
    {
        if (state is null)
        {
            return null;
        }

        return new CardDuelStateRecord(
            state.Deck.ToList(),
            state.PlayerHand.ToList(),
            state.DealerHand.ToList(),
            state.Phase,
            state.Outcome,
            state.Events
                .Select(@event => new CardDuelEventRecord(@event.Sequence, @event.Kind, @event.Detail))
                .ToList());
    }

    public CardDuelState? Restore(CardDuelStateRecord? record)
    {
        if (record is null)
        {
            return null;
        }

        var state = new CardDuelState(record.Deck);
        foreach (var card in record.PlayerHand)
        {
            state.RestorePlayerCard(card);
        }

        foreach (var card in record.DealerHand)
        {
            state.RestoreDealerCard(card);
        }

        foreach (var @event in record.Events)
        {
            state.RestoreEvent(new CardDuelEvent(@event.Sequence, @event.Kind, @event.Detail));
        }

        state.RestoreOutcome(record.Phase, record.Outcome);
        return state;
    }
}
