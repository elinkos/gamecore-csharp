using Game.Application;
using Game.Content.Loading;
using Game.Core.Affix;
using Game.Core.Cultivation;
using Game.Core.Model;

namespace Game.Tests;

[Trait("Scope", "HostRepo")]
public sealed class CultivationServiceTests
{
    [Fact]
    public void Tick_MoxiuPath_IncreasesHeartDemon()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);
        var character = TestContentFactory.CreateCharacterInstance(
            "hero",
            TestContentFactory.CreateCharacterDefinition(
                "hero",
                stats: new Dictionary<StatType, int>
                {
                    [StatType.Wuxing] = 10,
                }));

        session.CultivationService.Tick(character, "moxiu");

        Assert.Equal(HeartDemonCalculator.PracticeDemonicArtDaily, character.HeartDemonState.Value);
    }

    [Fact]
    public void CultivationPathPassive_Chanxiu_PopulatesDefenceBonus()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);
        var character = TestContentFactory.CreateCharacterInstance(
            "hero",
            TestContentFactory.CreateCharacterDefinition(
                "hero",
                stats: new Dictionary<StatType, int> { [StatType.Defence] = 100 }));

        session.CultivationService.GetOrCreateState(character, "chanxiu");

        var defenceAffix = character.CachedPathPassiveAffixes
            .OfType<StatModifierAffix>()
            .FirstOrDefault(affix => affix.Stat == StatType.Defence);
        Assert.NotNull(defenceAffix);
        Assert.Equal(0.15, defenceAffix.Value.Delta);
        Assert.Equal(115d, character.GetStat(StatType.Defence), 6);
    }

    [Fact]
    public void LearnExternalSkill_WithPathId_OpensCultivationPath()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);
        var character = TestContentFactory.CreateCharacterInstance(
            "hero",
            TestContentFactory.CreateCharacterDefinition("hero"));

        session.CharacterService.LearnExternalSkill(character, "基础拳法");

        Assert.True(character.CultivationStates.ContainsKey("tong"));
    }

    [Fact]
    public void LearnExternalSkill_WithoutPathId_DoesNotOpenPath()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);
        var character = TestContentFactory.CreateCharacterInstance(
            "hero",
            TestContentFactory.CreateCharacterDefinition("hero"));

        session.CharacterService.LearnExternalSkill(character, "灵猴爪");

        Assert.Empty(character.CultivationStates);
    }
}
