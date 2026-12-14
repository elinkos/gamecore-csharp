using Game.Core.Romance;

namespace Game.Core.Persistence;

public sealed record RomanceStateRecord(
    IReadOnlyDictionary<string, RomanceTargetRecord>? Targets);

public sealed record RomanceTargetRecord(
    int Affection,
    int Trust,
    int Jealousy,
    RomanceStage Stage,
    IReadOnlyList<string>? Flags = null);
