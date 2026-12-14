using Game.Core.Definitions;

namespace Game.Application;

public sealed record BattleEncounterBattleResult(
    BattleEncounterRequest Request,
    BattleEncounterDeploymentDecision Deployment,
    IReadOnlyList<string> SelectedCharacterIds,
    string Outcome,
    string RunId)
{
    public string EncounterId => Request.EncounterId;

    public string BattleId => Request.BattleId;

    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    public BattleEncounterBattleResult(
        BattleEncounterRequest Request,
        BattleEncounterDeploymentDecision Deployment,
        IReadOnlyList<string> SelectedCharacterIds,
        bool IsWin,
        string RunId)
        : this(
            Request,
            Deployment,
            SelectedCharacterIds,
            IsWin ? BattleResultProjectionOutcomes.Win : BattleResultProjectionOutcomes.Lose,
            RunId)
    {
    }
}

public sealed record BattleEncounterProjectedBattleResult(
    BattleEncounterBattleResult BattleResult,
    BattleResultWritebackResult Projection)
{
    public string EncounterId => BattleResult.EncounterId;

    public string BattleId => BattleResult.BattleId;

    public IReadOnlyList<string> SelectedCharacterIds => BattleResult.SelectedCharacterIds;

    public string Outcome => BattleResult.Outcome;

    public bool IsWin => BattleResult.IsWin;
}

public sealed class BattleEncounterFlowService
{
    private static readonly IReadOnlySet<string> EmptyForbiddenCharacterIds =
        new HashSet<string>(StringComparer.Ordinal);

    private readonly GameSession _session;

    public BattleEncounterFlowService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public async ValueTask<BattleEncounterBattleResult> RunBattleAsync(
        ISpecialBattleRuntimeHost host,
        string encounterOrBattleId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterOrBattleId);
        return await RunBattleAsync(
            host,
            _session.BattleEncounterService.Resolve(encounterOrBattleId),
            cancellationToken);
    }

    public async ValueTask<BattleEncounterBattleResult> RunBattleAsync(
        ISpecialBattleRuntimeHost host,
        BattleEncounterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(request);

        var deployment = _session.BattleEncounterDeploymentService.Resolve(request);
        var selectedCharacterIds = await ResolveSelectedCharacterIdsAsync(
            host,
            deployment,
            cancellationToken);
        _session.BattleEncounterDeploymentService.ValidateSelectedCombatants(
            deployment,
            selectedCharacterIds);

        var runId = _session.BattleHistoryService.CreateRunId();
        var outcome = await host.RunBattleForOutcomeAsync(
            new OrdinaryBattleRequest(request.BattleId, selectedCharacterIds)
            {
                RunId = runId,
            },
            cancellationToken);
        var normalizedOutcome = BattleResultProjectionOutcomes.Normalize(outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(normalizedOutcome))
        {
            throw new InvalidOperationException($"Battle host returned unsupported outcome '{outcome}'.");
        }
        return new BattleEncounterBattleResult(
            request,
            deployment,
            selectedCharacterIds,
            normalizedOutcome,
            runId);
    }

    public async ValueTask<BattleEncounterProjectedBattleResult> RunProjectedBattleAsync(
        ISpecialBattleRuntimeHost host,
        BattleEncounterRequest request,
        CancellationToken cancellationToken = default)
    {
        var battleResult = await RunBattleAsync(host, request, cancellationToken);
        return ProjectBattleResult(battleResult);
    }

    public async ValueTask<BattleEncounterProjectedBattleResult> RunProjectedBattleAsync(
        ISpecialBattleRuntimeHost host,
        string encounterOrBattleId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterOrBattleId);
        return await RunProjectedBattleAsync(
            host,
            _session.BattleEncounterService.Resolve(encounterOrBattleId),
            cancellationToken);
    }

    public async ValueTask<BattleEncounterProjectedBattleResult> RunProjectedBattleAndHandleActionAsync(
        ISpecialBattleRuntimeHost battleHost,
        IGameActionResultHost actionResultHost,
        BattleEncounterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actionResultHost);

        var result = await RunProjectedBattleAsync(battleHost, request, cancellationToken);
        if (result.Projection.ActionResult is not null)
        {
            await actionResultHost.HandleActionResultAsync(
                result.Projection.ActionResult,
                cancellationToken);
        }

        return result;
    }

    public async ValueTask<BattleEncounterProjectedBattleResult> RunProjectedBattleAndHandleActionAsync(
        ISpecialBattleRuntimeHost battleHost,
        IGameActionResultHost actionResultHost,
        string encounterOrBattleId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterOrBattleId);
        return await RunProjectedBattleAndHandleActionAsync(
            battleHost,
            actionResultHost,
            _session.BattleEncounterService.Resolve(encounterOrBattleId),
            cancellationToken);
    }

    public BattleEncounterProjectedBattleResult ProjectBattleResult(
        BattleEncounterBattleResult battleResult)
    {
        ArgumentNullException.ThrowIfNull(battleResult);

        var projection = _session.BattleEncounterResultProjectionService.ApplyWriteback(
            battleResult.Request,
            battleResult.Outcome,
            battleResult.SelectedCharacterIds,
            runId: battleResult.RunId);
        return new BattleEncounterProjectedBattleResult(battleResult, projection);
    }

    private static async ValueTask<IReadOnlyList<string>> ResolveSelectedCharacterIdsAsync(
        ISpecialBattleRuntimeHost host,
        BattleEncounterDeploymentDecision deployment,
        CancellationToken cancellationToken)
    {
        if (!deployment.RequiresPlayerSelection)
        {
            return deployment.SelectedCharacterIds;
        }

        var selection = await host.SelectCombatantsAsync(
            new CombatantSelectionRequest(
                deployment.BattleId,
                EmptyForbiddenCharacterIds,
                deployment.Request.Encounter.Name ?? deployment.Request.Battle.Name)
            {
                RequiredCharacterIds = deployment.RequiredCharacterIds,
            },
            cancellationToken);
        return selection.ToArray();
    }
}
