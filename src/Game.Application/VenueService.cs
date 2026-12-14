using Game.Core.Venue;

namespace Game.Application;

/// <summary>
/// 场所服务。
/// 对应设计文档 涉及城镇和场所功能的相关章节。
/// </summary>
public sealed class VenueService
{
    private readonly GameSession _session;

    public VenueService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private VenueServiceState State => _session.State.Venues;

    /// <summary>
    /// 进入并使用场所设施。
    /// </summary>
    public string VisitVenue(string venueId)
    {
        State.RecordVisit(venueId);
        var count = State.GetVisitCount(venueId);

        return $"访问场所 {venueId}（第 {count} 次）";
    }

    /// <summary>
    /// 场所是否已解锁。
    /// </summary>
    public bool IsUnlocked(string venueId) =>
        State.UnlockedVenues.Contains(venueId);
}
