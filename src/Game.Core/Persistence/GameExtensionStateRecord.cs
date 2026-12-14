namespace Game.Core.Persistence;

public sealed record GameExtensionStateRecord(
    IReadOnlyDictionary<string, string> Entries);
