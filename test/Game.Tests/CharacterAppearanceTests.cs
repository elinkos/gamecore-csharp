using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Character;

namespace Game.Tests;

public sealed class CharacterAppearanceTests
{
    [Fact]
    public void DefinitionAppearanceOverridesLegacyVisualDefaults()
    {
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            portrait: "legacy.portrait",
            model: "legacy.model",
            appearance: new CharacterAppearanceDefinition(
                Portrait: "portrait.hero",
                DialogueBust: "bust.hero"));

        var appearance = CharacterAppearanceResolver.Resolve(definition);

        Assert.Equal("portrait.hero", appearance.Portrait);
        Assert.Equal("bust.hero", appearance.DialogueBust);
    }

    [Fact]
    public void ExplicitInstanceOverridesRemainCompatibleWithExistingSaves()
    {
        var definition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            portrait: "legacy.portrait",
            model: "legacy.model",
            appearance: new CharacterAppearanceDefinition(
                Portrait: "portrait.hero",
                DialogueBust: "bust.hero"));
        var character = TestContentFactory.CreateCharacterInstance("hero", definition);
        character.Portrait = "saved.portrait";

        var appearance = CharacterAppearanceResolver.Resolve(character);

        Assert.Equal("saved.portrait", appearance.Portrait);
        Assert.Equal("saved.portrait", appearance.DialogueBust);
    }
}
