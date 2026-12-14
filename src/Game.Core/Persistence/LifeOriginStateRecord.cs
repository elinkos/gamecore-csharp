namespace Game.Core.Persistence;

public sealed record LifeOriginStateRecord(
    string? OriginId,
    string? PersonalityId,
    string? AmbitionId,
    string? CrisisId,
    string? EncounterId,
    IReadOnlyList<string>? TraitIds,
    IReadOnlyList<string>? HistoryEventIds,
    IReadOnlyDictionary<string, int>? Attributes = null,
    IReadOnlyDictionary<string, string>? SelectedTalentIdsByCharacter = null);
