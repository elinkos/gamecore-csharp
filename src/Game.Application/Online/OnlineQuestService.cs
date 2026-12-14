using Game.Core.Online;

namespace Game.Application;

public sealed class OnlineQuestService
{
    private readonly GameSession _session;
    private readonly Dictionary<string, OnlineQuestOffer> _offers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OnlineQuestOffer> _acceptedOffers = new(StringComparer.Ordinal);

    public OnlineQuestService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        foreach (var instance in session.State.OnlineQuests.Instances)
        {
            if (_offers.TryGetValue(instance.OfferId, out var acceptedOffer))
            {
                _acceptedOffers[acceptedOffer.OfferId] = acceptedOffer;
            }
        }
    }

    public IReadOnlyCollection<OnlineQuestOffer> Offers => _offers.Values.ToArray();

    public IReadOnlyCollection<OnlineQuestOffer> AcceptedOffers => _acceptedOffers.Values.ToArray();

    public async ValueTask<IReadOnlyList<OnlineQuestOffer>> RefreshOffersAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_session.OnlinePlatformService.IsOnline)
        {
            return [];
        }

        var offers = await _session.OnlinePlatformService.GetQuestOffersAsync(
            _session.OnlineIdentity.GuestId,
            cancellationToken);
        _offers.Clear();
        foreach (var offer in offers)
        {
            ValidateOffer(offer);
            _offers[offer.OfferId] = offer;
        }

        return _offers.Values.ToArray();
    }

    public async ValueTask<OnlineQuestActionResult> AcceptAsync(
        string offerId,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!_offers.TryGetValue(offerId, out var offer))
        {
            return OnlineQuestActionResult.Unavailable("Quest offer is not cached.");
        }

        ValidateOffer(offer);
        var result = await _session.OnlinePlatformService.AcceptQuestOfferAsync(
            _session.OnlineIdentity.GuestId,
            offer.OfferId,
            idempotencyKey,
            cancellationToken);
        if (result.Success && result.Offer is not null)
        {
            ValidateOffer(result.Offer);
            _acceptedOffers[result.Offer.OfferId] = result.Offer;
            var instanceId = result.ServerInstanceId ?? result.Offer.OfferId;
            _session.State.OnlineQuests.Add(new OnlineQuestInstanceState(
                instanceId,
                result.Offer.OfferId,
                result.Offer.QuestTemplateId,
                OnlineQuestStatuses.Accepted,
                result.Offer.Objectives.ToDictionary(objective => objective.Id, _ => 0, StringComparer.Ordinal),
                result.Offer.Objectives.ToDictionary(
                    objective => objective.Id,
                    objective => new OnlineQuestObjectiveState(
                        objective.Id,
                        objective.Type,
                        objective.TargetId,
                        objective.RequiredCount,
                        objective.Description),
                    StringComparer.Ordinal),
                _session.Clock.UtcNow,
                result.Offer.ExpiresAt));
        }

        return result;
    }

    public void RecordFact(string type, string targetId, int amount = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        foreach (var instance in _session.State.OnlineQuests.Instances)
        {
            if (instance.Status is "accepted" or "completion_submitted")
            {
                instance.Advance(type, targetId, amount);
            }
        }
    }

    public int ExpireInstances(DateTimeOffset now)
    {
        var expired = 0;
        foreach (var instance in _session.State.OnlineQuests.Instances)
        {
            if (instance.Status is not "claimed" and not "expired" &&
                instance.ExpiresAt is { } expiresAt && expiresAt <= now)
            {
                instance.MarkExpired();
                expired++;
            }
        }

        return expired;
    }

    public async ValueTask<OnlineQuestActionResult> SubmitCompletionAsync(
        string instanceId,
        IReadOnlyDictionary<string, int> progress,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        ArgumentNullException.ThrowIfNull(progress);
        if (!_session.State.OnlineQuests.TryGet(instanceId, out var instance) || instance is null)
        {
            return OnlineQuestActionResult.Unavailable("Online quest instance is not found locally.");
        }

        instance.MarkCompletionSubmitted(idempotencyKey);
        var result = await _session.OnlinePlatformService.SubmitQuestCompletionAsync(
            _session.OnlineIdentity.GuestId,
            instanceId,
            progress,
            idempotencyKey,
            cancellationToken);
        if (result.Success)
        {
            instance!.MarkCompleted();
        }

        return result;
    }

    public async ValueTask<int> RetryPendingCompletionsAsync(CancellationToken cancellationToken = default)
    {
        if (!_session.OnlinePlatformService.IsOnline)
        {
            return 0;
        }

        var submitted = 0;
        foreach (var instance in _session.State.OnlineQuests.Instances.Where(candidate => candidate.IsCompletionPending).ToArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await SubmitCompletionAsync(
                instance.InstanceId,
                instance.Progress,
                instance.CompletionIdempotencyKey!,
                cancellationToken);
            if (result.Success)
            {
                submitted++;
            }
        }

        return submitted;
    }

    private void ValidateOffer(OnlineQuestOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentException.ThrowIfNullOrWhiteSpace(offer.OfferId);
        ArgumentException.ThrowIfNullOrWhiteSpace(offer.QuestTemplateId);
        if (!string.Equals(offer.WorldviewId, ResolveWorldviewId(), StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Online quest offer '{offer.OfferId}' targets worldview '{offer.WorldviewId}', " +
                $"but current worldview is '{ResolveWorldviewId()}'.");
        }

        if (offer.ExpiresAt is { } expiresAt && expiresAt <= _session.Clock.UtcNow)
        {
            throw new InvalidOperationException($"Online quest offer '{offer.OfferId}' has expired.");
        }

        foreach (var objective in offer.Objectives)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(objective.Id);
            ArgumentException.ThrowIfNullOrWhiteSpace(objective.Type);
            ArgumentException.ThrowIfNullOrWhiteSpace(objective.TargetId);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(objective.RequiredCount, 0);
        }
    }

    private string ResolveWorldviewId() =>
        string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId)
            ? _session.WorldviewService.ActiveWorldviewId
            : _session.State.Adventure.WorldviewId;
}
