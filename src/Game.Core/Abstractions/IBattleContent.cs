using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;

namespace Game.Foundation.Abstractions;

public interface IBattleContent
{
    BattleAiProfileDefinition GetBattleAiProfile(string id);
    bool TryGetBattleAiProfile(string id, [NotNullWhen(true)] out BattleAiProfileDefinition? definition);
    IReadOnlyCollection<BattleAiProfileDefinition> GetBattleAiProfiles();

    BattleDefinition GetBattle(string id);
    bool TryGetBattle(string id, [NotNullWhen(true)] out BattleDefinition? definition);
    IReadOnlyCollection<BattleDefinition> GetBattles();

    BattleEncounterDefinition GetBattleEncounter(string id);
    bool TryGetBattleEncounter(string id, [NotNullWhen(true)] out BattleEncounterDefinition? definition);
    IReadOnlyCollection<BattleEncounterDefinition> GetBattleEncounters();
}
