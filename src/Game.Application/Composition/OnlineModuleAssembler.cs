namespace Game.Application.Composition;

public sealed record OnlineModule(
    OnlinePlatformService Platform,
    OnlineIdentityService Identity,
    OnlineBattleReportPayloadBuilder BattleReportPayloadBuilder,
    OnlineBattleReportQueueService BattleReportQueue,
    OnlineRewardService Rewards,
    OnlineAccountService Account,
    OnlineCloudSaveService CloudSaves,
    OnlineLeaderboardService Leaderboard,
    OnlineMailboxService Mailbox,
    OnlineAnnouncementService Announcements,
    OnlineQuestService Quests);

public static class OnlineModuleAssembler
{
    public static OnlineModule Create(
        GameSession session,
        IOnlineService? onlineService)
    {
        ArgumentNullException.ThrowIfNull(session);
        var platform = new OnlinePlatformService(onlineService ?? NullOnlineService.Instance, session.Clock);
        // 时钟端口收敛（roadmap Step 3 E2 清单的 outbox 项）：重试窗口经会话时钟驱动，可测试。
        return new OnlineModule(
            platform,
            new OnlineIdentityService(session),
            new OnlineBattleReportPayloadBuilder(session),
            new OnlineBattleReportQueueService(session, () => session.Clock.UtcNow),
            new OnlineRewardService(session),
            new OnlineAccountService(session),
            new OnlineCloudSaveService(session),
            new OnlineLeaderboardService(session),
            new OnlineMailboxService(session),
            new OnlineAnnouncementService(session),
            new OnlineQuestService(session));
    }
}
