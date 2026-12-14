using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Application.Composition;

namespace Game.Application;

public sealed record BattleEncounterDeploymentDecision(
    BattleEncounterRequest Request,
    bool RequiresPlayerSelection,
    IReadOnlyList<string> SelectedCharacterIds,
    IReadOnlySet<string> RequiredCharacterIds,
    int DeploySlotCount)
{
    public string EncounterId => Request.EncounterId;

    public string BattleId => Request.BattleId;
}

public sealed class BattleEncounterDeploymentService
{
    private readonly BattleModuleContext _context;

    public BattleEncounterDeploymentService(BattleModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    // 经模块 context 读取当前状态，读档 ReplaceState 后自动指向新 GameState（不捕获旧引用）。
    private GameState State => _context.State;
    private int PlayerTeam => _context.Config.BattlePlayerTeam;

    public BattleEncounterDeploymentDecision Resolve(BattleEncounterRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var deployment = request.Encounter.Deployment ?? new BattleEncounterDeploymentDefinition();
        var deploySlotCount = CountPlayerDeploySlots(request.Battle);
        var requiredCharacterIds = ResolveRequiredCharacterIds(request.Battle, deployment);
        if (deploySlotCount <= 0)
        {
            ValidateRequiredCharactersArePartyMembers(request, requiredCharacterIds);

            return new BattleEncounterDeploymentDecision(
                request,
                RequiresPlayerSelection: false,
                SelectedCharacterIds: [],
                RequiredCharacterIds: requiredCharacterIds,
                DeploySlotCount: deploySlotCount);
        }

        if (requiredCharacterIds.Count > deploySlotCount)
        {
            throw new InvalidOperationException(
                $"Battle encounter '{request.EncounterId}' requires {requiredCharacterIds.Count} characters but battle '{request.BattleId}' only has {deploySlotCount} player deployment slots.");
        }

        ValidateRequiredCharactersArePartyMembers(request, requiredCharacterIds);

        if (deployment.AllowSelection)
        {
            return new BattleEncounterDeploymentDecision(
                request,
                RequiresPlayerSelection: true,
                SelectedCharacterIds: [],
                RequiredCharacterIds: requiredCharacterIds,
                DeploySlotCount: deploySlotCount);
        }

        return new BattleEncounterDeploymentDecision(
            request,
            RequiresPlayerSelection: false,
            SelectedCharacterIds: AutoSelectCharacters(requiredCharacterIds, deploySlotCount),
            RequiredCharacterIds: requiredCharacterIds,
            DeploySlotCount: deploySlotCount);
    }

    public void ValidateSelectedCombatants(
        BattleEncounterDeploymentDecision decision,
        IReadOnlyList<string> selectedCharacterIds)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(selectedCharacterIds);

        if (decision.DeploySlotCount <= 0)
        {
            if (selectedCharacterIds.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{decision.EncounterId}' does not expose player deployment slots but received selected combatants.");
            }

            return;
        }

        if (selectedCharacterIds.Count == 0)
        {
            throw new InvalidOperationException(
                $"Battle encounter '{decision.EncounterId}' requires at least one selected combatant.");
        }

        if (selectedCharacterIds.Count > decision.DeploySlotCount)
        {
            throw new InvalidOperationException(
                $"Battle encounter '{decision.EncounterId}' selects {selectedCharacterIds.Count} combatants but only {decision.DeploySlotCount} deploy slots are available.");
        }

        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var characterId in selectedCharacterIds)
        {
            if (string.IsNullOrWhiteSpace(characterId))
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{decision.EncounterId}' selected an empty combatant id.");
            }

            if (!unique.Add(characterId))
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{decision.EncounterId}' selected duplicated combatant '{characterId}'.");
            }

            if (!State.Party.ContainsMember(characterId))
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{decision.EncounterId}' selected character '{characterId}' that is not in the current party.");
            }
        }

        foreach (var requiredCharacterId in decision.RequiredCharacterIds)
        {
            if (!unique.Contains(requiredCharacterId))
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{decision.EncounterId}' requires character '{requiredCharacterId}' in selected combatants.");
            }
        }
    }

    private IReadOnlyList<string> AutoSelectCharacters(
        IReadOnlySet<string> requiredCharacterIds,
        int deploySlotCount)
    {
        var selected = new HashSet<string>(requiredCharacterIds, StringComparer.Ordinal);
        foreach (var member in State.Party.Members)
        {
            if (selected.Count >= deploySlotCount)
            {
                break;
            }

            selected.Add(member.Id);
        }

        var ordered = State.Party.Members
            .Where(member => selected.Contains(member.Id))
            .Select(member => member.Id)
            .ToArray();

        if (ordered.Length == 0)
        {
            throw new InvalidOperationException("Battle deployment requires at least one current party member.");
        }

        return ordered;
    }

    private void ValidateRequiredCharactersArePartyMembers(
        BattleEncounterRequest request,
        IReadOnlySet<string> requiredCharacterIds)
    {
        foreach (var characterId in requiredCharacterIds)
        {
            if (!State.Party.ContainsMember(characterId))
            {
                throw new InvalidOperationException(
                    $"Battle encounter '{request.EncounterId}' requires character '{characterId}' to be in the current party.");
            }
        }
    }

    private IReadOnlySet<string> ResolveRequiredCharacterIds(
        BattleDefinition battle,
        BattleEncounterDeploymentDefinition deployment)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        AddRequiredCharacterIds(required, battle.RequiredCharacterIds);
        AddRequiredCharacterIds(required, deployment.RequiredCharacterIds);
        return required;
    }

    private static void AddRequiredCharacterIds(
        ISet<string> target,
        IEnumerable<string> characterIds)
    {
        foreach (var characterId in characterIds)
        {
            if (!string.IsNullOrWhiteSpace(characterId))
            {
                target.Add(characterId.Trim());
            }
        }
    }

    private int CountPlayerDeploySlots(BattleDefinition battle)
    {
        BattleDeploymentRules.EnsureValidPlayerDeploySlots(
            battle,
            PlayerTeam,
            $"Battle '{battle.Id}'");
        return BattleDeploymentRules.CountPlayerDeploySlots(battle, PlayerTeam);
    }
}
