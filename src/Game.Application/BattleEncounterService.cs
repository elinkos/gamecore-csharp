using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Application.Composition;

namespace Game.Application;

public sealed record BattleEncounterRequest(
    BattleEncounterDefinition Encounter,
    BattleDefinition Battle)
{
    public string EncounterId => Encounter.Id;

    public string BattleId => Battle.Id;
}

public sealed class BattleEncounterService
{
    private readonly BattleModuleContext _context;

    public BattleEncounterService(BattleModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private IBattleContent ContentRepository => _context.Content;

    public bool TryResolve(
        string encounterOrBattleId,
        out BattleEncounterRequest? request,
        out string? failureReason)
    {
        request = null;
        failureReason = null;

        if (string.IsNullOrWhiteSpace(encounterOrBattleId))
        {
            failureReason = "Battle encounter id cannot be empty.";
            return false;
        }

        var encounterId = encounterOrBattleId.Trim();
        if (!ContentRepository.TryGetBattleEncounter(encounterId, out var encounter))
        {
            failureReason = $"Battle encounter or battle '{encounterId}' does not exist.";
            return false;
        }

        if (!ContentRepository.TryGetBattle(encounter.BattleId, out var battle))
        {
            failureReason = $"Battle encounter '{encounter.Id}' references missing battle '{encounter.BattleId}'.";
            return false;
        }

        request = new BattleEncounterRequest(encounter, battle);
        return true;
    }

    public BattleEncounterRequest Resolve(string encounterOrBattleId)
    {
        if (TryResolve(encounterOrBattleId, out var request, out var failureReason))
        {
            return request!;
        }

        throw new InvalidOperationException(failureReason);
    }
}
