using Game.Core.Definitions;

namespace Game.Core.Model.Character;

public sealed record ResolvedCharacterAppearance(
    string? Portrait,
    string? DialogueBust);
