using Game.Core.Online;

namespace Game.Core.Persistence;

public sealed record OnlineQuestStateRecord(IReadOnlyList<OnlineQuestInstanceRecord>? Instances);

public sealed record OnlineQuestInstanceRecord(
    string InstanceId,
    string OfferId,
    string QuestTemplateId,
    string Status,
    IReadOnlyDictionary<string, int>? Progress,
    IReadOnlyDictionary<string, OnlineQuestObjectiveState>? Objectives,
    DateTimeOffset AcceptedAt,
    DateTimeOffset? ExpiresAt,
    string? CompletionIdempotencyKey,
    string? ClaimedRewardId);
