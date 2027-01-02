using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;

namespace Game.Modules.TurnQueue;

public sealed record TurnActorState(
    string Id,
    double Initiative,
    int ActionPoints,
    int MaxActionPoints,
    bool Alive = true);

public sealed record TurnQueueSnapshot(
    bool Active,
    int Round,
    int Cursor,
    int PhaseIndex,
    IReadOnlyList<string> Order,
    IReadOnlyList<TurnActorState> Actors);

public sealed record TurnStartedEvent(int Round, string ActorId, int ActionPoints, string Phase);
public sealed record TurnEndedEvent(int Round, string ActorId);
public sealed record PhaseChangedEvent(int Round, string ActorId, string Phase);

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(TurnQueueSnapshot))]
public partial class TurnQueueJsonContext : JsonSerializerContext
{
    public static TurnQueueJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());
}

/// <summary>
/// 跨品类通用回合队列、行动点与阶段控制器（先攻降序 + ID 字典序决胜，确定性可回放）。
/// </summary>
public sealed class TurnQueueController
{
    public const string DefaultCapabilityId = "module.turn_queue";
    public const string TurnStartedTopic = "turn_queue.turn.started";
    public const string TurnEndedTopic = "turn_queue.turn.ended";
    public const string PhaseChangedTopic = "turn_queue.phase.changed";

    private readonly string[] _phases;
    private readonly int _defaultMaxAp;
    private readonly Dictionary<string, TurnActorState> _actors = new(StringComparer.Ordinal);
    private readonly List<string> _order = [];
    private ModularRuntimeContext? _context;
    private bool _active;
    private int _round;
    private int _cursor;
    private int _phaseIndex;

    public TurnQueueController(IEnumerable<string>? phases = null, int defaultMaxAp = 3)
    {
        if (defaultMaxAp < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultMaxAp), "DefaultMaxAp cannot be negative.");
        }

        _defaultMaxAp = defaultMaxAp;
        if (phases is null)
        {
            _phases = ["main"];
        }
        else
        {
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in phases)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(p);
                var trimmed = p.Trim();
                if (!seen.Add(trimmed))
                {
                    throw new ArgumentException($"Duplicate phase '{trimmed}'.", nameof(phases));
                }

                list.Add(trimmed);
            }

            if (list.Count == 0)
            {
                throw new ArgumentException("Phases cannot be empty.", nameof(phases));
            }

            _phases = [.. list];
        }
    }

    internal void BindContext(ModularRuntimeContext? context) => _context = context;

    public bool IsActive => _active;
    public int Round => _round;
    public string? CurrentActorId => _active && _cursor >= 0 && _cursor < _order.Count ? _order[_cursor] : null;
    public string? CurrentPhase => _active ? _phases[_phaseIndex] : null;
    public IReadOnlyList<string> Order => [.. _order];

    public void AddActor(string id, double initiative = 0.0, int? maxActionPoints = null, bool alive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!double.IsFinite(initiative))
        {
            throw new ArgumentOutOfRangeException(nameof(initiative), "Initiative must be finite.");
        }

        var maxAp = maxActionPoints ?? _defaultMaxAp;
        if (maxAp < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxActionPoints), "MaxActionPoints cannot be negative.");
        }

        var key = id.Trim();
        if (!_actors.TryAdd(key, new TurnActorState(key, initiative, maxAp, maxAp, alive)))
        {
            throw new ArgumentException($"Actor '{key}' already exists.", nameof(id));
        }

        if (!_active && alive)
        {
            RebuildSortedOrder();
        }
        else if (_active && alive)
        {
            _order.Add(key);
        }
    }

    public bool SetActorAlive(string id, bool alive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var key = id.Trim();
        if (!_actors.TryGetValue(key, out var actor))
        {
            return false;
        }

        if (actor.Alive == alive)
        {
            return true;
        }

        _actors[key] = actor with { Alive = alive };
        if (!_active)
        {
            RebuildSortedOrder();
        }
        else if (alive && !_order.Contains(key))
        {
            _order.Add(key);
        }

        return true;
    }

    public bool RemoveActor(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var key = id.Trim();
        if (!_actors.Remove(key))
        {
            return false;
        }

        var removedCurrent = false;
        for (var i = _order.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_order[i], key, StringComparison.Ordinal))
            {
                _order.RemoveAt(i);
                if (_active)
                {
                    if (i < _cursor)
                    {
                        _cursor--;
                    }
                    else if (i == _cursor)
                    {
                        removedCurrent = true;
                    }
                }
            }
        }

        if (_order.Count == 0)
        {
            _active = false;
            _cursor = 0;
            _phaseIndex = 0;
            return true;
        }

        if (removedCurrent)
        {
            _phaseIndex = 0;
            AdvanceToNextLivingOrNewRound();
        }

        return true;
    }

    public void Start()
    {
        RebuildSortedOrder();
        if (_order.Count == 0)
        {
            throw new InvalidOperationException("TurnQueue requires at least one living actor to start.");
        }

        _active = true;
        _round = 1;
        _cursor = 0;
        _phaseIndex = 0;
        BeginCurrentActorTurn();
    }

    public int GetActionPoints(string? actorId = null)
    {
        var key = actorId?.Trim() ?? CurrentActorId;
        return key is not null && _actors.TryGetValue(key, out var a) ? a.ActionPoints : 0;
    }

    public bool TrySpendActionPoints(int amount, string? actorId = null)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount cannot be negative.");
        }

        var key = actorId?.Trim() ?? CurrentActorId;
        if (key is null || !_actors.TryGetValue(key, out var a) || a.ActionPoints < amount)
        {
            return false;
        }

        _actors[key] = a with { ActionPoints = a.ActionPoints - amount };
        return true;
    }

    public bool AdvancePhase()
    {
        if (!_active)
        {
            throw new InvalidOperationException("TurnQueue has not been started.");
        }

        if (_phaseIndex + 1 < _phases.Length)
        {
            _phaseIndex++;
            _context?.Events.Publish(PhaseChangedTopic, new PhaseChangedEvent(_round, _order[_cursor], _phases[_phaseIndex]));
            return false;
        }

        EndTurn();
        return true;
    }

    public void EndTurn()
    {
        if (!_active)
        {
            throw new InvalidOperationException("TurnQueue has not been started.");
        }

        if (_cursor >= 0 && _cursor < _order.Count)
        {
            _context?.Events.Publish(TurnEndedTopic, new TurnEndedEvent(_round, _order[_cursor]));
        }

        _phaseIndex = 0;
        _cursor++;
        AdvanceToNextLivingOrNewRound();
    }

    public TurnQueueSnapshot ToSnapshot() =>
        new(
            _active,
            _round,
            _cursor,
            _phaseIndex,
            [.. _order],
            _actors.Keys.OrderBy(static k => k, StringComparer.Ordinal).Select(k => _actors[k]).ToArray());

    public void Restore(TurnQueueSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Actors is null || snapshot.Order is null)
        {
            throw new InvalidDataException("TurnQueueSnapshot actors and order cannot be null.");
        }

        if (snapshot.Round < 0 || snapshot.Cursor < 0 || snapshot.PhaseIndex < 0 || snapshot.PhaseIndex >= _phases.Length)
        {
            throw new InvalidDataException("TurnQueueSnapshot contains out-of-range round/cursor/phaseIndex.");
        }

        var actors = new Dictionary<string, TurnActorState>(StringComparer.Ordinal);
        foreach (var a in snapshot.Actors)
        {
            if (a is null || string.IsNullOrWhiteSpace(a.Id) || a.ActionPoints < 0 || a.MaxActionPoints < 0
                || !double.IsFinite(a.Initiative))
            {
                throw new InvalidDataException("TurnQueueSnapshot contains an invalid actor entry.");
            }

            var key = a.Id.Trim();
            if (!actors.TryAdd(key, a with { Id = key }))
            {
                throw new InvalidDataException($"TurnQueueSnapshot contains duplicate actor '{key}'.");
            }
        }

        var order = new List<string>(snapshot.Order.Count);
        var seenOrder = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rawId in snapshot.Order)
        {
            if (string.IsNullOrWhiteSpace(rawId))
            {
                throw new InvalidDataException("TurnQueueSnapshot order contains a null or blank actor ID.");
            }

            var id = rawId.Trim();
            if (!seenOrder.Add(id))
            {
                throw new InvalidDataException($"TurnQueueSnapshot order contains duplicate actor '{id}'.");
            }

            if (!actors.ContainsKey(id))
            {
                throw new InvalidDataException($"TurnQueueSnapshot order references unknown actor '{id}'.");
            }

            order.Add(id);
        }

        if (snapshot.Active && (order.Count == 0 || snapshot.Cursor >= order.Count))
        {
            throw new InvalidDataException("Active TurnQueueSnapshot must have non-empty order and in-range cursor.");
        }

        _actors.Clear();
        foreach (var (k, v) in actors) _actors[k] = v;
        _order.Clear();
        _order.AddRange(order);
        _active = snapshot.Active;
        _round = snapshot.Round;
        _cursor = snapshot.Cursor;
        _phaseIndex = snapshot.PhaseIndex;
    }

    private void AdvanceToNextLivingOrNewRound()
    {
        while (_cursor < _order.Count)
        {
            if (_actors.TryGetValue(_order[_cursor], out var next) && next.Alive)
            {
                BeginCurrentActorTurn();
                return;
            }

            _cursor++;
        }

        RebuildSortedOrder();
        if (_order.Count == 0)
        {
            _active = false;
            _cursor = 0;
            return;
        }

        _round++;
        _cursor = 0;
        BeginCurrentActorTurn();
    }

    private void RebuildSortedOrder()
    {
        _order.Clear();
        _order.AddRange(_actors.Values
            .Where(static a => a.Alive)
            .OrderByDescending(static a => a.Initiative)
            .ThenBy(static a => a.Id, StringComparer.Ordinal)
            .Select(static a => a.Id));
    }

    private void BeginCurrentActorTurn()
    {
        var aid = _order[_cursor];
        var actor = _actors[aid] with { ActionPoints = _actors[aid].MaxActionPoints };
        _actors[aid] = actor;
        var phase = _phases[_phaseIndex];
        _context?.Events.Publish(TurnStartedTopic, new TurnStartedEvent(_round, aid, actor.ActionPoints, phase));
        _context?.Events.Publish(PhaseChangedTopic, new PhaseChangedEvent(_round, aid, phase));
    }
}

public sealed class TurnQueueCapability : IGameCapability
{
    public TurnQueueCapability(IEnumerable<string>? phases = null, int defaultMaxAp = 3)
    {
        System = new TurnQueueController(phases, defaultMaxAp);
    }

    public string Id => TurnQueueController.DefaultCapabilityId;
    public int SchemaVersion => 1;
    public TurnQueueController System { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        System.BindContext(context);
        context.RegisterService(System);
        context.RegisterService(this);
    }

    public void Teardown(ModularRuntimeContext context)
    {
        System.BindContext(null);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            TurnQueueJsonContext.PortableDefault.TurnQueueSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(TurnQueueJsonContext.PortableDefault.TurnQueueSnapshot);
        System.Restore(snapshot);
    }
}
