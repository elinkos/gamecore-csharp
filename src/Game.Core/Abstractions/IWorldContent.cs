using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;

namespace Game.Foundation.Abstractions;

public interface IWorldContent
{
    IReadOnlyCollection<MapDefinition> GetMaps();
    MapDefinition GetMap(string id);
    bool TryGetMap(string id, [NotNullWhen(true)] out MapDefinition? definition);

    IReadOnlyCollection<MudRoomDefinition> GetMudRooms();
    bool TryGetMudRoom(string id, [NotNullWhen(true)] out MudRoomDefinition? definition);

    IReadOnlyCollection<WorldZoneDefinition> GetWorldZones();
    bool TryGetWorldZone(string id, [NotNullWhen(true)] out WorldZoneDefinition? definition);

    IReadOnlyCollection<WorldNpcDefinition> GetWorldNpcs();
    WorldNpcDefinition GetWorldNpc(string id);
    bool TryGetWorldNpc(string id, [NotNullWhen(true)] out WorldNpcDefinition? definition);
    IReadOnlyCollection<WorldNpcDefinition> GetWorldNpcsByZone(string zoneId);

    WorldNpcBattleDefinition GetWorldNpcBattle(string npcId);
    bool TryGetWorldNpcBattle(string npcId, [NotNullWhen(true)] out WorldNpcBattleDefinition? definition);
    IReadOnlyCollection<WorldNpcBattleDefinition> GetWorldNpcBattles();

    IReadOnlyList<WorldNpcEncounterRuleDefinition> GetWorldNpcEncounterRules();
    IReadOnlyList<WorldTriggerDefinition> GetWorldTriggers();
}
