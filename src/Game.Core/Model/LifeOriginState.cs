using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class LifeOriginState
{
    public const string OriginSlot = "origin";
    public const string PersonalitySlot = "personality";
    public const string AmbitionSlot = "ambition";
    public const string CrisisSlot = "crisis";
    public const string EncounterSlot = "encounter";
    public const string TraitSlot = "trait";
    public const string HistorySlot = "history";

    private readonly List<string> _traitIds = [];
    private readonly List<string> _historyEventIds = [];
    private readonly Dictionary<string, int> _attributes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _selectedTalentIdsByCharacter = new(StringComparer.Ordinal);

    public string? OriginId { get; private set; }
    public string? PersonalityId { get; private set; }
    public string? AmbitionId { get; private set; }
    public string? CrisisId { get; private set; }
    public string? EncounterId { get; private set; }
    public IReadOnlyList<string> TraitIds => _traitIds;
    public IReadOnlyList<string> HistoryEventIds => _historyEventIds;
    public IReadOnlyDictionary<string, int> Attributes => _attributes;
    public IReadOnlyDictionary<string, string> SelectedTalentIdsByCharacter => _selectedTalentIdsByCharacter;

    public static LifeOriginState Restore(LifeOriginStateRecord? record)
    {
        if (record is null)
        {
            return new LifeOriginState();
        }

        var state = new LifeOriginState
        {
            OriginId = NormalizeOptionalId(record.OriginId),
            PersonalityId = NormalizeOptionalId(record.PersonalityId),
            AmbitionId = NormalizeOptionalId(record.AmbitionId),
            CrisisId = NormalizeOptionalId(record.CrisisId),
            EncounterId = NormalizeOptionalId(record.EncounterId),
        };

        foreach (var traitId in record.TraitIds ?? [])
        {
            state.AddTrait(traitId);
        }

        foreach (var historyEventId in record.HistoryEventIds ?? [])
        {
            state.AddHistoryEvent(historyEventId);
        }

        foreach (var (attributeId, value) in record.Attributes ?? new Dictionary<string, int>())
        {
            state.SetAttribute(attributeId, value);
        }

        foreach (var (characterId, talentId) in record.SelectedTalentIdsByCharacter ?? new Dictionary<string, string>())
        {
            state.SetSelectedTalent(characterId, talentId);
        }

        return state;
    }

    public string? GetChoice(string slot) =>
        NormalizeSlot(slot) switch
        {
            OriginSlot => OriginId,
            PersonalitySlot => PersonalityId,
            AmbitionSlot => AmbitionId,
            CrisisSlot => CrisisId,
            EncounterSlot => EncounterId,
            TraitSlot or HistorySlot => null,
            _ => throw CreateUnsupportedSlotException(slot),
        };

    public void SetEntry(string slot, string id)
    {
        var normalizedSlot = NormalizeSlot(slot);
        id = NormalizeRequiredId(id);

        switch (normalizedSlot)
        {
            case OriginSlot:
                OriginId = id;
                break;
            case PersonalitySlot:
                PersonalityId = id;
                break;
            case AmbitionSlot:
                AmbitionId = id;
                break;
            case CrisisSlot:
                CrisisId = id;
                break;
            case EncounterSlot:
                EncounterId = id;
                break;
            case TraitSlot:
                AddUnique(_traitIds, id);
                break;
            case HistorySlot:
                AddUnique(_historyEventIds, id);
                break;
            default:
                throw CreateUnsupportedSlotException(slot);
        }
    }

    public void AddTrait(string traitId) => AddUnique(_traitIds, NormalizeRequiredId(traitId));

    public void AddHistoryEvent(string historyEventId) =>
        AddUnique(_historyEventIds, NormalizeRequiredId(historyEventId));

    public string? GetSelectedTalent(string characterId)
    {
        characterId = NormalizeRequiredId(characterId);
        return _selectedTalentIdsByCharacter.GetValueOrDefault(characterId);
    }

    public void SetSelectedTalent(string characterId, string talentId)
    {
        characterId = NormalizeRequiredId(characterId);
        talentId = NormalizeRequiredId(talentId);
        _selectedTalentIdsByCharacter[characterId] = talentId;
    }

    public int GetAttribute(string attributeId)
    {
        attributeId = NormalizeRequiredId(attributeId);
        return _attributes.GetValueOrDefault(attributeId);
    }

    public void ChangeAttribute(string attributeId, int delta)
    {
        attributeId = NormalizeRequiredId(attributeId);
        var value = checked(GetAttribute(attributeId) + delta);
        if (value == 0)
        {
            _attributes.Remove(attributeId);
            return;
        }

        _attributes[attributeId] = value;
    }

    public void SetAttribute(string attributeId, int value)
    {
        attributeId = NormalizeRequiredId(attributeId);
        if (value == 0)
        {
            _attributes.Remove(attributeId);
            return;
        }

        _attributes[attributeId] = value;
    }

    public LifeOriginStateRecord ToRecord() =>
        new(
            OriginId,
            PersonalityId,
            AmbitionId,
            CrisisId,
            EncounterId,
            _traitIds.OrderBy(static id => id, StringComparer.Ordinal).ToArray(),
            _historyEventIds.OrderBy(static id => id, StringComparer.Ordinal).ToArray(),
            _attributes
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal),
            _selectedTalentIdsByCharacter
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));

    public static string NormalizeSlot(string slot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slot);
        return slot.Trim() switch
        {
            OriginSlot or "birth" or "出身" => OriginSlot,
            PersonalitySlot or "性格" => PersonalitySlot,
            AmbitionSlot or "志向" => AmbitionSlot,
            CrisisSlot or "危机" => CrisisSlot,
            EncounterSlot or "奇遇" => EncounterSlot,
            TraitSlot or "tag" or "trait_id" or "特质" => TraitSlot,
            HistorySlot or "event" or "history_event" or "履历" or "经历" => HistorySlot,
            var unknown => unknown,
        };
    }

    private static string? NormalizeOptionalId(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : id.Trim();

    private static string NormalizeRequiredId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return id.Trim();
    }

    private static void AddUnique(List<string> ids, string id)
    {
        if (!ids.Contains(id, StringComparer.Ordinal))
        {
            ids.Add(id);
        }
    }

    private static InvalidOperationException CreateUnsupportedSlotException(string slot) =>
        new($"Unsupported life origin slot '{slot}'.");
}
