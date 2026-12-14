using Game.Core.Persistence;

namespace Game.Core.Online;

public sealed record OnlineQuestObjectiveState(
    string Id,
    string Type,
    string TargetId,
    int RequiredCount,
    string Description);

public sealed class OnlineQuestState
{
    private readonly Dictionary<string, OnlineQuestInstanceState> _instances = new(StringComparer.Ordinal);

    public IReadOnlyCollection<OnlineQuestInstanceState> Instances => _instances.Values;

    public static OnlineQuestState Restore(OnlineQuestStateRecord? record)
    {
        var state = new OnlineQuestState();
        foreach (var recordInstance in record?.Instances ?? [])
        {
            state._instances[recordInstance.InstanceId] = OnlineQuestInstanceState.Restore(recordInstance);
        }

        return state;
    }

    public bool TryGet(string instanceId, out OnlineQuestInstanceState? instance) =>
        _instances.TryGetValue(instanceId, out instance);

    public void Add(OnlineQuestInstanceState instance)
    {
        ArgumentNullException.ThrowIfNull(instance);
        _instances[instance.InstanceId] = instance;
    }

    public OnlineQuestStateRecord ToRecord() => new(
        _instances.Values.OrderBy(instance => instance.InstanceId, StringComparer.Ordinal)
            .Select(instance => instance.ToRecord()).ToArray());
}

public sealed class OnlineQuestInstanceState
{
    public OnlineQuestInstanceState(
        string instanceId,
        string offerId,
        string questTemplateId,
        string status,
        IReadOnlyDictionary<string, int> progress,
        IReadOnlyDictionary<string, OnlineQuestObjectiveState> objectives,
        DateTimeOffset acceptedAt,
        DateTimeOffset? expiresAt)
    {
        InstanceId = Require(instanceId);
        OfferId = Require(offerId);
        QuestTemplateId = Require(questTemplateId);
        Status = Require(status);
        Progress = new Dictionary<string, int>(progress, StringComparer.Ordinal);
        Objectives = new Dictionary<string, OnlineQuestObjectiveState>(objectives, StringComparer.Ordinal);
        AcceptedAt = acceptedAt;
        ExpiresAt = expiresAt;
    }

    public string InstanceId { get; }
    public string OfferId { get; }
    public string QuestTemplateId { get; }
    public string Status { get; private set; }
    public Dictionary<string, int> Progress { get; }
    public Dictionary<string, OnlineQuestObjectiveState> Objectives { get; }
    public DateTimeOffset AcceptedAt { get; }
    public DateTimeOffset? ExpiresAt { get; }
    public string? CompletionIdempotencyKey { get; private set; }
    public string? ClaimedRewardId { get; private set; }

    public void MarkCompletionSubmitted(string idempotencyKey)
    {
        CompletionIdempotencyKey = Require(idempotencyKey);
        Status = "completion_submitted";
    }

    public bool IsCompletionPending => Status == "completion_submitted" &&
        !string.IsNullOrWhiteSpace(CompletionIdempotencyKey);

    public bool IsComplete => Status is "completed" or "claimed";

    public void MarkCompleted() => Status = "completed";

    public void MarkExpired() => Status = "expired";

    public void Advance(string type, string targetId, int amount)
    {
        foreach (var objective in Objectives.Values.Where(objective =>
                     string.Equals(objective.Type, type, StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(objective.TargetId, targetId, StringComparison.Ordinal)))
        {
            var current = Progress.GetValueOrDefault(objective.Id);
            Progress[objective.Id] = Math.Min(objective.RequiredCount, checked(current + amount));
        }
    }

    public void MarkClaimed(string rewardId)
    {
        ClaimedRewardId = Require(rewardId);
        Status = "claimed";
    }

    public static OnlineQuestInstanceState Restore(OnlineQuestInstanceRecord record)
    {
        var state = new OnlineQuestInstanceState(
            record.InstanceId, record.OfferId, record.QuestTemplateId, record.Status,
            record.Progress ?? new Dictionary<string, int>(),
            record.Objectives ?? new Dictionary<string, OnlineQuestObjectiveState>(),
            record.AcceptedAt, record.ExpiresAt)
        {
            CompletionIdempotencyKey = record.CompletionIdempotencyKey,
            ClaimedRewardId = record.ClaimedRewardId,
        };
        return state;
    }

    public OnlineQuestInstanceRecord ToRecord() => new(
        InstanceId, OfferId, QuestTemplateId, Status, Progress, Objectives, AcceptedAt, ExpiresAt,
        CompletionIdempotencyKey, ClaimedRewardId);

    private static string Require(string value) =>
        string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Value must not be empty.") : value.Trim();
}
