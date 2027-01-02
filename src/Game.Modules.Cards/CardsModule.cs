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

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(DeckSnapshot))]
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
    private static readonly CardZone[] AllZones = [CardZone.Draw, CardZone.Hand, CardZone.Discard, CardZone.Exhaust];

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
        for (var z = 0; z < AllZones.Length; z++)
        {
            var list = ZoneList(AllZones[z]);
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
        for (var z = 0; z < AllZones.Length; z++)
        {
            var zone = AllZones[z];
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
