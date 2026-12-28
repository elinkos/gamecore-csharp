using Game.Foundation.Abstractions;
using Game.Core.Activity;

namespace Game.Application;

/// <summary>
/// 活动系统服务。日常/周常/签到。
/// </summary>
public sealed class ActivityService
{
    private readonly GameSession _session;
    private readonly IClock _clock;

    public ActivityService(GameSession session, IClock? clock = null)
    {
        _session = session;
        _clock = clock ?? SystemClock.Instance;
    }

    private ActivityState State => _session.State.Activities;

    /// <summary>
    /// 确保每日/每周周期重置已应用。宿主刷新面板时必须经由本服务触发，
    /// 不得直接调用 <c>ActivityState.TryDailyReset/TryWeeklyReset</c> 修改状态。
    /// </summary>
    public void EnsurePeriodReset()
    {
        var now = _clock.UtcNow;
        State.TryDailyReset(now);
        State.TryWeeklyReset(now);
    }

    /// <summary>完成任务/活动，增加活动积分。</summary>
    public void OnActivityCompleted(string activityId, int points)
    {
        var rec = State.Records.GetValueOrDefault(activityId);
        if (rec is null)
        {
            rec = new ActivityRecord(activityId);
            State.Records[activityId] = rec;
        }
        rec.CompletionCount++;
        State.DailyActivityPoints += points;
        State.WeeklyActivityPoints += points;
        State.TotalDailyPointsEarned += points;
        State.TotalWeeklyPointsEarned += points;
    }

    /// <summary>每日签到。</summary>
    public bool SignIn()
    {
        if (!State.TrySignIn(_clock.UtcNow)) return false;
        _session.Events.Publish(new ToastRequestedEvent(
            $"📅 签到成功！连续 {State.ConsecutiveSignInDays} 天"));
        return true;
    }

    /// <summary>获取签到奖励描述。</summary>
    public string GetSignInRewardDescription(int day)
    {
        return (day % 7) switch
        {
            0 => "稀有材料包 ×1",
            1 => "灵石 ×100",
            2 => "经验 ×500",
            3 => "强化石 ×5",
            4 => "灵石 ×200",
            5 => "丹药 ×2",
            _ => "神秘礼盒 ×1",
        };
    }
}
