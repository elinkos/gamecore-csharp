using Game.Core.Model;
using Game.Core.Story;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 世界时间/地图谓词。只依赖世界模块上下文的状态（读档替换状态后读取新状态），
/// 不持有完整 GameSession。
/// </summary>
internal sealed class WorldTimePredicates
{
    private readonly WorldModuleContext _context;

    public WorldTimePredicates(WorldModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private GameState State => _context.State;

    [GamePredicate("current_map")]
    private bool CurrentMap(string mapId) =>
        string.Equals(State.World.Location.CurrentMapId, mapId, StringComparison.Ordinal);

    [GamePredicate("event_completed", "event_finished")]
    private bool EventCompleted(string eventKey) => State.World.MapEventProgress.IsCompleted(eventKey);

    [GamePredicate("event_not_completed", "event_not_finished")]
    private bool EventNotCompleted(string eventKey) => !State.World.MapEventProgress.IsCompleted(eventKey);

    [GamePredicate("time_slot", "in_time")]
    private bool InTime(params string[] timeSlots)
    {
        if (timeSlots.Length == 0)
        {
            throw new InvalidOperationException("Predicate 'time_slot' requires at least one time slot.");
        }

        foreach (var timeSlotText in timeSlots)
        {
            if (!TryParseTimeSlot(timeSlotText, out var timeSlot))
            {
                throw new InvalidOperationException($"Invalid time slot '{timeSlotText}'.");
            }

            if (State.Clock.TimeSlot == timeSlot)
            {
                return true;
            }
        }

        return false;
    }

    [GamePredicate("not_in_time")]
    private bool NotInTime(params string[] timeSlots) => !InTime(timeSlots);

    [GamePredicate("exceed_day")]
    private bool ExceedDay(int days) => State.Clock.TotalDays > days;

    [GamePredicate("not_exceed_day")]
    private bool NotExceedDay(int days) => State.Clock.TotalDays <= days;

    private static bool TryParseTimeSlot(string value, out TimeSlot timeSlot)
    {
        if (Enum.TryParse(value, ignoreCase: true, out timeSlot))
        {
            return true;
        }

        timeSlot = value switch
        {
            "子" => TimeSlot.Zi,
            "丑" => TimeSlot.Chou,
            "寅" => TimeSlot.Yin,
            "卯" => TimeSlot.Mao,
            "辰" => TimeSlot.Chen,
            "巳" => TimeSlot.Si,
            "午" => TimeSlot.Wu,
            "未" => TimeSlot.Wei,
            "申" => TimeSlot.Shen,
            "酉" => TimeSlot.You,
            "戌" => TimeSlot.Xu,
            "亥" => TimeSlot.Hai,
            _ => default,
        };

        return value is "子" or "丑" or "寅" or "卯" or "辰" or "巳" or "午" or "未" or "申" or "酉" or "戌" or "亥";
    }

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(WorldTimePredicates).FullName!;
        binder
            .RegisterStringPredicate(["current_map"], owner, nameof(CurrentMap), "mapId", CurrentMap)
            .RegisterStringPredicate(["event_completed", "event_finished"], owner, nameof(EventCompleted), "eventKey", EventCompleted)
            .RegisterStringPredicate(["event_not_completed", "event_not_finished"], owner, nameof(EventNotCompleted), "eventKey", EventNotCompleted)
            .RegisterVariadicStringPredicate(["time_slot", "in_time"], owner, nameof(InTime), "timeSlots", InTime)
            .RegisterVariadicStringPredicate(["not_in_time"], owner, nameof(NotInTime), "timeSlots", NotInTime)
            .RegisterInt32Predicate(["exceed_day"], owner, nameof(ExceedDay), "days", ExceedDay)
            .RegisterInt32Predicate(["not_exceed_day"], owner, nameof(NotExceedDay), "days", NotExceedDay);
    }
}
