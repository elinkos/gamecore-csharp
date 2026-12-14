using Game.Core.Definitions;

namespace Game.Core.Model.Character;

public static class CharacterAppearanceResolver
{
    public static ResolvedCharacterAppearance Resolve(CharacterDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var appearance = definition.Appearance;
        return new ResolvedCharacterAppearance(
            FirstNonEmpty(appearance?.Portrait, definition.Portrait),
            FirstNonEmpty(appearance?.DialogueBust, appearance?.Portrait, definition.Portrait));
    }

    public static ResolvedCharacterAppearance Resolve(CharacterInstance character)
    {
        ArgumentNullException.ThrowIfNull(character);
        var definition = character.Definition;
        var resolved = Resolve(definition);
        var portraitOverride = IsExplicitOverride(character.Portrait, definition.Portrait)
            ? character.Portrait
            : null;
        return resolved with
        {
            Portrait = FirstNonEmpty(portraitOverride, resolved.Portrait),
            DialogueBust = FirstNonEmpty(portraitOverride, resolved.DialogueBust, resolved.Portrait),
        };
    }

    private static bool IsExplicitOverride(string? value, string? definitionValue) =>
        !string.IsNullOrWhiteSpace(value) &&
        !string.Equals(value.Trim(), definitionValue?.Trim(), StringComparison.Ordinal);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value))?.Trim();
}
