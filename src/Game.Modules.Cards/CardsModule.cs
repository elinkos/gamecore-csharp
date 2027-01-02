using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Foundation.Abstractions;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;

namespace Game.Modules.Cards;

public enum CardZone
{
    Draw = 0,
    Hand = 1,
    Discard = 2,
    Exhaust = 3,
}

public sealed record CardInstance(int Id, string DefinitionId, string? MetaJson = null);

public sealed record DeckSnapshot(
    int NextCardId,
    IReadOnlyList<CardInstance> Draw,
    IReadOnlyList<CardInstance> Hand,
    IReadOnlyList<CardInstance> Discard,
    IReadOnlyList<CardInstance> Exhaust);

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
[JsonSerializable(typeof(DeckSnapshot))]
[JsonSerializable(typeof(TurnQueueSnapshot))]
public partial class CardsJsonContext : JsonSerializerContext
{
    public static CardsJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());
}

/// <summary>
/// 跨品类通用确定性牌堆/手牌/弃牌/消耗控制器（覆盖棋牌发牌、DBG 肉鸽与卡牌战棋）。
/// </summary>
public sealed class DeckController
{
    public const string DefaultCapabilityId = "module.cards";

    private readonly List<CardInstance> _draw = [];
    private readonly List<CardInstance> _hand = [];
    private readonly List<CardInstance> _discard = [];
    private readonly List<CardInstance> _exhaust = [];
    private readonly int? _maxHandSize;
    private readonly bool _autoReshuffle;
    private int _nextCardId = 1;

    public DeckController(
        IEnumerable<string>? initialDeck = null,
        int? maxHandSize = null,
        bool autoReshuffle = true)
    {
        if (maxHandSize is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxHandSize), "MaxHandSize must be >= 1 when specified.");
        }

        _maxHandSize = maxHandSize;
        _autoReshuffle = autoReshuffle;
        if (initialDeck is not null)
        {
            foreach (var defId in initialDeck)
            {
                AddCard(defId, CardZone.Draw);
            }
        }
    }

    public int DrawCount => _draw.Count;
    public int HandCount => _hand.Count;
    public int DiscardCount => _discard.Count;
    public int ExhaustCount => _exhaust.Count;

    public IReadOnlyList<CardInstance> GetZone(CardZone zone) => [.. ZoneList(zone)];

    public int AddCard(string definitionId, CardZone zone = CardZone.Draw, string? metaJson = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(definitionId);
        var id = _nextCardId++;
        ZoneList(zone).Add(new CardInstance(id, definitionId.Trim(), metaJson));
        return id;
    }

    public bool RemoveCard(int cardId)
    {
        foreach (var zone in Enum.GetValues<CardZone>())
        {
            var list = ZoneList(zone);
            var idx = list.FindIndex(c => c.Id == cardId);
            if (idx >= 0)
            {
                list.RemoveAt(idx);
                return true;
            }
        }

        return false;
    }

    public void Shuffle(IRandomService random, CardZone zone = CardZone.Draw)
    {
        ArgumentNullException.ThrowIfNull(random);
        var list = ZoneList(zone);
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = random.Next(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    public IReadOnlyList<CardInstance> Draw(int count, IRandomService random, bool? autoReshuffleOverride = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Draw count cannot be negative.");
        }

        var reshuffle = autoReshuffleOverride ?? _autoReshuffle;
        var drawn = new List<CardInstance>(count);
        for (var i = 0; i < count; i++)
        {
            if (_maxHandSize.HasValue && _hand.Count >= _maxHandSize.Value)
            {
                break;
            }

            if (_draw.Count == 0)
            {
                if (reshuffle && _discard.Count > 0)
                {
                    _draw.AddRange(_discard);
                    _discard.Clear();
                    Shuffle(random, CardZone.Draw);
                }
                else
                {
                    break;
                }
            }

            var topIndex = _draw.Count - 1;
            var card = _draw[topIndex];
            _draw.RemoveAt(topIndex);
            _hand.Add(card);
            drawn.Add(card);
        }

        return drawn;
    }

    public bool Play(int cardId, CardZone destination = CardZone.Discard)
    {
        if (destination is not (CardZone.Discard or CardZone.Exhaust))
        {
            throw new ArgumentOutOfRangeException(nameof(destination), "Play destination must be Discard or Exhaust.");
        }

        var idx = _hand.FindIndex(c => c.Id == cardId);
        if (idx < 0)
        {
            return false;
        }

        var card = _hand[idx];
        _hand.RemoveAt(idx);
        ZoneList(destination).Add(card);
        return true;
    }

    public bool Move(int cardId, CardZone destination)
    {
        foreach (var zone in Enum.GetValues<CardZone>())
        {
            var list = ZoneList(zone);
            var idx = list.FindIndex(c => c.Id == cardId);
            if (idx >= 0)
            {
                if (zone == destination)
                {
                    return true;
                }

                var card = list[idx];
                list.RemoveAt(idx);
                ZoneList(destination).Add(card);
                return true;
            }
        }

        return false;
    }

    public int DiscardHand()
    {
        var count = _hand.Count;
        if (count > 0)
        {
            _discard.AddRange(_hand);
            _hand.Clear();
        }

        return count;
    }

    public DeckSnapshot ToSnapshot() =>
        new(_nextCardId, [.. _draw], [.. _hand], [.. _discard], [.. _exhaust]);

    public void Restore(DeckSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.NextCardId < 1)
        {
            throw new InvalidDataException($"DeckSnapshot NextCardId must be >= 1, got {snapshot.NextCardId}.");
        }

        var seen = new HashSet<int>();
        var maxId = 0;
        void Validate(IReadOnlyList<CardInstance>? src, string name)
        {
            if (src is null)
            {
                throw new InvalidDataException($"DeckSnapshot zone '{name}' cannot be null.");
            }

            foreach (var c in src)
            {
                if (c is null || c.Id < 1 || string.IsNullOrWhiteSpace(c.DefinitionId))
                {
                    throw new InvalidDataException($"DeckSnapshot zone '{name}' contains an invalid card.");
                }

                if (!seen.Add(c.Id))
                {
                    throw new InvalidDataException($"DeckSnapshot contains duplicate card ID {c.Id}.");
                }

                maxId = Math.Max(maxId, c.Id);
            }
        }

        Validate(snapshot.Draw, nameof(snapshot.Draw));
        Validate(snapshot.Hand, nameof(snapshot.Hand));
        Validate(snapshot.Discard, nameof(snapshot.Discard));
        Validate(snapshot.Exhaust, nameof(snapshot.Exhaust));

        _draw.Clear(); _draw.AddRange(snapshot.Draw);
        _hand.Clear(); _hand.AddRange(snapshot.Hand);
        _discard.Clear(); _discard.AddRange(snapshot.Discard);
        _exhaust.Clear(); _exhaust.AddRange(snapshot.Exhaust);
        _nextCardId = Math.Max(snapshot.NextCardId, maxId + 1);
    }

    private List<CardInstance> ZoneList(CardZone zone) => zone switch
    {
        CardZone.Draw => _draw,
        CardZone.Hand => _hand,
        CardZone.Discard => _discard,
        CardZone.Exhaust => _exhaust,
        _ => throw new ArgumentOutOfRangeException(nameof(zone)),
    };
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
        if (double.IsNaN(initiative) || double.IsInfinity(initiative))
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

    public bool RemoveActor(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var key = id.Trim();
        if (!_actors.Remove(key))
        {
            return false;
        }

        for (var i = _order.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_order[i], key, StringComparison.Ordinal))
            {
                _order.RemoveAt(i);
                if (_active && i <= _cursor)
                {
                    _cursor--;
                }
            }
        }

        if (_order.Count == 0)
        {
            _active = false;
            _cursor = 0;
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
        if (snapshot.Round < 0 || snapshot.Cursor < 0 || snapshot.PhaseIndex < 0 || snapshot.PhaseIndex >= _phases.Length)
        {
            throw new InvalidDataException("TurnQueueSnapshot contains out-of-range round/cursor/phaseIndex.");
        }

        var actors = new Dictionary<string, TurnActorState>(StringComparer.Ordinal);
        foreach (var a in snapshot.Actors)
        {
            if (a is null || string.IsNullOrWhiteSpace(a.Id) || a.ActionPoints < 0 || a.MaxActionPoints < 0
                || double.IsNaN(a.Initiative) || double.IsInfinity(a.Initiative))
            {
                throw new InvalidDataException("TurnQueueSnapshot contains an invalid actor entry.");
            }

            actors[a.Id.Trim()] = a with { Id = a.Id.Trim() };
        }

        foreach (var id in snapshot.Order)
        {
            if (!actors.ContainsKey(id))
            {
                throw new InvalidDataException($"TurnQueueSnapshot order references unknown actor '{id}'.");
            }
        }

        _actors.Clear();
        foreach (var (k, v) in actors) _actors[k] = v;
        _order.Clear();
        _order.AddRange(snapshot.Order);
        _active = snapshot.Active;
        _round = snapshot.Round;
        _cursor = snapshot.Cursor;
        _phaseIndex = snapshot.PhaseIndex;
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

public sealed class CardsCapability : IGameCapability
{
    public CardsCapability(IEnumerable<string>? initialDeck = null, int? maxHandSize = null, bool autoReshuffle = true)
    {
        System = new DeckController(initialDeck, maxHandSize, autoReshuffle);
    }

    public string Id => DeckController.DefaultCapabilityId;
    public int SchemaVersion => 1;
    public DeckController System { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.RegisterService(System);
        context.RegisterService(this);
    }

    public void Teardown(ModularRuntimeContext context) { }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            CardsJsonContext.PortableDefault.DeckSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(CardsJsonContext.PortableDefault.DeckSnapshot);
        System.Restore(snapshot);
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
            CardsJsonContext.PortableDefault.TurnQueueSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(CardsJsonContext.PortableDefault.TurnQueueSnapshot);
        System.Restore(snapshot);
    }
}
