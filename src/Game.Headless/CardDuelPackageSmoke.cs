using Game.Application;
using Game.Content.Games;
using Game.Content.Loading;
using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Headless;

/// <summary>
/// 第二游戏包（cardduel）的真实 CLI 冒烟：内容装载 → 会话级 GameId → 存档/读档
/// → 读档生命周期清理 → 恢复 → 旧令牌拒绝 → 完成。
/// 不使用测试夹具或手工 with { GameId }；全部走生产入口。
/// </summary>
internal static class CardDuelPackageSmoke
{
    private const string RestoreRequiredCode = "card_duel_restore_required";

    public static CardDuelPackageSmokeResult Run(HeadlessOptions options, IDiagnosticLogger logger)
    {
        var package = CardDuelGamePackage.LoadContent(new FileSystemContentSource(options.DataDirectory));
        if (!string.Equals(package.Identity?.GameId, CardDuelGamePackage.Identity.GameId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Card duel package smoke expected gameId '{CardDuelGamePackage.Identity.GameId}' " +
                $"but loaded '{package.Identity?.GameId ?? "<missing>"}'.");
        }

        // 第二包只有牌组内容；共享会话仍需要一个内容仓储，空包可安全构建空仓储。
        var repository = new JsonContentLoader().LoadFromPackage(
            new ContentPackage(),
            CardDuelGamePackage.Identity);
        var random = new DeterministicRandomService(20261108);
        var session = new GameSession(
            new GameState(),
            repository,
            logger,
            contentPackageIdentity: CardDuelGamePackage.Identity,
            randomService: random);

        var activity = CardDuelGamePackage.CreateActivity(
            package,
            random,
            activityId: "cardduel_cli_run");
        var started = session.CardDuelService.StartDuelWithActivity(activity);
        var startPhase = started.Phase.ToString();
        var openingHandCount = started.State?.PlayerHand.Count ?? -1;
        var staleToken = started.Token;

        var saveGame = session.SaveGameService.CreateSave();
        if (!string.Equals(saveGame.GameId, CardDuelGamePackage.Identity.GameId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Card duel save game has GameId '{saveGame.GameId ?? "<missing>"}'.");
        }

        session.SaveGameService.LoadSave(saveGame);
        var activeClearedAfterLoad = session.CardDuelService.Active is null;
        var snapshotBeforeGuards = session.State.CardDuel;

        AssertRestoreRequired(
            () => session.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Draw)),
            "Dispatch");
        AssertRestoreRequired(
            () => session.CardDuelService.StartDuel(),
            "StartDuel");
        if (!ReferenceEquals(snapshotBeforeGuards, session.State.CardDuel))
        {
            throw new InvalidOperationException(
                "Card duel restore-required guards mutated the loaded snapshot.");
        }

        var restored = session.CardDuelService.RestoreDuel()
            ?? throw new InvalidOperationException(
                "Card duel smoke expected an in-progress snapshot after load.");
        var restoredHandCount = restored.State?.PlayerHand.Count ?? -1;
        var staleResult = restored.Dispatch(new CardDuelCommand(CardDuelCommand.Draw), staleToken);
        var staleTokenRejected =
            !staleResult.Accepted &&
            string.Equals(
                staleResult.RejectionCode,
                GameplayCommandResult.RejectionStaleInput,
                StringComparison.Ordinal);

        session.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));
        var completionPhase = restored.Phase.ToString();

        var result = new CardDuelPackageSmokeResult(
            GameId: CardDuelGamePackage.Identity.GameId,
            StartPhase: startPhase,
            OpeningHandCount: openingHandCount,
            ActiveClearedAfterLoad: activeClearedAfterLoad,
            RestoredHandCount: restoredHandCount,
            StaleTokenRejected: staleTokenRejected,
            CompletionPhase: completionPhase);

        EnsureExpected(result);
        return result;
    }

    private static void AssertRestoreRequired(Action action, string operation)
    {
        try
        {
            action();
        }
        catch (InvalidOperationException exception)
            when (exception.Message.Contains(RestoreRequiredCode, StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Card duel smoke expected '{operation}' to reject with {RestoreRequiredCode}.");
    }

    private static void EnsureExpected(CardDuelPackageSmokeResult result)
    {
        if (result.StartPhase != GameplayActivityPhase.Running.ToString())
        {
            throw new InvalidOperationException(
                $"Card duel smoke expected start phase Running, got {result.StartPhase}.");
        }

        if (result.OpeningHandCount != 2)
        {
            throw new InvalidOperationException(
                $"Card duel smoke expected 2 opening cards, got {result.OpeningHandCount}.");
        }

        if (!result.ActiveClearedAfterLoad)
        {
            throw new InvalidOperationException(
                "Card duel smoke expected the old active activity to be cleared after load.");
        }

        if (result.RestoredHandCount != 2)
        {
            throw new InvalidOperationException(
                $"Card duel smoke expected 2 restored cards, got {result.RestoredHandCount}.");
        }

        if (!result.StaleTokenRejected)
        {
            throw new InvalidOperationException(
                "Card duel smoke expected the pre-load token to be rejected after restore.");
        }

        if (result.CompletionPhase != GameplayActivityPhase.Completed.ToString())
        {
            throw new InvalidOperationException(
                $"Card duel smoke expected completion phase Completed, got {result.CompletionPhase}.");
        }
    }
}

public sealed record CardDuelPackageSmokeResult(
    string GameId,
    string StartPhase,
    int OpeningHandCount,
    bool ActiveClearedAfterLoad,
    int RestoredHandCount,
    bool StaleTokenRejected,
    string CompletionPhase);
