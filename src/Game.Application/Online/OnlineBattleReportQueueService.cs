using Game.Core.Model;

namespace Game.Application;

public sealed record OnlineBattleReportQueueProcessResult(
    int SubmittedCount,
    int FailedCount,
    int RejectedCount,
    IReadOnlyList<OnlineBattleReportQueueEntry> Entries);

public sealed record OnlineBattleReportQueueSummary(
    int TotalCount,
    int PendingCount,
    int FailedCount,
    int RejectedCount,
    int SubmittedCount,
    int ProcessableCount,
    int WaitingRetryCount,
    DateTimeOffset? NextRetryAtUtc);

public sealed class OnlineBattleReportQueueService
{
    private readonly GameSession _session;
    private readonly Func<DateTimeOffset> _clock;

    public OnlineBattleReportQueueService(
        GameSession session,
        Func<DateTimeOffset> clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(clock);
        _session = session;
        // 时钟强制注入（E2 迁移完成）：outbox 重试/摘要时间一律来自装配方（GameSession.Clock 端口或测试固定钟），
        // 不再保留直读系统时间的回退（E2 豁免条目已移除）。
        _clock = clock;
    }

    private GameState State => _session.State;

    public OnlineBattleReportQueueSummary GetSummary(DateTimeOffset? now = null)
    {
        var entries = State.OnlineBattleReports.Entries;
        var retryPolicy = OnlineBattleReportRetryPolicy.FromConfig(_session.Config);
        var effectiveNow = now ?? _clock();
        var processableCount = 0;
        var waitingRetryCount = 0;
        DateTimeOffset? nextRetryAtUtc = null;

        foreach (var entry in entries)
        {
            if (entry.Status is not OnlineBattleReportQueueStatuses.Pending and not OnlineBattleReportQueueStatuses.Failed)
            {
                continue;
            }

            if (retryPolicy.IsEligible(entry, effectiveNow))
            {
                processableCount++;
                continue;
            }

            waitingRetryCount++;
            var retryAt = retryPolicy.GetNextEligibleAt(entry);
            if (retryAt is not null &&
                (nextRetryAtUtc is null || retryAt < nextRetryAtUtc))
            {
                nextRetryAtUtc = retryAt;
            }
        }

        return new OnlineBattleReportQueueSummary(
            entries.Count,
            entries.Count(static entry => entry.Status == OnlineBattleReportQueueStatuses.Pending),
            entries.Count(static entry => entry.Status == OnlineBattleReportQueueStatuses.Failed),
            entries.Count(static entry => entry.Status == OnlineBattleReportQueueStatuses.Rejected),
            entries.Count(static entry => entry.Status == OnlineBattleReportQueueStatuses.Submitted),
            processableCount,
            waitingRetryCount,
            nextRetryAtUtc);
    }

    public OnlineBattleReportQueueEntry Enqueue(string runId, string? activityId = null)
    {
        var report = _session.BattleReportService.GetReport(runId);
        var payload = _session.OnlineBattleReportPayloadBuilder.Build(report, activityId);
        var beforeCount = State.OnlineBattleReports.Entries.Count;
        var entry = State.OnlineBattleReports.Enqueue(report.RunId, activityId, payload.IdempotencyKey);
        if (State.OnlineBattleReports.Entries.Count != beforeCount)
        {
            _session.Events.Publish(new OnlineBattleReportQueueChangedEvent());
        }

        return entry;
    }

    public async ValueTask<OnlineBattleReportQueueProcessResult> ProcessPendingAsync(
        int? maxCount = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveMaxCount = maxCount ?? _session.Config.OnlineBattleReportSubmitBatchSize;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effectiveMaxCount);

        var now = _clock();
        var retryPolicy = OnlineBattleReportRetryPolicy.FromConfig(_session.Config);
        var entries = State.OnlineBattleReports.PendingEntries
            .Where(entry => retryPolicy.IsEligible(entry, now))
            .Take(effectiveMaxCount)
            .ToArray();
        var submitted = 0;
        var failed = 0;
        var rejected = 0;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var attemptedAtUtc = _clock();
            try
            {
                var payload = _session.OnlineBattleReportPayloadBuilder.Build(
                    entry.RunId,
                    entry.ActivityId);
                var result = await _session.OnlinePlatformService.SubmitBattleReportAsync(
                    _session.OnlineIdentity.GuestId,
                    payload,
                    cancellationToken);
                if (result.Accepted && result.Receipt is not null)
                {
                    State.OnlineBattleReports.MarkSubmitted(
                        entry.EntryNumber,
                        result.Receipt.AcceptedAt,
                        result.Duplicate);
                    submitted++;
                }
                else if (result.IsRejected)
                {
                    State.OnlineBattleReports.MarkRejected(
                        entry.EntryNumber,
                        attemptedAtUtc,
                        FormatSubmissionError(result));
                    rejected++;
                }
                else
                {
                    State.OnlineBattleReports.MarkFailed(
                        entry.EntryNumber,
                        attemptedAtUtc,
                        FormatSubmissionError(result));
                    failed++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                State.OnlineBattleReports.MarkFailed(entry.EntryNumber, attemptedAtUtc, exception.Message);
                failed++;
            }
        }

        if (entries.Length > 0)
        {
            _session.Events.Publish(new OnlineBattleReportQueueChangedEvent());
        }

        return new OnlineBattleReportQueueProcessResult(submitted, failed, rejected, entries);
    }

    private static string FormatSubmissionError(OnlineBattleReportSubmissionResult result)
    {
        var message = string.IsNullOrWhiteSpace(result.Message)
            ? "Online battle report submission failed."
            : result.Message.Trim();
        return string.IsNullOrWhiteSpace(result.ErrorCode)
            ? message
            : $"{result.ErrorCode.Trim()}: {message}";
    }
}
