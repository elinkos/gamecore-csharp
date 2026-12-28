using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;

namespace Game.Infrastructure.Online;

public sealed class HttpOnlineService : IOnlineService, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly HttpOnlineServiceOptions _options;
    private readonly IDiagnosticLogger _logger;
    private readonly IClock _clock;
    private readonly bool _ownsClient;
    private int _disposed;

    public HttpOnlineService(
        HttpOnlineServiceOptions options,
        IDiagnosticLogger? logger = null,
        IClock? clock = null)
        : this(CreateClient(ValidateAndNormalize(options)), options, logger, ownsClient: true, clock)
    {
    }

    public HttpOnlineService(
        HttpClient httpClient,
        HttpOnlineServiceOptions options,
        IDiagnosticLogger? logger = null,
        bool ownsClient = false,
        IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);
        _httpClient = httpClient;
        _options = options.Normalize();
        if (_options.Enabled)
        {
            ValidateTransportSecurity(_httpClient.BaseAddress, _options, nameof(options));
        }

        _logger = logger ?? NullDiagnosticLogger.Instance;
        _clock = clock ?? SystemClock.Instance;
        _ownsClient = ownsClient;
    }

    public async ValueTask<OnlineStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return OnlineStatus.Offline("Online service is disabled.");
        }

        try
        {
            using var response = await _httpClient.GetAsync("version", cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return BuildUnavailableStatus($"Online version request failed: {(int)response.StatusCode}.");
            }

            var version = await ReadJsonAsync<OnlineVersionResponse>(response, cancellationToken);
            return OnlineStatus.Online(
                "Online service is available.",
                version.ServerVersion,
                _clock.UtcNow);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online status request failed. {exception.Message}");
            return BuildUnavailableStatus(exception.Message);
        }
    }

    public async ValueTask<OnlineCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return OnlineCapabilities.Offline;
        }

        try
        {
            return await GetJsonAsync<OnlineCapabilities>("capabilities", cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online capabilities request failed. {exception.Message}");
            return OnlineCapabilities.Offline;
        }
    }

    public async ValueTask<OnlineContentManifest> GetManifestAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return OnlineContentManifest.Empty;
        }

        try
        {
            return await GetJsonAsync<OnlineContentManifest>("manifest", cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online manifest request failed. {exception.Message}");
            return OnlineContentManifest.Empty;
        }
    }

    public async ValueTask<OnlineAccountSession> GetAccountSessionAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        if (!_options.Enabled)
        {
            return OnlineAccountSession.Offline(guestId, _clock.UtcNow);
        }

        try
        {
            using var request = CreateSignedRequest(HttpMethod.Get, "account/session", guestId.Trim(), []);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.Warning($"Online account session request failed: {(int)response.StatusCode}.");
                return OnlineAccountSession.Offline(guestId, _clock.UtcNow);
            }

            return await ReadJsonAsync<OnlineAccountSession>(response, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online account session request failed. {exception.Message}");
            return OnlineAccountSession.Offline(guestId, _clock.UtcNow);
        }
    }

    public async ValueTask<OnlineBattleReportSubmissionResult> SubmitBattleReportAsync(
        string guestId,
        OnlineBattleReportPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(payload);
        if (!_options.Enabled)
        {
            return OnlineBattleReportSubmissionResult.Unavailable("Online service is disabled.");
        }

        try
        {
            var normalizedGuestId = guestId.Trim();
            var body = JsonSerializer.SerializeToUtf8Bytes(
                payload,
                GameInfrastructureJsonContext.PortableDefault.OnlineBattleReportPayload);
            using var request = CreateSignedRequest(HttpMethod.Post, "battle-reports", normalizedGuestId, body);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await BuildBattleReportFailureAsync(response, cancellationToken);
            }

            var receipt = await ReadJsonAsync<OnlineBattleReportReceipt>(response, cancellationToken);
            return OnlineBattleReportSubmissionResult.Submitted(receipt);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online battle report submission failed. {exception.Message}");
            return OnlineBattleReportSubmissionResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<IReadOnlyList<OnlineRewardGrant>> GetRewardsAsync(
        string guestId,
        string status = OnlineRewardStatuses.Pending,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        if (!_options.Enabled)
        {
            return [];
        }

        try
        {
            var normalizedGuestId = guestId.Trim();
            var normalizedStatus = string.IsNullOrWhiteSpace(status)
                ? OnlineRewardStatuses.Pending
                : status.Trim();
            using var request = CreateSignedRequest(
                HttpMethod.Get,
                $"rewards?status={Uri.EscapeDataString(normalizedStatus)}",
                normalizedGuestId,
                []);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.Warning($"Online rewards request failed: {(int)response.StatusCode}.");
                return [];
            }

            var payload = await ReadJsonAsync<OnlineRewardsResponse>(response, cancellationToken);
            return payload.Rewards;
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online rewards request failed. {exception.Message}");
            return [];
        }
    }

    public async ValueTask<OnlineRewardClaimResult> ClaimRewardAsync(
        string guestId,
        string rewardId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);

        if (!_options.Enabled)
        {
            return OnlineRewardClaimResult.Unavailable("Online service is disabled.");
        }

        try
        {
            var normalizedGuestId = guestId.Trim();
            using var request = CreateSignedRequest(
                HttpMethod.Post,
                $"rewards/{Uri.EscapeDataString(rewardId.Trim())}/claim",
                normalizedGuestId,
                []);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await BuildRewardClaimFailureAsync(response, cancellationToken);
            }

            var receipt = await ReadJsonAsync<OnlineRewardClaimReceipt>(response, cancellationToken);
            return OnlineRewardClaimResult.Claimed(receipt);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online reward claim failed. {exception.Message}");
            return OnlineRewardClaimResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<IReadOnlyList<OnlineCloudSaveMetadata>> GetCloudSavesAsync(
        string guestId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        if (!_options.Enabled)
        {
            return [];
        }

        try
        {
            using var request = CreateSignedRequest(HttpMethod.Get, "cloud-saves", guestId.Trim(), []);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.Warning($"Online cloud save list request failed: {(int)response.StatusCode}.");
                return [];
            }

            var payload = await ReadJsonAsync<OnlineCloudSaveListResponse>(response, cancellationToken);
            return payload.Saves;
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online cloud save list request failed. {exception.Message}");
            return [];
        }
    }

    public async ValueTask<OnlineCloudSaveUploadResult> UploadCloudSaveAsync(
        string guestId,
        OnlineCloudSavePayload payload,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(payload);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload.SlotId);
        if (!_options.Enabled)
        {
            return OnlineCloudSaveUploadResult.Unavailable("Online service is disabled.");
        }

        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(
                payload,
                GameInfrastructureJsonContext.PortableDefault.OnlineCloudSavePayload);
            using var request = CreateSignedRequest(
                HttpMethod.Put,
                $"cloud-saves/{Uri.EscapeDataString(payload.SlotId.Trim())}",
                guestId.Trim(),
                body);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return OnlineCloudSaveUploadResult.Unavailable(
                    BuildFailureMessage("Online cloud save upload", (int)response.StatusCode, null));
            }

            var metadata = await ReadJsonAsync<OnlineCloudSaveMetadata>(response, cancellationToken);
            return OnlineCloudSaveUploadResult.Uploaded(metadata);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online cloud save upload failed. {exception.Message}");
            return OnlineCloudSaveUploadResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<OnlineCloudSaveDownloadResult> DownloadCloudSaveAsync(
        string guestId,
        string slotId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(slotId);

        if (!_options.Enabled)
        {
            return OnlineCloudSaveDownloadResult.Unavailable("Online service is disabled.");
        }

        try
        {
            using var request = CreateSignedRequest(
                HttpMethod.Get,
                $"cloud-saves/{Uri.EscapeDataString(slotId.Trim())}",
                guestId.Trim(),
                []);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return OnlineCloudSaveDownloadResult.Unavailable(
                    BuildFailureMessage("Online cloud save download", (int)response.StatusCode, null));
            }

            return await ReadJsonAsync<OnlineCloudSaveDownloadResult>(response, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online cloud save download failed. {exception.Message}");
            return OnlineCloudSaveDownloadResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<OnlineLeaderboardSubmitResult> SubmitLeaderboardScoreAsync(
        string guestId,
        OnlineLeaderboardScoreSubmission submission,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        ArgumentNullException.ThrowIfNull(submission);
        ArgumentException.ThrowIfNullOrWhiteSpace(submission.BoardId);
        if (!_options.Enabled)
        {
            return OnlineLeaderboardSubmitResult.Unavailable("Online service is disabled.");
        }

        try
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(
                submission,
                GameInfrastructureJsonContext.PortableDefault.OnlineLeaderboardScoreSubmission);
            using var request = CreateSignedRequest(
                HttpMethod.Post,
                $"leaderboards/{Uri.EscapeDataString(submission.BoardId.Trim())}/scores",
                guestId.Trim(),
                body);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return OnlineLeaderboardSubmitResult.Unavailable(
                    BuildFailureMessage("Online leaderboard submission", (int)response.StatusCode, null));
            }

            var entry = await ReadJsonAsync<OnlineLeaderboardEntry>(response, cancellationToken);
            return OnlineLeaderboardSubmitResult.Submitted(entry);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online leaderboard submission failed. {exception.Message}");
            return OnlineLeaderboardSubmitResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<OnlineLeaderboardPage> GetLeaderboardAsync(
        string boardId,
        int limit = 50,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(boardId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (!_options.Enabled)
        {
            return OnlineLeaderboardPage.Empty(boardId, _clock.UtcNow);
        }

        try
        {
            var query = $"leaderboards/{Uri.EscapeDataString(boardId.Trim())}?limit={Math.Clamp(limit, 1, 100)}";
            if (!string.IsNullOrWhiteSpace(cursor))
            {
                query += $"&cursor={Uri.EscapeDataString(cursor.Trim())}";
            }

            return await GetJsonAsync<OnlineLeaderboardPage>(query, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online leaderboard request failed. {exception.Message}");
            return OnlineLeaderboardPage.Empty(boardId, _clock.UtcNow);
        }
    }

    public async ValueTask<OnlineMailbox> GetMailboxAsync(
        string guestId,
        string status = OnlineMailStatuses.Unread,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        if (!_options.Enabled)
        {
            return OnlineMailbox.EmptyAt(_clock.UtcNow);
        }

        try
        {
            var normalizedStatus = string.IsNullOrWhiteSpace(status)
                ? OnlineMailStatuses.Unread
                : status.Trim();
            using var request = CreateSignedRequest(
                HttpMethod.Get,
                $"mailbox?status={Uri.EscapeDataString(normalizedStatus)}",
                guestId.Trim(),
                []);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.Warning($"Online mailbox request failed: {(int)response.StatusCode}.");
                return OnlineMailbox.EmptyAt(_clock.UtcNow);
            }

            return await ReadJsonAsync<OnlineMailbox>(response, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online mailbox request failed. {exception.Message}");
            return OnlineMailbox.EmptyAt(_clock.UtcNow);
        }
    }

    public async ValueTask<OnlineMailActionResult> MarkMailReadAsync(
        string guestId,
        string mailId,
        CancellationToken cancellationToken = default)
    {
        if (!OnlineIdentityState.IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(mailId);

        if (!_options.Enabled)
        {
            return OnlineMailActionResult.Unavailable("Online service is disabled.");
        }

        try
        {
            using var request = CreateSignedRequest(
                HttpMethod.Post,
                $"mailbox/{Uri.EscapeDataString(mailId.Trim())}/read",
                guestId.Trim(),
                []);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return OnlineMailActionResult.Unavailable(
                    BuildFailureMessage("Online mail action", (int)response.StatusCode, null));
            }

            return await ReadJsonAsync<OnlineMailActionResult>(response, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online mail action failed. {exception.Message}");
            return OnlineMailActionResult.Unavailable(exception.Message);
        }
    }

    public async ValueTask<OnlineAnnouncementFeed> GetAnnouncementsAsync(
        string worldviewId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        if (!_options.Enabled)
        {
            return OnlineAnnouncementFeed.Empty(worldviewId, _clock.UtcNow);
        }

        try
        {
            var query = $"announcements?worldviewId={Uri.EscapeDataString(worldviewId.Trim())}";
            return await GetJsonAsync<OnlineAnnouncementFeed>(query, cancellationToken);
        }
        catch (Exception exception) when (IsRecoverable(exception, cancellationToken))
        {
            _logger.Warning($"Online announcements request failed. {exception.Message}");
            return OnlineAnnouncementFeed.Empty(worldviewId, _clock.UtcNow);
        }
    }

    private HttpRequestMessage CreateSignedRequest(
        HttpMethod method,
        string relativeUrl,
        string guestId,
        byte[] body)
    {
        var request = new HttpRequestMessage(method, relativeUrl);
        if (body.Length > 0)
        {
            var content = new ByteArrayContent(body);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Content = content;
        }

        request.Headers.TryAddWithoutValidation(_options.GuestIdHeader, guestId.Trim());
        AddSignatureHeaders(request, guestId.Trim(), body);
        return request;
    }

    private void AddSignatureHeaders(
        HttpRequestMessage request,
        string guestId,
        byte[] body)
    {
        var secret = _options.BattleReportSigningSecret;
        if (string.IsNullOrWhiteSpace(secret))
        {
            return;
        }

        var timestamp = _clock.UtcNow.ToUnixTimeSeconds();
        var timestampText = timestamp.ToString(CultureInfo.InvariantCulture);
        var pathAndQuery = ResolveCanonicalPathAndQuery(request.RequestUri, _httpClient.BaseAddress);
        var signature = CreateSignature(request.Method.Method, pathAndQuery, guestId, timestampText, body, secret);
        request.Headers.TryAddWithoutValidation(_options.BattleReportSignatureTimestampHeader, timestampText);
        request.Headers.TryAddWithoutValidation(_options.BattleReportSignatureHeader, signature);
    }

    private static string CreateSignature(
        string method,
        string pathAndQuery,
        string guestId,
        string timestampText,
        byte[] body,
        string secret)
    {
        var bodyHash = SHA256.HashData(body);
        var canonical = method.ToUpperInvariant()
            + "\n" + pathAndQuery
            + "\n" + guestId
            + "\n" + timestampText
            + "\n" + Convert.ToHexString(bodyHash).ToLowerInvariant();
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var signature = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        return "sha256=" + Convert.ToHexString(signature).ToLowerInvariant();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_ownsClient)
        {
            _httpClient.Dispose();
        }
    }

    private static HttpOnlineServiceOptions ValidateAndNormalize(HttpOnlineServiceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Normalize();
    }

    private static string ResolveCanonicalPathAndQuery(Uri? requestUri, Uri? baseAddress)
    {
        if (requestUri is null)
        {
            return "/";
        }

        if (requestUri.IsAbsoluteUri)
        {
            return requestUri.PathAndQuery;
        }

        if (baseAddress is not null && Uri.TryCreate(baseAddress, requestUri, out var combined))
        {
            return combined.PathAndQuery;
        }

        return "/" + requestUri.OriginalString.TrimStart('/');
    }

    private static void ValidateTransportSecurity(Uri? clientBaseAddress, HttpOnlineServiceOptions options, string paramName)
    {
        if (!options.RequireHttps)
        {
            return;
        }

        if (clientBaseAddress is not null && clientBaseAddress.IsAbsoluteUri)
        {
            ValidateHttpsUri(clientBaseAddress, paramName);
        }

        if (Uri.TryCreate(options.BaseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var optionsBaseUri))
        {
            ValidateHttpsUri(optionsBaseUri, paramName);
        }
    }

    private static void ValidateHttpsUri(Uri uri, string paramName)
    {
        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
        {
            throw new ArgumentException(
                $"Online BaseUrl must use HTTPS for non-loopback hosts when RequireHttps is enabled: '{uri}'.",
                paramName);
        }
    }

    private static HttpClient CreateClient(HttpOnlineServiceOptions options)
    {
        var baseUrl = options.BaseUrl.TrimEnd('/') + "/";
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"Online BaseUrl must be an absolute http/https URI: '{options.BaseUrl}'.", nameof(options));
        }

        if (options.Enabled && options.RequireHttps)
        {
            ValidateHttpsUri(baseUri, nameof(options));
        }

        return new()
        {
            BaseAddress = baseUri,
            Timeout = TimeSpan.FromMilliseconds(options.TimeoutMilliseconds),
        };
    }

    private async ValueTask<T> GetJsonAsync<T>(string relativeUrl, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(relativeUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await ReadJsonAsync<T>(response, cancellationToken);
    }

    private static async ValueTask<T> ReadJsonAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var typeInfo = GameInfrastructureInternalJsonContext.TryGetTypeInfo<T>()
            ?? throw new InvalidOperationException($"No AOT/source-generated JSON metadata registered for '{typeof(T).Name}'.");
        return await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken)
            ?? throw new InvalidOperationException($"Online response '{typeof(T).Name}' was empty.");
    }

    private static async ValueTask<OnlineBattleReportSubmissionResult> BuildBattleReportFailureAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var error = await TryReadJsonAsync<OnlineErrorResponse>(response, cancellationToken);
        var statusCode = (int)response.StatusCode;
        var message = BuildFailureMessage("Online battle report submission", statusCode, error?.Message);
        var errorCode = NormalizeErrorCode(error?.Error);

        if (IsPermanentBattleReportRejection(response.StatusCode, errorCode))
        {
            return OnlineBattleReportSubmissionResult.Rejected(
                errorCode!,
                string.IsNullOrWhiteSpace(error?.Message)
                    ? $"Online battle report submission rejected: {statusCode}."
                    : error.Message!.Trim());
        }

        if (!string.IsNullOrWhiteSpace(errorCode))
        {
            return OnlineBattleReportSubmissionResult.Unavailable($"{message} [{errorCode}]");
        }

        return OnlineBattleReportSubmissionResult.Unavailable(message);
    }

    private static async ValueTask<OnlineRewardClaimResult> BuildRewardClaimFailureAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var error = await TryReadJsonAsync<OnlineErrorResponse>(response, cancellationToken);
        var statusCode = (int)response.StatusCode;
        var message = BuildFailureMessage("Online reward claim", statusCode, error?.Message);
        var errorCode = NormalizeErrorCode(error?.Error);

        if (IsPermanentRewardClaimRejection(response.StatusCode, errorCode))
        {
            return OnlineRewardClaimResult.Rejected(
                errorCode!,
                string.IsNullOrWhiteSpace(error?.Message)
                    ? $"Online reward claim rejected: {statusCode}."
                    : error.Message!.Trim());
        }

        if (!string.IsNullOrWhiteSpace(errorCode))
        {
            return OnlineRewardClaimResult.Unavailable($"{message} [{errorCode}]");
        }

        return OnlineRewardClaimResult.Unavailable(message);
    }

    private static async ValueTask<T?> TryReadJsonAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var typeInfo = GameInfrastructureInternalJsonContext.TryGetTypeInfo<T>();
            if (typeInfo is null)
            {
                return null;
            }

            return await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsPermanentBattleReportRejection(HttpStatusCode statusCode, string? errorCode) =>
        (statusCode == HttpStatusCode.BadRequest &&
            errorCode is "invalid_guest" or "invalid_json" or "invalid_battle_report") ||
        (statusCode == HttpStatusCode.RequestEntityTooLarge &&
            errorCode is "battle_report_too_large") ||
        (statusCode == HttpStatusCode.Conflict &&
            errorCode is "battle_report_not_accepted") ||
        (statusCode == HttpStatusCode.Unauthorized &&
            errorCode is "invalid_signature");

    private static bool IsPermanentRewardClaimRejection(HttpStatusCode statusCode, string? errorCode) =>
        (statusCode == HttpStatusCode.BadRequest &&
            errorCode is "invalid_guest" or "invalid_reward") ||
        (statusCode == HttpStatusCode.NotFound &&
            errorCode is "reward_not_found") ||
        (statusCode == HttpStatusCode.Forbidden &&
            errorCode is "reward_forbidden") ||
        (statusCode == HttpStatusCode.Unauthorized &&
            errorCode is "invalid_signature");

    private static string? NormalizeErrorCode(string? errorCode)
    {
        if (string.IsNullOrWhiteSpace(errorCode))
        {
            return null;
        }

        return errorCode.Trim();
    }

    private static string BuildFailureMessage(string operation, int statusCode, string? detail)
    {
        var message = $"{operation} failed: {statusCode}.";
        return string.IsNullOrWhiteSpace(detail)
            ? message
            : $"{message} {detail.Trim()}";
    }

    private OnlineStatus BuildUnavailableStatus(string reason)
    {
        var message = _options.FallbackOffline
            ? $"Online unavailable, using offline mode. {reason}"
            : $"Online unavailable. {reason}";
        return OnlineStatus.Offline(message);
    }

    private static bool IsRecoverable(Exception exception, CancellationToken cancellationToken) =>
        exception is TaskCanceledException
            ? !cancellationToken.IsCancellationRequested
            : exception is HttpRequestException or JsonException or InvalidOperationException;

    internal sealed record OnlineVersionResponse(
        int SchemaVersion,
        string ServerVersion,
        string ContentVersion,
        string MinClientVersion,
        string WorldviewId);

    internal sealed record OnlineCloudSaveListResponse(
        int SchemaVersion,
        DateTimeOffset ServerTime,
        IReadOnlyList<OnlineCloudSaveMetadata> Saves);

    internal sealed record OnlineErrorResponse(
        string? Error,
        string? Message);
}
