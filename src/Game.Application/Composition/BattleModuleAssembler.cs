using Game.Foundation.Abstractions;

namespace Game.Application.Composition;

public sealed record BattleModule(
    BattleService Service,
    BattleEncounterService Encounters,
    BattleEncounterDeploymentService Deployment,
    BattleEncounterResultProjectionService ResultProjection,
    BattleEncounterResultPreviewService ResultPreview,
    BattleEncounterFlowService EncounterFlow,
    BattleHistoryService History,
    BattleReportService Reports,
    BattleReplayDiagnosticService ReplayDiagnostics,
    BattleReplayPlaybackService ReplayPlayback,
    BattleObjectivePreviewService ObjectivePreview,
    BattleAiTurnService AiTurns,
    BattleItemUseService ItemUse,
    SpecialBattleService SpecialBattles);

public static class BattleModuleAssembler
{
    public static BattleModule Create(
        GameSession session,
        BattleModuleContext context,
        IContentRepository content)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);

        var encounters = new BattleEncounterService(context);
        var history = new BattleHistoryService(context);
        var reports = new BattleReportService(session);
        var replayDiagnostics = new BattleReplayDiagnosticService(reports.GetReport);
        var replayPlayback = new BattleReplayPlaybackService(session);
        var objectivePreview = new BattleObjectivePreviewService(session);
        var aiTurns = new BattleAiTurnService(session);
        var itemUse = new BattleItemUseService(session);
        var service = new BattleService(session, session.RandomService);
        var deployment = new BattleEncounterDeploymentService(context);
        var resultProjection = new BattleEncounterResultProjectionService(session);
        var resultPreview = new BattleEncounterResultPreviewService(
            encounters,
            content,
            content,
            content,
            content,
            content);
        var encounterFlow = new BattleEncounterFlowService(session);
        var specialBattles = new SpecialBattleService(session);

        return new BattleModule(
            service,
            encounters,
            deployment,
            resultProjection,
            resultPreview,
            encounterFlow,
            history,
            reports,
            replayDiagnostics,
            replayPlayback,
            objectivePreview,
            aiTurns,
            itemUse,
            specialBattles);
    }
}
