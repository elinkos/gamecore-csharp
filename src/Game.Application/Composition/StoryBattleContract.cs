namespace Game.Application.Composition;

public sealed class StoryBattleContract
{
    public StoryBattleContract(
        BattleEncounterService encounters,
        BattleEncounterResultProjectionService projections)
    {
        Encounters = encounters ?? throw new ArgumentNullException(nameof(encounters));
        Projections = projections ?? throw new ArgumentNullException(nameof(projections));
    }

    public BattleEncounterService Encounters { get; }
    public BattleEncounterResultProjectionService Projections { get; }
}
