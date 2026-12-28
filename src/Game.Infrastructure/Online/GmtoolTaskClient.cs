using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Game.Application;

namespace Game.Infrastructure.Online;

public sealed record GmtoolTaskClientOptions(string BaseUrl, string AccessToken)
{
    public bool RequireHttps { get; init; } = true;
    public int TimeoutMilliseconds { get; init; } = 10000;

    public GmtoolTaskClientOptions Normalize() => this with
    {
        BaseUrl = string.IsNullOrWhiteSpace(BaseUrl) ? "http://127.0.0.1:8080" : BaseUrl.Trim().TrimEnd('/'),
        AccessToken = AccessToken?.Trim() ?? string.Empty,
        TimeoutMilliseconds = Math.Clamp(TimeoutMilliseconds, 500, 120000),
    };
}

public sealed class GmtoolTaskClient
{
    private readonly HttpClient _httpClient;
    private readonly GmtoolTaskClientOptions _options;

    public GmtoolTaskClient(HttpClient httpClient, GmtoolTaskClientOptions options)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = (options ?? throw new ArgumentNullException(nameof(options))).Normalize();
        if (!Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"Gmtool BaseUrl must be an absolute http/https URI: '{_options.BaseUrl}'.", nameof(options));
        }

        if (_options.RequireHttps && baseUri.Scheme == Uri.UriSchemeHttp && !baseUri.IsLoopback)
        {
            throw new ArgumentException(
                $"Gmtool BaseUrl must use HTTPS for non-loopback hosts when RequireHttps is enabled: '{_options.BaseUrl}'.",
                nameof(options));
        }
    }

    public async ValueTask<GmtoolTaskPage> ListTasksAsync(
        string? category = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        if (page < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "Page must be >= 1.");
        }

        if (pageSize is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "PageSize must be in [1, 1000].");
        }
        var query = $"page={page}&page_size={pageSize}";
        if (!string.IsNullOrWhiteSpace(category))
        {
            query += $"&category={Uri.EscapeDataString(category.Trim())}";
        }

        var envelope = await SendAsync(
            HttpMethod.Get,
            $"/api/v1/activities/tasks?{query}",
            responseTypeInfo: GmtoolJsonContext.WebDefault.GmtoolPageEnvelopeGmtoolTaskDto,
            cancellationToken);
        return new GmtoolTaskPage(
            envelope.Data?.Items?.Select(ToTask).ToArray() ?? [],
            envelope.Data?.Total ?? 0,
            envelope.Data?.Page ?? page,
            envelope.Data?.PageSize ?? pageSize);
    }

    public async ValueTask<IReadOnlyList<GmtoolTaskProgress>> GetProgressAsync(
        CancellationToken cancellationToken = default)
    {
        var envelope = await SendAsync(
            HttpMethod.Get,
            "/api/v1/activities/tasks/progress",
            responseTypeInfo: GmtoolJsonContext.WebDefault.GmtoolEnvelopeIReadOnlyListGmtoolTaskProgressDto,
            cancellationToken);
        return envelope.Data?.Select(ToProgress).ToArray() ?? [];
    }

    public async ValueTask<GmtoolEventResult> TriggerEventAsync(
        string eventName,
        IReadOnlyDictionary<string, object?>? data = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        var request = new GmtoolTriggerEventRequest(
            eventName.Trim(),
            ConvertPayloadDictionary(data));
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/v1/activities/event/trigger",
            request,
            GmtoolJsonContext.WebDefault.GmtoolTriggerEventRequest,
            GmtoolJsonContext.WebDefault.GmtoolEnvelopeJsonElement,
            cancellationToken);
        return new GmtoolEventResult(response.Code == 0, response.Message);
    }

    public async ValueTask<GmtoolClaimResult> ClaimTaskRewardAsync(
        string taskId,
        string? cycleKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(taskId);
        var request = new GmtoolClaimTaskRequest(taskId.Trim(), cycleKey ?? string.Empty);
        var response = await SendAsync(
            HttpMethod.Post,
            "/api/v1/activities/tasks/claim",
            request,
            GmtoolJsonContext.WebDefault.GmtoolClaimTaskRequest,
            GmtoolJsonContext.WebDefault.GmtoolEnvelopeJsonElement,
            cancellationToken);
        return new GmtoolClaimResult(response.Code == 0, response.Message);
    }

    private ValueTask<TResponse> SendAsync<TResponse>(
        HttpMethod method,
        string path,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken) =>
        SendCoreAsync<object, TResponse>(method, path, body: null, requestTypeInfo: null, responseTypeInfo, cancellationToken);

    private ValueTask<TResponse> SendAsync<TRequest, TResponse>(
        HttpMethod method,
        string path,
        TRequest body,
        JsonTypeInfo<TRequest> requestTypeInfo,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken) =>
        SendCoreAsync(method, path, body, requestTypeInfo, responseTypeInfo, cancellationToken);

    private async ValueTask<TResponse> SendCoreAsync<TRequest, TResponse>(
        HttpMethod method,
        string path,
        TRequest? body,
        JsonTypeInfo<TRequest>? requestTypeInfo,
        JsonTypeInfo<TResponse> responseTypeInfo,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, _options.BaseUrl + path);
        if (!string.IsNullOrWhiteSpace(_options.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);
        }
        if (body is not null)
        {
            if (requestTypeInfo is null)
            {
                throw new InvalidOperationException($"Request type '{typeof(TRequest).Name}' requires a JsonTypeInfo.");
            }

            request.Content = new StringContent(
                JsonSerializer.Serialize(body, requestTypeInfo),
                Encoding.UTF8,
                "application/json");
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.TimeoutMilliseconds);
        using var response = await _httpClient.SendAsync(request, timeoutCts.Token);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"gmtool task request failed with {(int)response.StatusCode} ({response.ReasonPhrase}).");
        }

        var payload = await response.Content.ReadAsStringAsync(timeoutCts.Token);

        return JsonSerializer.Deserialize(payload, responseTypeInfo)
            ?? throw new InvalidOperationException("gmtool task response was empty.");
    }

    private static Dictionary<string, JsonElement> ConvertPayloadDictionary(IReadOnlyDictionary<string, object?>? data)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (data is null)
        {
            return result;
        }

        foreach (var (key, value) in data)
        {
            result[key] = ConvertValueToJsonElement(value);
        }

        return result;
    }

    private static JsonElement ConvertValueToJsonElement(object? value) =>
        value switch
        {
            null => NullJsonElement,
            JsonElement element => element.Clone(),
            string text => JsonSerializer.SerializeToElement(text, GmtoolJsonContext.WebDefault.String),
            bool flag => JsonSerializer.SerializeToElement(flag, GmtoolJsonContext.WebDefault.Boolean),
            int number => JsonSerializer.SerializeToElement(number, GmtoolJsonContext.WebDefault.Int32),
            long number => JsonSerializer.SerializeToElement(number, GmtoolJsonContext.WebDefault.Int64),
            double number => JsonSerializer.SerializeToElement(number, GmtoolJsonContext.WebDefault.Double),
            float number => JsonSerializer.SerializeToElement((double)number, GmtoolJsonContext.WebDefault.Double),
            decimal number => JsonSerializer.SerializeToElement(number, GmtoolJsonContext.WebDefault.Decimal),
            _ => JsonSerializer.SerializeToElement(value.ToString() ?? string.Empty, GmtoolJsonContext.WebDefault.String),
        };

    private static readonly JsonElement NullJsonElement = CreateNullJsonElement();

    private static JsonElement CreateNullJsonElement()
    {
        using var doc = JsonDocument.Parse("null");
        return doc.RootElement.Clone();
    }

    private static GmtoolTask ToTask(GmtoolTaskDto dto) => new(
        dto.Id, dto.TaskId ?? string.Empty, dto.Name ?? string.Empty, dto.Description ?? string.Empty,
        dto.Category ?? string.Empty, dto.TriggerEvent ?? string.Empty, dto.TriggerConditionsJson ?? "{}",
        dto.CompletionConditionsJson ?? "{}", dto.MaxProgress, dto.RewardsJson ?? "{}", dto.SortOrder,
        dto.IsActive, dto.StartTime, dto.EndTime);

    private static GmtoolTaskProgress ToProgress(GmtoolTaskProgressDto dto) => new(
        dto.Id, dto.PlayerId, dto.TaskId ?? string.Empty, dto.CurrentProgress, dto.Status ?? string.Empty,
        dto.ClaimedAt, dto.CycleKey, dto.CreatedAt, dto.UpdatedAt);

    internal sealed record GmtoolEnvelope<T>(int Code, string Message, T? Data);
    internal sealed record GmtoolPageEnvelope<T>(int Code, string Message, GmtoolPageData<T>? Data);
    internal sealed record GmtoolPageData<T>(IReadOnlyList<T>? Items, long Total, int Page, int PageSize);

    internal sealed record GmtoolTriggerEventRequest(
        [property: JsonPropertyName("event")] string Event,
        [property: JsonPropertyName("data")] Dictionary<string, JsonElement> Data);

    internal sealed record GmtoolClaimTaskRequest(
        [property: JsonPropertyName("task_id")] string TaskId,
        [property: JsonPropertyName("cycle_key")] string CycleKey);

    internal sealed record GmtoolTaskDto(
        int Id,
        [property: JsonPropertyName("task_id")] string? TaskId,
        string? Name,
        string? Description,
        string? Category,
        [property: JsonPropertyName("trigger_event")] string? TriggerEvent,
        [property: JsonPropertyName("trigger_conditions_json")] string? TriggerConditionsJson,
        [property: JsonPropertyName("completion_conditions_json")] string? CompletionConditionsJson,
        [property: JsonPropertyName("max_progress")] int MaxProgress,
        [property: JsonPropertyName("rewards_json")] string? RewardsJson,
        [property: JsonPropertyName("sort_order")] int SortOrder,
        [property: JsonPropertyName("is_active")] bool IsActive,
        [property: JsonPropertyName("start_time")] DateTimeOffset? StartTime,
        [property: JsonPropertyName("end_time")] DateTimeOffset? EndTime);

    internal sealed record GmtoolTaskProgressDto(
        int Id,
        [property: JsonPropertyName("player_id")] int PlayerId,
        [property: JsonPropertyName("task_id")] string? TaskId,
        [property: JsonPropertyName("current_progress")] int CurrentProgress,
        string? Status,
        [property: JsonPropertyName("claimed_at")] DateTimeOffset? ClaimedAt,
        [property: JsonPropertyName("cycle_key")] string? CycleKey,
        [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(GmtoolTaskClient.GmtoolPageEnvelope<GmtoolTaskClient.GmtoolTaskDto>))]
[JsonSerializable(typeof(GmtoolTaskClient.GmtoolEnvelope<IReadOnlyList<GmtoolTaskClient.GmtoolTaskProgressDto>>))]
[JsonSerializable(typeof(GmtoolTaskClient.GmtoolEnvelope<JsonElement>))]
[JsonSerializable(typeof(GmtoolTaskClient.GmtoolTriggerEventRequest))]
[JsonSerializable(typeof(GmtoolTaskClient.GmtoolClaimTaskRequest))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(decimal))]
internal partial class GmtoolJsonContext : JsonSerializerContext
{
    public static GmtoolJsonContext WebDefault { get; } =
        new(new JsonSerializerOptions(JsonSerializerDefaults.Web));
}
