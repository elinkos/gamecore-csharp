using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using Game.Application;
using Game.Core.Serialization;
using Game.Infrastructure.Online;

namespace Game.Tests;

public sealed class HttpOnlineServiceTests
{
    private const string GuestId = "guest_test00000001";

    [Fact]
    public async Task GetStatusAsync_ReturnsOnlineStatusFromVersionEndpoint()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["version"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "serverVersion": "0.1.0-test",
                  "contentVersion": "2026.06.test",
                  "minClientVersion": "0.1.0",
                  "worldviewId": "xianwu"
                }
                """),
        });

        var status = await service.GetStatusAsync();

        Assert.True(status.IsOnline);
        Assert.Equal("0.1.0-test", status.ServerVersion);
    }

    [Fact]
    public async Task GetCapabilitiesAsync_ParsesFeatureFlags()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["capabilities"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "worldviewId": "xianwu",
                  "features": [
                    {
                      "id": "seasonal_trial",
                      "displayName": "Seasonal Trial",
                      "enabled": true,
                      "requiresOnline": true
                    }
                  ]
                }
                """),
        });

        var capabilities = await service.GetCapabilitiesAsync();

        Assert.Equal("xianwu", capabilities.WorldviewId);
        var feature = Assert.Single(capabilities.Features);
        Assert.Equal("seasonal_trial", feature.Id);
        Assert.True(feature.Enabled);
    }

    [Fact]
    public async Task GetManifestAsync_ParsesActivities()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["manifest"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "contentVersion": "2026.06.test",
                  "minClientVersion": "0.1.0",
                  "worldviewId": "xianwu",
                  "activities": [
                    {
                      "id": "trial_sword_tomb",
                      "displayName": "Sword Tomb Trial",
                      "featureId": "seasonal_trial",
                      "worldviewId": "xianwu",
                      "requiresOnline": true
                    }
                  ]
                }
                """),
        });

        var manifest = await service.GetManifestAsync();

        Assert.Equal("2026.06.test", manifest.ContentVersion);
        var activity = Assert.Single(manifest.Activities);
        Assert.Equal("trial_sword_tomb", activity.Id);
        Assert.Equal("xianwu", activity.WorldviewId);
    }

    [Fact]
    public async Task FailedRequests_ReturnOfflineSafeData()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["version"] = new(HttpStatusCode.InternalServerError),
            ["capabilities"] = new(HttpStatusCode.InternalServerError),
            ["manifest"] = new(HttpStatusCode.InternalServerError),
        });

        var status = await service.GetStatusAsync();
        var capabilities = await service.GetCapabilitiesAsync();
        var manifest = await service.GetManifestAsync();

        Assert.False(status.IsOnline);
        Assert.Empty(capabilities.Features);
        Assert.Empty(manifest.Activities);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_PostsPayloadAndParsesReceipt()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = JsonResponse("""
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
                """),
        });
        var service = CreateService(handler);

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.True(result.Accepted);
        Assert.False(result.Duplicate);
        Assert.Equal(OnlineBattleReportSubmissionStatuses.Submitted, result.Status);
        Assert.False(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.NotNull(result.Receipt);
        Assert.Equal(GuestId, result.Receipt!.GuestId);
        Assert.Equal("xianwu:battle:battle_run_00000001", result.Receipt!.IdempotencyKey);
        Assert.Equal("battle_run_00000001", result.Receipt.RunId);
        Assert.Equal(["battle-reports"], handler.Requests);
        Assert.Equal([GuestId], handler.GuestIds);
        Assert.Equal([null], handler.SignatureTimestamps);
        Assert.Equal([null], handler.Signatures);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_AddsSignatureWhenSecretIsConfigured()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = JsonResponse("""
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
                """),
        });
        var service = CreateService(handler, "test-secret");

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.True(result.Accepted);
        var body = Assert.Single(handler.RequestBodies);
        var timestamp = Assert.Single(handler.SignatureTimestamps);
        var signature = Assert.Single(handler.Signatures);
        Assert.False(string.IsNullOrWhiteSpace(timestamp));
        Assert.Equal(SignRequest("POST", "/battle-reports", GuestId, timestamp!, body, "test-secret"), signature);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_ReturnsRejectedOnInvalidSignature()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = JsonResponse("""
                {
                  "error": "invalid_signature",
                  "message": "Battle report signature is invalid."
                }
                """, HttpStatusCode.Unauthorized),
        }, "wrong-secret");

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.False(result.Accepted);
        Assert.Equal(OnlineBattleReportSubmissionStatuses.Rejected, result.Status);
        Assert.True(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal("invalid_signature", result.ErrorCode);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_ReturnsUnavailableOnServerFailure()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = new(HttpStatusCode.InternalServerError),
        });

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.False(result.Accepted);
        Assert.Equal(OnlineBattleReportSubmissionStatuses.Unavailable, result.Status);
        Assert.False(result.IsRejected);
        Assert.True(result.IsRetryableFailure);
        Assert.Null(result.Receipt);
        Assert.Contains("500", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_ReturnsRejectedOnBattleReportValidationError()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = JsonResponse("""
                {
                  "error": "invalid_battle_report",
                  "message": "Session.CommandCount must match CommandTrace length"
                }
                """, HttpStatusCode.BadRequest),
        });

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.False(result.Accepted);
        Assert.Equal(OnlineBattleReportSubmissionStatuses.Rejected, result.Status);
        Assert.True(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal("invalid_battle_report", result.ErrorCode);
        Assert.Null(result.Receipt);
        Assert.Contains("CommandCount", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubmitBattleReportAsync_ReturnsRejectedWhenActivityDoesNotAcceptReport()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["battle-reports"] = JsonResponse("""
                {
                  "error": "battle_report_not_accepted",
                  "message": "activity \"trial_sword_tomb\" has ended"
                }
                """, HttpStatusCode.Conflict),
        });

        var result = await service.SubmitBattleReportAsync(GuestId, CreatePayload());

        Assert.False(result.Accepted);
        Assert.Equal(OnlineBattleReportSubmissionStatuses.Rejected, result.Status);
        Assert.True(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal("battle_report_not_accepted", result.ErrorCode);
        Assert.Contains("has ended", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetRewardsAsync_ParsesPendingRewards()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["rewards?status=pending"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "serverTime": "2026-06-09T12:00:00Z",
                  "rewards": [
                    {
                      "rewardId": "reward_001",
                      "guestId": "guest_test00000001",
                      "idempotencyKey": "xianwu:activity:trial_sword_tomb:battle:battle_run_00000001",
                      "runId": "battle_run_00000001",
                      "battleId": "battle_gate",
                      "activityId": "trial_sword_tomb",
                      "worldviewId": "xianwu",
                      "outcome": "win",
                      "status": "pending",
                      "createdAt": "2026-06-09T12:00:00Z",
                      "rewards": [
                        { "type": "currency", "contentId": "silver", "quantity": 500 },
                        { "type": "item", "contentId": "small_pill", "quantity": 1 }
                      ]
                    }
                  ]
                }
                """),
        });
        var service = CreateService(handler);

        var rewards = await service.GetRewardsAsync(GuestId);

        var reward = Assert.Single(rewards);
        Assert.Equal("reward_001", reward.RewardId);
        Assert.Equal("trial_sword_tomb", reward.ActivityId);
        Assert.Equal(OnlineRewardStatuses.Pending, reward.Status);
        Assert.Equal(2, reward.Rewards.Count);
        Assert.Equal(["rewards?status=pending"], handler.Requests);
        Assert.Equal([GuestId], handler.GuestIds);
    }

    [Fact]
    public async Task GetRewardsAsync_AddsSignatureWhenSecretIsConfigured()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["rewards?status=pending"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "serverTime": "2026-06-09T12:00:00Z",
                  "rewards": []
                }
                """),
        });
        var service = CreateService(handler, "test-secret");

        var rewards = await service.GetRewardsAsync(GuestId);

        Assert.Empty(rewards);
        var timestamp = Assert.Single(handler.SignatureTimestamps);
        var signature = Assert.Single(handler.Signatures);
        Assert.False(string.IsNullOrWhiteSpace(timestamp));
        Assert.Equal(SignRequest("GET", "/rewards?status=pending", GuestId, timestamp!, string.Empty, "test-secret"), signature);
    }

    [Fact]
    public async Task ClaimRewardAsync_PostsRewardIdAndParsesReceipt()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["rewards/reward_001/claim"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "rewardId": "reward_001",
                  "guestId": "guest_test00000001",
                  "idempotencyKey": "xianwu:activity:trial_sword_tomb:battle:battle_run_00000001",
                  "runId": "battle_run_00000001",
                  "battleId": "battle_gate",
                  "activityId": "trial_sword_tomb",
                  "worldviewId": "xianwu",
                  "outcome": "win",
                  "claimedAt": "2026-06-09T12:01:00Z",
                  "duplicate": false,
                  "rewards": [
                    { "type": "currency", "contentId": "silver", "quantity": 500 }
                  ]
                }
                """),
        });
        var service = CreateService(handler);

        var result = await service.ClaimRewardAsync(GuestId, "reward_001");

        Assert.True(result.Success);
        Assert.False(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.NotNull(result.Receipt);
        Assert.Equal("reward_001", result.Receipt!.RewardId);
        Assert.Single(result.Receipt.Rewards);
        Assert.Equal(["rewards/reward_001/claim"], handler.Requests);
        Assert.Equal([GuestId], handler.GuestIds);
    }

    [Fact]
    public async Task ClaimRewardAsync_ReturnsRejectedForPermanentRewardErrors()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["rewards/reward_missing/claim"] = JsonResponse("""
                {
                  "error": "reward_not_found",
                  "message": "Online reward was not found."
                }
                """, HttpStatusCode.NotFound),
        });

        var result = await service.ClaimRewardAsync(GuestId, "reward_missing");

        Assert.False(result.Success);
        Assert.Equal(OnlineRewardClaimStatuses.Rejected, result.Status);
        Assert.True(result.IsRejected);
        Assert.False(result.IsRetryableFailure);
        Assert.Equal("reward_not_found", result.ErrorCode);
    }

    [Fact]
    public async Task ClaimRewardAsync_ReturnsUnavailableOnServerFailure()
    {
        var service = CreateService(new Dictionary<string, HttpResponseMessage>
        {
            ["rewards/reward_001/claim"] = new(HttpStatusCode.InternalServerError),
        });

        var result = await service.ClaimRewardAsync(GuestId, "reward_001");

        Assert.False(result.Success);
        Assert.Equal(OnlineRewardClaimStatuses.Unavailable, result.Status);
        Assert.False(result.IsRejected);
        Assert.True(result.IsRetryableFailure);
        Assert.Contains("Online reward claim failed", result.Message, StringComparison.Ordinal);
        Assert.Contains("500", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetAccountSessionAsync_UsesSignedGuestRequest()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["account/session"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "guestId": "guest_test00000001",
                  "accountId": "guest_test00000001",
                  "displayName": "Test Guest",
                  "isGuest": true,
                  "serverTime": "2026-06-19T08:00:00Z",
                  "roles": ["guest"]
                }
                """),
        });
        var service = CreateService(handler, "test-secret");

        var session = await service.GetAccountSessionAsync(GuestId);

        Assert.Equal(GuestId, session.GuestId);
        Assert.Equal("Test Guest", session.DisplayName);
        Assert.Equal(["account/session"], handler.Requests);
        Assert.Equal([GuestId], handler.GuestIds);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(handler.SignatureTimestamps)));
    }

    [Fact]
    public async Task CloudSaveEndpoints_MapToStableHttpRoutes()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["cloud-saves"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "serverTime": "2026-06-19T08:00:00Z",
                  "saves": [
                    {
                      "schemaVersion": 1,
                      "slotId": "slot_1",
                      "displayName": "Slot 1",
                      "worldviewId": "xianwu",
                      "saveVersion": 35,
                      "revision": 3,
                      "contentHash": "abc",
                      "sizeBytes": 12,
                      "updatedAt": "2026-06-19T08:00:00Z"
                    }
                  ]
                }
                """),
            ["cloud-saves/slot_1"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "slotId": "slot_1",
                  "displayName": "Slot 1",
                  "worldviewId": "xianwu",
                  "saveVersion": 35,
                  "revision": 4,
                  "contentHash": "def",
                  "sizeBytes": 14,
                  "updatedAt": "2026-06-19T08:01:00Z"
                }
                """),
        });
        var service = CreateService(handler);
        var payload = new OnlineCloudSavePayload
        {
            SlotId = "slot_1",
            DisplayName = "Slot 1",
            WorldviewId = "xianwu",
            SaveVersion = 35,
            BaseRevision = 3,
            ContentHash = "def",
            SaveJson = """{"Version":35}""",
        };

        var saves = await service.GetCloudSavesAsync(GuestId);
        var upload = await service.UploadCloudSaveAsync(GuestId, payload);

        Assert.Single(saves);
        Assert.True(upload.Success);
        Assert.Equal(4, upload.Metadata!.Revision);
        Assert.Equal(["cloud-saves", "cloud-saves/slot_1"], handler.Requests);
        Assert.Equal([GuestId, GuestId], handler.GuestIds);
        Assert.Contains("slot_1", Assert.Single(handler.RequestBodies), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DownloadCloudSaveAsync_ParsesSavePayload()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["cloud-saves/slot_1"] = JsonResponse("""
                {
                  "success": true,
                  "status": "downloaded",
                  "message": "Cloud save downloaded.",
                  "metadata": {
                    "schemaVersion": 1,
                    "slotId": "slot_1",
                    "displayName": "Slot 1",
                    "worldviewId": "xianwu",
                    "saveVersion": 35,
                    "revision": 4,
                    "contentHash": "def",
                    "sizeBytes": 14,
                    "updatedAt": "2026-06-19T08:01:00Z"
                  },
                  "saveJson": "{\"Version\":35}"
                }
                """),
        });
        var service = CreateService(handler);

        var result = await service.DownloadCloudSaveAsync(GuestId, "slot_1");

        Assert.True(result.Success);
        Assert.Equal(OnlineCloudSaveStatuses.Downloaded, result.Status);
        Assert.Equal("slot_1", result.Metadata!.SlotId);
        Assert.Contains("Version", result.SaveJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LeaderboardMailboxAndAnnouncements_MapToStableHttpRoutes()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>
        {
            ["leaderboards/tower_depth/scores"] = JsonResponse("""
                {
                  "rank": 1,
                  "guestId": "guest_test00000001",
                  "displayName": "Hero",
                  "score": 999,
                  "worldviewId": "xianwu",
                  "submittedAt": "2026-06-19T08:00:00Z",
                  "metadata": {}
                }
                """),
            ["leaderboards/tower_depth?limit=5&cursor=next"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "boardId": "tower_depth",
                  "serverTime": "2026-06-19T08:00:00Z",
                  "entries": [],
                  "nextCursor": null,
                  "hasMore": false
                }
                """),
            ["mailbox?status=all"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "serverTime": "2026-06-19T08:00:00Z",
                  "messages": []
                }
                """),
            ["mailbox/mail_1/read"] = JsonResponse("""
                {
                  "success": true,
                  "status": "completed",
                  "message": "Mail action completed.",
                  "mailId": "mail_1"
                }
                """),
            ["announcements?worldviewId=xianwu"] = JsonResponse("""
                {
                  "schemaVersion": 1,
                  "worldviewId": "xianwu",
                  "serverTime": "2026-06-19T08:00:00Z",
                  "announcements": []
                }
                """),
        });
        var service = CreateService(handler);

        var submit = await service.SubmitLeaderboardScoreAsync(GuestId, new OnlineLeaderboardScoreSubmission
        {
            BoardId = "tower_depth",
            WorldviewId = "xianwu",
            Score = 999,
            DisplayName = "Hero",
        });
        var page = await service.GetLeaderboardAsync("tower_depth", limit: 5, cursor: "next");
        var mailbox = await service.GetMailboxAsync(GuestId, OnlineMailStatuses.All);
        var mailAction = await service.MarkMailReadAsync(GuestId, "mail_1");
        var announcements = await service.GetAnnouncementsAsync("xianwu");

        Assert.True(submit.Success);
        Assert.Equal("tower_depth", page.BoardId);
        Assert.Empty(mailbox.Messages);
        Assert.True(mailAction.Success);
        Assert.Equal("xianwu", announcements.WorldviewId);
        Assert.Equal(
            [
                "leaderboards/tower_depth/scores",
                "leaderboards/tower_depth?limit=5&cursor=next",
                "mailbox?status=all",
                "mailbox/mail_1/read",
                "announcements?worldviewId=xianwu",
            ],
            handler.Requests);
        Assert.Equal([GuestId, null, GuestId, GuestId, null], handler.GuestIds);
    }

    [Fact]
    public async Task DisabledService_DoesNotCallHttpClient()
    {
        var handler = new FakeHttpMessageHandler(new Dictionary<string, HttpResponseMessage>());
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost/"),
        };
        var service = new HttpOnlineService(
            client,
            HttpOnlineServiceOptions.Disabled,
            ownsClient: true);

        var status = await service.GetStatusAsync();
        var capabilities = await service.GetCapabilitiesAsync();
        var manifest = await service.GetManifestAsync();
        var submission = await service.SubmitBattleReportAsync(GuestId, CreatePayload());
        var rewards = await service.GetRewardsAsync(GuestId);
        var claim = await service.ClaimRewardAsync(GuestId, "reward_001");
        var account = await service.GetAccountSessionAsync(GuestId);
        var cloudSaves = await service.GetCloudSavesAsync(GuestId);
        var cloudUpload = await service.UploadCloudSaveAsync(GuestId, new OnlineCloudSavePayload
        {
            SlotId = "slot_1",
            SaveJson = "{}",
        });
        var cloudDownload = await service.DownloadCloudSaveAsync(GuestId, "slot_1");
        var leaderboardSubmit = await service.SubmitLeaderboardScoreAsync(GuestId, new OnlineLeaderboardScoreSubmission
        {
            BoardId = "tower_depth",
        });
        var leaderboard = await service.GetLeaderboardAsync("tower_depth");
        var mailbox = await service.GetMailboxAsync(GuestId);
        var mailAction = await service.MarkMailReadAsync(GuestId, "mail_1");
        var announcements = await service.GetAnnouncementsAsync("xianwu");

        Assert.False(status.IsOnline);
        Assert.Empty(capabilities.Features);
        Assert.Empty(manifest.Activities);
        Assert.False(submission.Accepted);
        Assert.True(submission.IsRetryableFailure);
        Assert.Empty(rewards);
        Assert.False(claim.Success);
        Assert.True(claim.IsRetryableFailure);
        Assert.Equal(GuestId, account.GuestId);
        Assert.Empty(cloudSaves);
        Assert.False(cloudUpload.Success);
        Assert.False(cloudDownload.Success);
        Assert.False(leaderboardSubmit.Success);
        Assert.Empty(leaderboard.Entries);
        Assert.Empty(mailbox.Messages);
        Assert.False(mailAction.Success);
        Assert.Empty(announcements.Announcements);
        Assert.Empty(handler.Requests);
    }

    private static HttpOnlineService CreateService(
        IReadOnlyDictionary<string, HttpResponseMessage> responses,
        string battleReportSigningSecret = "")
    {
        return CreateService(new FakeHttpMessageHandler(responses), battleReportSigningSecret);
    }

    private static HttpOnlineService CreateService(
        FakeHttpMessageHandler handler,
        string battleReportSigningSecret = "")
    {
        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://localhost/"),
        };
        return new HttpOnlineService(
            client,
            new HttpOnlineServiceOptions(
                Enabled: true,
                BaseUrl: "http://localhost",
                TimeoutMilliseconds: 3000,
                FallbackOffline: true,
                BattleReportSigningSecret: battleReportSigningSecret),
            ownsClient: true);
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode statusCode = HttpStatusCode.OK) =>
        new(statusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };

    private static OnlineBattleReportPayload CreatePayload() =>
        new()
        {
            IdempotencyKey = "xianwu:battle:battle_run_00000001",
            RunId = "battle_run_00000001",
            BattleId = "battle_gate",
            PayloadSource = OnlineBattleReportPayloadSources.Local,
            WorldviewId = "xianwu",
            Outcome = "win",
            BattleSource = "ordinary",
            EntryNumbers = [1],
        };

    [Fact]
    public void HttpOnlineService_V2SignatureBindsMethodAndPath_AndRejectsNonLoopbackHttp()
    {
        var sigA = SignRequest("GET", "/rewards?status=pending", GuestId, "1700000000", string.Empty, "k");
        var sigB = SignRequest("POST", "/rewards/1/claim", GuestId, "1700000000", string.Empty, "k");
        Assert.NotEqual(sigA, sigB);

        Assert.Throws<ArgumentException>(() =>
            new HttpOnlineService(new HttpOnlineServiceOptions(
                Enabled: true,
                BaseUrl: "http://example.com/api",
                TimeoutMilliseconds: 3000,
                FallbackOffline: true,
                BattleReportSigningSecret: "k")));

        // 注入 HttpClient 重载同样必须拒绝非回环 HTTP
        using var insecureClient = new HttpClient { BaseAddress = new Uri("http://example.com/api/") };
        Assert.Throws<ArgumentException>(() =>
            new HttpOnlineService(
                insecureClient,
                new HttpOnlineServiceOptions(
                    Enabled: true,
                    BaseUrl: "https://example.com/api",
                    TimeoutMilliseconds: 3000,
                    FallbackOffline: true,
                    BattleReportSigningSecret: "k")));

        // Disabled 配置不应因 BaseUrl 为 HTTP 而提前抛错
        using var disabledSvc = new HttpOnlineService(new HttpOnlineServiceOptions(
            Enabled: false,
            BaseUrl: "http://example.com/api",
            TimeoutMilliseconds: 3000,
            FallbackOffline: true,
            BattleReportSigningSecret: string.Empty));
        Assert.NotNull(disabledSvc);

        // GmtoolTaskClient 拒绝非回环 HTTP
        using var gmClient = new HttpClient();
        Assert.Throws<ArgumentException>(() =>
            new GmtoolTaskClient(gmClient, new GmtoolTaskClientOptions("http://gm.example.com", "secret")));
    }

    [Fact]
    public async Task HttpOnlineService_V2SignatureIncludesBaseAddressPathPrefix()
    {
        var capturedPath = string.Empty;
        var capturedSig = string.Empty;
        var capturedTs = string.Empty;
        var clock = new FixedTestClock(DateTimeOffset.FromUnixTimeSeconds(1700000000));
        using var handler = new CapturingHttpMessageHandler(req =>
        {
            capturedPath = req.RequestUri!.PathAndQuery;
            capturedSig = req.Headers.GetValues(HttpOnlineServiceOptions.DefaultBattleReportSignatureHeader).Single();
            capturedTs = req.Headers.GetValues(HttpOnlineServiceOptions.DefaultBattleReportSignatureTimestampHeader).Single();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"schemaVersion\":1,\"rewardId\":\"r1\",\"status\":\"claimed\",\"message\":\"ok\"}",
                    Encoding.UTF8,
                    "application/json"),
            };
        });
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://example.com/api/") };
        using var service = new HttpOnlineService(
            client,
            new HttpOnlineServiceOptions(
                Enabled: true,
                BaseUrl: "https://example.com/api",
                TimeoutMilliseconds: 3000,
                FallbackOffline: true,
                BattleReportSigningSecret: "k"),
            clock: clock);

        var result = await service.ClaimRewardAsync(GuestId, "r1");
        Assert.NotNull(result);
        Assert.Equal("/api/rewards/r1/claim", capturedPath);
        Assert.Equal("1700000000", capturedTs);
        Assert.Equal(SignRequest("POST", "/api/rewards/r1/claim", GuestId, "1700000000", string.Empty, "k"), capturedSig);
    }

    private sealed class CapturingHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class FixedTestClock(DateTimeOffset utcNow) : Game.Foundation.Abstractions.IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private static string SignRequest(
        string method,
        string pathAndQuery,
        string guestId,
        string timestamp,
        string body,
        string secret)
    {
        var bodyHash = SHA256.HashData(Encoding.UTF8.GetBytes(body));
        var canonical = method.ToUpperInvariant()
            + "\n" + pathAndQuery
            + "\n" + guestId
            + "\n" + timestamp
            + "\n" + Convert.ToHexString(bodyHash).ToLowerInvariant();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private sealed class FakeHttpMessageHandler(
        IReadOnlyDictionary<string, HttpResponseMessage> responses) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];
        public List<string?> GuestIds { get; } = [];
        public List<string?> SignatureTimestamps { get; } = [];
        public List<string?> Signatures { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var key = request.RequestUri?.PathAndQuery.TrimStart('/') ?? string.Empty;
            Requests.Add(key);
            GuestIds.Add(request.Headers.TryGetValues("X-GameCore-Guest-Id", out var guestIds)
                ? guestIds.FirstOrDefault()
                : null);
            SignatureTimestamps.Add(request.Headers.TryGetValues("X-GameCore-Signature-Timestamp", out var timestamps)
                ? timestamps.FirstOrDefault()
                : null);
            Signatures.Add(request.Headers.TryGetValues("X-GameCore-Signature", out var signatures)
                ? signatures.FirstOrDefault()
                : null);
            if (request.Content is not null)
            {
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            return responses.TryGetValue(key, out var response)
                ? response
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
