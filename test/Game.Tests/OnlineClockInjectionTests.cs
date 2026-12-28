using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using Game.Application;
using Game.Infrastructure.Online;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 系统时间边界（规则组 J）的行为级覆盖：
/// 协议 DTO 必须是纯数据（默认时间戳为零值，不在属性初始化器里读时钟）；
/// 真正的“当前时间”由服务经注入的 <see cref="Game.Foundation.Abstractions.IClock"/> 显式赋值。
/// </summary>
public sealed class OnlineClockInjectionTests
{
    private const string GuestId = "guest_test00000001";

    [Fact]
    public void OnlineDtos_DefaultTimestamps_AreZero_NotNow()
    {
        // 纯数据契约：默认值不得随时间变化（旧实现会把“构造这一刻”塞进默认值）。
        Assert.Equal(default, new OnlineAccountSession().ServerTime);
        Assert.Equal(default, OnlineAccountSession.Offline(GuestId).ServerTime);
        Assert.Equal(default, new OnlineCloudSavePayload().ClientTime);
        Assert.Equal(default, new OnlineLeaderboardScoreSubmission().ClientTime);
        Assert.Equal(default, new OnlineLeaderboardPage().ServerTime);
        Assert.Equal(default, new OnlineMailbox().ServerTime);
        Assert.Equal(default, OnlineMailbox.Empty.ServerTime);
        Assert.Equal(default, new OnlineAnnouncementFeed().ServerTime);
    }

    [Fact]
    public async Task HttpOnlineService_AssignsTimestampsFromInjectedClock()
    {
        var instant = new DateTimeOffset(2026, 6, 9, 12, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(instant);
        var handler = new CapturingHandler();

        using var service = new HttpOnlineService(
            new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") },
            new HttpOnlineServiceOptions(
                Enabled: true,
                BaseUrl: "http://localhost",
                TimeoutMilliseconds: 3000,
                FallbackOffline: true,
                BattleReportSigningSecret: "test-secret"),
            ownsClient: true,
            clock: clock);

        var status = await service.GetStatusAsync();
        Assert.Equal(instant, status.ServerTime);

        var submission = await service.SubmitBattleReportAsync(GuestId, new OnlineBattleReportPayload
        {
            IdempotencyKey = "xianwu:battle:battle_run_00000001",
            RunId = "battle_run_00000001",
            BattleId = "battle_gate",
            PayloadSource = OnlineBattleReportPayloadSources.Local,
            WorldviewId = "xianwu",
            Outcome = "win",
            BattleSource = "ordinary",
            EntryNumbers = [1],
        });

        Assert.True(submission.Accepted);
        Assert.Equal(
            instant.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            handler.SignatureTimestamp);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? SignatureTimestamp { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            if (!string.Equals(path, "version", StringComparison.Ordinal))
            {
                SignatureTimestamp = request.Headers.TryGetValues("X-GameCore-Signature-Timestamp", out var values)
                    ? values.FirstOrDefault()
                    : null;
            }

            var json = string.Equals(path, "version", StringComparison.Ordinal)
                ? """{"schemaVersion":1,"serverVersion":"1.0.0"}"""
                : """
                  {
                    "schemaVersion": 1,
                    "guestId": "guest_test00000001",
                    "idempotencyKey": "xianwu:battle:battle_run_00000001",
                    "runId": "battle_run_00000001",
                    "battleId": "battle_gate",
                    "worldviewId": "xianwu",
                    "outcome": "win",
                    "acceptedAt": "2026-06-09T12:00:00Z",
                    "duplicate": false
                  }
                  """;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }
}
