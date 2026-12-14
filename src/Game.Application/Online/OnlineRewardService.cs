using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Application;

public sealed record OnlineRewardApplyResult(
    int ClaimedCount,
    int AppliedCount,
    int SkippedCount,
    int FailedCount,
    IReadOnlyList<string> Messages);

public sealed class OnlineRewardService
{
    private readonly GameSession _session;
    private readonly Func<DateTimeOffset> _clock;

    public OnlineRewardService(
        GameSession session,
        Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _clock = clock ?? (() => _session.Clock.UtcNow);
    }

    private GameState State => _session.State;

    public async ValueTask<IReadOnlyList<OnlineRewardGrant>> GetPendingRewardsAsync(
        CancellationToken cancellationToken = default) =>
        await _session.OnlinePlatformService.GetRewardsAsync(
            _session.OnlineIdentity.GuestId,
            OnlineRewardStatuses.Pending,
            cancellationToken);

    public async ValueTask<OnlineRewardApplyResult> ClaimPendingRewardsAsync(
        int maxCount = 8,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCount);

        var rewards = await GetPendingRewardsAsync(cancellationToken);
        var claimed = 0;
        var applied = 0;
        var skipped = 0;
        var failed = 0;
        var messages = new List<string>();

        foreach (var reward in rewards.Take(maxCount))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await ClaimAndApplyAsync(reward.RewardId, cancellationToken);
            if (result.ClaimedCount > 0)
            {
                claimed += result.ClaimedCount;
            }
            applied += result.AppliedCount;
            skipped += result.SkippedCount;
            failed += result.FailedCount;
            messages.AddRange(result.Messages);
        }

        return new OnlineRewardApplyResult(claimed, applied, skipped, failed, messages);
    }

    public async ValueTask<OnlineRewardApplyResult> ClaimAndApplyAsync(
        string rewardId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rewardId);

        var result = await _session.OnlinePlatformService.ClaimRewardAsync(
            _session.OnlineIdentity.GuestId,
            rewardId,
            cancellationToken);
        if (!result.Success || result.Receipt is null)
        {
            return new OnlineRewardApplyResult(
                ClaimedCount: 0,
                AppliedCount: 0,
                SkippedCount: 0,
                FailedCount: 1,
                Messages: [FormatClaimFailure(result)]);
        }

        if (State.OnlineRewards.HasApplied(result.Receipt.RewardId))
        {
            return new OnlineRewardApplyResult(
                ClaimedCount: 1,
                AppliedCount: 0,
                SkippedCount: 1,
                FailedCount: 0,
                Messages: [$"Online reward '{result.Receipt.RewardId}' was already applied locally."]);
        }

        try
        {
            ApplyReceipt(result.Receipt);
            State.OnlineRewards.MarkApplied(result.Receipt.RewardId, _clock());
            _session.Events.Publish(new OnlineRewardClaimedEvent(
                result.Receipt.RewardId,
                result.Receipt.ActivityId,
                result.Receipt.Rewards.Count));
            _session.Events.Publish(new ToastRequestedEvent("在线奖励已领取。"));
            return new OnlineRewardApplyResult(
                ClaimedCount: 1,
                AppliedCount: 1,
                SkippedCount: 0,
                FailedCount: 0,
                Messages: [$"Online reward '{result.Receipt.RewardId}' applied."]);
        }
        catch (Exception exception)
        {
            return new OnlineRewardApplyResult(
                ClaimedCount: 1,
                AppliedCount: 0,
                SkippedCount: 0,
                FailedCount: 1,
                Messages: [$"Online reward '{result.Receipt.RewardId}' could not be applied locally: {exception.Message}"]);
        }
    }

    private void ApplyReceipt(OnlineRewardClaimReceipt receipt)
    {
        ValidateReceipt(receipt);

        var currencyChanged = false;
        foreach (var reward in receipt.Rewards)
        {
            var type = Normalize(reward.Type);
            var contentId = Normalize(reward.ContentId);
            switch (type)
            {
                case OnlineRewardTypes.Currency:
                    ApplyCurrency(contentId, reward.Quantity);
                    currencyChanged = true;
                    break;
                case OnlineRewardTypes.Item:
                    _session.InventoryService.AddItem(reward.ContentId, reward.Quantity);
                    break;
                case OnlineRewardTypes.Equipment:
                    var equipment = _session.ContentRepository.GetEquipment(reward.ContentId);
                    for (var i = 0; i < reward.Quantity; i++)
                    {
                        _session.InventoryService.AddEquipmentInstance(equipment);
                    }
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported online reward type '{reward.Type}'.");
            }
        }

        if (currencyChanged)
        {
            _session.Events.Publish(new CurrencyChangedEvent());
        }
    }

    private void ValidateReceipt(OnlineRewardClaimReceipt receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentException.ThrowIfNullOrWhiteSpace(receipt.RewardId);
        if (receipt.Rewards.Count == 0)
        {
            throw new InvalidOperationException("Online reward receipt contains no rewards.");
        }

        foreach (var reward in receipt.Rewards)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(reward.Quantity);
            var type = Normalize(reward.Type);
            var contentId = Normalize(reward.ContentId);
            switch (type)
            {
                case OnlineRewardTypes.Currency:
                    if (contentId is not OnlineRewardCurrencies.Silver and not OnlineRewardCurrencies.Gold)
                    {
                        throw new InvalidOperationException($"Unsupported online reward currency '{reward.ContentId}'.");
                    }
                    break;
                case OnlineRewardTypes.Item:
                    if (!_session.ContentRepository.TryGetItem(reward.ContentId, out _))
                    {
                        throw new InvalidOperationException($"Online reward item '{reward.ContentId}' was not found.");
                    }
                    break;
                case OnlineRewardTypes.Equipment:
                    if (!_session.ContentRepository.TryGetEquipment(reward.ContentId, out _))
                    {
                        throw new InvalidOperationException($"Online reward equipment '{reward.ContentId}' was not found.");
                    }
                    break;
                default:
                    throw new InvalidOperationException($"Unsupported online reward type '{reward.Type}'.");
            }
        }
    }

    private void ApplyCurrency(string contentId, int quantity)
    {
        switch (contentId)
        {
            case OnlineRewardCurrencies.Silver:
                State.Currency.AddSilver(quantity);
                break;
            case OnlineRewardCurrencies.Gold:
                State.Currency.AddGold(quantity);
                break;
            default:
                throw new InvalidOperationException($"Unsupported online reward currency '{contentId}'.");
        }
    }

    private static string Normalize(string value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToLowerInvariant();

    private static string FormatClaimFailure(OnlineRewardClaimResult result)
    {
        var message = string.IsNullOrWhiteSpace(result.Message)
            ? "Online reward claim failed."
            : result.Message.Trim();
        return string.IsNullOrWhiteSpace(result.ErrorCode)
            ? message
            : $"{result.ErrorCode.Trim()}: {message}";
    }
}
