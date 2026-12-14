namespace Game.Application;

public sealed record OnlineIdentityRecord(
    int Version,
    string GuestId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset LastSeenAtUtc)
{
    public const int CurrentVersion = 1;

    public static OnlineIdentityRecord Create(OnlineIdentityState identity) =>
        new(CurrentVersion, identity.GuestId, identity.CreatedAtUtc, identity.LastSeenAtUtc);
}

public sealed class OnlineIdentityState
{
    public const string GuestIdPrefix = "guest_";

    private OnlineIdentityState(
        string guestId,
        DateTimeOffset createdAtUtc,
        DateTimeOffset lastSeenAtUtc)
    {
        if (!IsValidGuestId(guestId))
        {
            throw new ArgumentException($"Invalid online guest id '{guestId}'.", nameof(guestId));
        }

        GuestId = guestId.Trim();
        CreatedAtUtc = createdAtUtc;
        LastSeenAtUtc = lastSeenAtUtc;
    }

    public string GuestId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset LastSeenAtUtc { get; private set; }

    public static OnlineIdentityState CreateNew(DateTimeOffset nowUtc) =>
        new($"guest_{Guid.NewGuid():N}", nowUtc, nowUtc);

    public static OnlineIdentityState Restore(OnlineIdentityRecord? record, DateTimeOffset nowUtc)
    {
        if (record is null ||
            record.Version != OnlineIdentityRecord.CurrentVersion ||
            !IsValidGuestId(record.GuestId))
        {
            return CreateNew(nowUtc);
        }

        return new OnlineIdentityState(
            record.GuestId,
            record.CreatedAtUtc == default ? nowUtc : record.CreatedAtUtc,
            record.LastSeenAtUtc == default ? nowUtc : record.LastSeenAtUtc);
    }

    public void Touch(DateTimeOffset nowUtc) => LastSeenAtUtc = nowUtc;

    public static bool IsValidGuestId(string? guestId)
    {
        if (string.IsNullOrWhiteSpace(guestId))
        {
            return false;
        }

        var normalized = guestId.Trim();
        if (normalized.Length is < 16 or > 80 ||
            !normalized.StartsWith(GuestIdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        for (var i = GuestIdPrefix.Length; i < normalized.Length; i++)
        {
            var c = normalized[i];
            if (!char.IsAsciiLetterOrDigit(c) && c is not '_' and not '-')
            {
                return false;
            }
        }

        return true;
    }
}

public sealed class OnlineIdentityService
{
    private readonly GameSession _session;

    public OnlineIdentityService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public OnlineIdentityState Identity => _session.OnlineIdentity;

    public void ReplaceIdentity(OnlineIdentityState identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        _session.ReplaceOnlineIdentity(identity);
    }

    public OnlineIdentityRecord CreateRecord() =>
        OnlineIdentityRecord.Create(Identity);
}
