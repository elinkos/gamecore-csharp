namespace Game.Foundation.Persistence;

public sealed record GameExtensionStateRecord(
    IReadOnlyDictionary<string, string> Entries);
