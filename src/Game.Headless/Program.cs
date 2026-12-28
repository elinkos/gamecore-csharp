using System.Text.Json;
using Game.Application;
using Game.Content.Games;
using Game.Content.Loading;
using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Duel;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Online;

namespace Game.Headless;

public static class Program
{
    private const string DefaultDataDirectory = "data";
    private const string GameConfigFileName = "game-config.json";
    private const string SmokeConfigFileName = "smoke-config.json";
    private const int SmokeIssueSampleLimit = 10;

    private static readonly IReadOnlyDictionary<string, Func<HeadlessOptions, IDiagnosticLogger, Task<int>>> PackageRunners =
        new Dictionary<string, Func<HeadlessOptions, IDiagnosticLogger, Task<int>>>(StringComparer.OrdinalIgnoreCase)
        {
            [CardDuelGamePackage.Identity.GameId] = RunCardDuelSmokeEntryAsync,
            [ContentPackageIdentity.Current.GameId] = RunRpgSmokeEntryAsync,
        };

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var options = HeadlessOptions.Parse(args);
            IDiagnosticLogger logger = options.JsonOutput
                ? NullDiagnosticLogger.Instance
                : new ConsoleDiagnosticLogger();

            var runner = ResolvePackageRunner(options);
            return await runner(options, logger);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static Func<HeadlessOptions, IDiagnosticLogger, Task<int>> ResolvePackageRunner(HeadlessOptions options)
    {
        if (PackageRunners.TryGetValue(options.GameId, out var runner))
        {
            return runner;
        }

        // Data-driven custom RPG packages declare game-config.json (and optionally content-package.json)
        // in the data directory rather than requiring a hardcoded branch in Headless.
        var fullDataDirectory = Path.GetFullPath(options.DataDirectory);
        if (Directory.Exists(fullDataDirectory) &&
            File.Exists(Path.Combine(fullDataDirectory, GameConfigFileName)))
        {
            var declaredIdentity = ContentPackageReader.ReadIdentity(new FileSystemContentSource(fullDataDirectory));
            if (declaredIdentity is null ||
                string.Equals(declaredIdentity.GameId, options.GameId, StringComparison.OrdinalIgnoreCase))
            {
                return RunRpgSmokeEntryAsync;
            }
        }

        throw new InvalidOperationException($"Unsupported game: {options.GameId}");
    }

    private static Task<int> RunCardDuelSmokeEntryAsync(HeadlessOptions options, IDiagnosticLogger logger)
    {
        var cardDuelResult = CardDuelPackageSmoke.Run(options, logger);
        PrintCardDuelResult(cardDuelResult, options.JsonOutput);
        return Task.FromResult(0);
    }

    private static async Task<int> RunRpgSmokeEntryAsync(HeadlessOptions options, IDiagnosticLogger logger)
    {
        var result = await RunSmokeAsync(options, logger);
        var exportPath = string.IsNullOrWhiteSpace(options.ExportPath)
            ? null
            : WriteContentToolingExport(BuildContentToolingExport(options, result), options.ExportPath);
        PrintResult(result, options.JsonOutput);
        if (!options.JsonOutput && exportPath is not null)
        {
            Console.WriteLine($"Content tooling export: {exportPath}");
        }

        return result.FrameworkReady ? 0 : 2;
    }

    private static async Task<SmokeResult> RunSmokeAsync(
        HeadlessOptions options,
        IDiagnosticLogger logger)
    {
        var dataDirectory = Path.GetFullPath(options.DataDirectory);
        var contentPackage = new JsonContentLoader().LoadPackageFromDirectory(dataDirectory);
        var repository = new JsonContentLoader().LoadFromPackage(contentPackage);
        var config = LoadGameConfig(dataDirectory);
        var smokeConfigPath = ResolveSmokeConfigPath(options, dataDirectory);
        var smokeConfig = LoadSmokeConfig(smokeConfigPath);
        var initialPartyIds = options.InitialPartyIds.Count > 0
            ? options.InitialPartyIds
            : smokeConfig.InitialPartyIds.Count > 0
                ? smokeConfig.InitialPartyIds
            : config.InitialPartyCharacterIds;
        var state = new NewGameStateFactory(repository, config).Create(initialPartyIds);
        if (smokeConfig.InitialSilver > 0)
        {
            state.Currency.AddSilver(smokeConfig.InitialSilver);
        }

        var session = new GameSession(
            state,
            repository,
            logger,
            config: config,
            onlineService: BuildOnlineService(options, logger),
            // smoke 确定性：固定随机种子（卡牌对决等随机玩法场景可重复验证）。
            randomService: new DeterministicRandomService(20261106));

        var storyInvocation = await session.StoryService.CommandLine.ExecuteAsync(
            ResolveStoryCommandLine(smokeConfig),
            CancellationToken.None);

        var mudRooms = session.MudCommandService.GetRooms();
        var mudResult = EnterSmokeMudRoom(session, mudRooms, smokeConfig);
        var mudActionCount = ResolveSmokeMudActionCount(session);
        var shopResult = OpenSmokeShop(session, smokeConfig);
        var battleResult = BuildSmokeBattle(session, smokeConfig);
        var itemUseResult = RunSmokeItemUse(session, smokeConfig);
        var battleProjectionResult = RunSmokeBattleProjection(session, smokeConfig);
        var battleTopologyResult = RunSmokeBattleTopology(session, smokeConfig);
        var cardDuelResult = RunSmokeCardDuel(session);
        var battleResultProjectionCoverage = session.BattleEncounterResultPreviewService.GetCoverage();
        var worldLocationProjection = session.WorldLocationProjectionService.BuildProjection();
        var worldInteractionDiagnostics = session.WorldInteractionContentDiagnosticService.Scan();
        var gameplayLoopSnapshot = session.GameplayLoopService.GetSnapshot();
        var storyPresentation = session.StoryPresentationService.BuildReport();
        var storyInvocationAudit = session.StoryInvocationAuditService.Audit();
        var frameworkReadiness = session.GameFrameworkReadinessService.Scan();
        var onlineReadinessCheckCount = frameworkReadiness.Checks.Count(static check => check.Area == "online");
        var onlineReadinessPassedCount = frameworkReadiness.Checks.Count(static check => check.Area == "online" && check.Passed);
        var onlineReadinessIssueCount = frameworkReadiness.Issues.Count(static issue =>
            issue.Area == "online" &&
            issue.Category == GameFrameworkReadinessService.CategoryFramework &&
            issue.Severity == GameFrameworkReadinessService.SeverityError);

        var saveGame = session.SaveGameService.CreateSave();
        session.SaveGameService.LoadSave(saveGame);
        // 第二宿主玩法 contract 验证（roadmap Step 10）：读档后恢复进行中的卡局并继续命令。
        var cardDuelRestored = session.CardDuelService.RestoreDuel();
        var cardDuelRestoredHandCount = cardDuelRestored?.State?.PlayerHand.Count ?? -1;

        OnlineRefreshResult? onlineResult = null;
        if (options.OnlineUrl is not null)
        {
            onlineResult = await session.OnlinePlatformService.RefreshAsync();
        }

        return new SmokeResult(
            DataDirectory: dataDirectory,
            GameId: (contentPackage.Identity ?? ContentPackageIdentity.Current).GameId,
            SmokeConfigPath: smokeConfigPath ?? string.Empty,
            ContentPackageIdentity: contentPackage.Identity ?? ContentPackageIdentity.Current,
            LoadedSourceCount: contentPackage.LoadedSources.Count,
            CardDuelPhase: cardDuelResult.Phase,
            CardDuelPlayerHandCount: cardDuelResult.PlayerHandCount,
            CardDuelDeckCount: cardDuelResult.DeckCount,
            CardDuelEventCount: cardDuelResult.EventCount,
            CardDuelRestoredHandCount: cardDuelRestoredHandCount,
            WorldviewId: session.WorldviewService.ActiveWorldviewId,
            PartyCount: session.State.Party.Members.Count,
            CharacterCount: repository.GetCharacters().Count,
            ItemCount: repository.GetItems().Count,
            ShopCount: repository.GetShops().Count,
            BattleCount: repository.GetBattles().Count,
            BattleEncounterCount: repository.GetBattleEncounters().Count,
            StorySegmentCount: repository.GetStorySegments().Count,
            StoryPresentationDialogueCount: storyPresentation.DialogueCount,
            StoryPresentationChoiceCount: storyPresentation.ChoiceCount,
            StoryPresentationBattleCount: storyPresentation.BattleCount,
            StoryPresentationCommandCount: storyPresentation.CommandCount,
            StoryPresentationIssueCount: storyPresentation.IssueCount,
            StoryPresentationErrorCount: storyPresentation.ErrorCount,
            StoryPresentationUnknownCommandCount: storyPresentation.UnsupportedCommandCount,
            StoryInvocationCommandCount: storyInvocationAudit.CommandCount,
            StoryInvocationPredicateCount: storyInvocationAudit.PredicateCount,
            StoryInvocationDeferredCount: storyInvocationAudit.DeferredCount,
            StoryInvocationErrorCount: storyInvocationAudit.ErrorCount,
            StoryInvocationIssues: storyInvocationAudit.Issues
                .Take(SmokeIssueSampleLimit)
                .Select(static issue => new StoryInvocationIssueSmokeResult(
                    issue.Code,
                    issue.Status.ToString(),
                    issue.InvocationKind,
                    issue.Name,
                    issue.SourceId,
                    issue.JsonPointer,
                    issue.Message))
                .ToArray(),
            MudRoomCount: mudRooms.Count,
            MudActionCount: mudActionCount,
            StoryCommand: storyInvocation.Name,
            MudRoom: mudResult.Room?.Id ?? string.Empty,
            Shop: shopResult.ShopId,
            ShopProductCount: shopResult.ProductCount,
            ItemUseItem: itemUseResult?.ItemId ?? string.Empty,
            ItemUseTarget: itemUseResult?.TargetCharacterId ?? string.Empty,
            ItemUseTargetHpBefore: itemUseResult?.HpBefore ?? 0,
            ItemUseTargetHpAfter: itemUseResult?.HpAfter ?? 0,
            ItemUseInventoryRemaining: itemUseResult?.RemainingQuantity ?? 0,
            BattleEncounter: battleResult.EncounterId,
            Battle: battleResult.BattleId,
            BattleUnitCount: battleResult.UnitCount,
            BattleProjectionEncounter: battleProjectionResult?.EncounterId ?? string.Empty,
            BattleProjectionOutcome: battleProjectionResult?.Outcome ?? string.Empty,
            BattleProjectionSilverDelta: battleProjectionResult?.SilverDelta ?? 0,
            BattleProjectionItem: battleProjectionResult?.ItemId ?? string.Empty,
            BattleProjectionItemDelta: battleProjectionResult?.ItemDelta ?? 0,
            BattleProjectionStoryFlag: battleProjectionResult?.StoryFlag ?? string.Empty,
            BattleTopologyEncounter: battleTopologyResult?.EncounterId ?? string.Empty,
            BattleTopologyBattle: battleTopologyResult?.BattleId ?? string.Empty,
            BattleTopology: battleTopologyResult?.Topology ?? string.Empty,
            BattleTopologyWidth: battleTopologyResult?.Width ?? 0,
            BattleTopologyHeight: battleTopologyResult?.Height ?? 0,
            BattleTopologyBlockedCount: battleTopologyResult?.BlockedCount ?? 0,
            BattleTopologyUnitCount: battleTopologyResult?.UnitCount ?? 0,
            BattleTopologyImpactType: battleTopologyResult?.ImpactType ?? string.Empty,
            BattleTopologyImpactSize: battleTopologyResult?.ImpactSize ?? 0,
            BattleTopologyImpactCount: battleTopologyResult?.ImpactCount ?? 0,
            BattleResultProjectionFullyConfiguredCount: battleResultProjectionCoverage.FullyConfiguredCount,
            BattleResultProjectionIssueCount: battleResultProjectionCoverage.IssueCount,
            BattleResultProjectionMissingCount: battleResultProjectionCoverage.MissingProjectionCount,
            BattleResultProjectionWithoutWritebackCount: battleResultProjectionCoverage.ProjectionWithoutWritebackCount,
            BattleResultProjectionReferenceIssueCount: battleResultProjectionCoverage.ReferenceIssueCount,
            BattleResultProjectionIssues: battleResultProjectionCoverage.Issues
                .Take(SmokeIssueSampleLimit)
                .Select(static issue => new BattleResultProjectionIssueSmokeResult(
                    issue.EncounterId,
                    issue.EncounterName,
                    issue.BattleId,
                    issue.BattleName,
                    issue.Outcome,
                    issue.Status,
                    issue.Detail))
                .ToArray(),
            WorldLocationProjectionLocationCount: worldLocationProjection.LocationCount,
            WorldLocationProjectionInteractionCount: worldLocationProjection.InteractionCount,
            WorldLocationProjectionConnectionCount: worldLocationProjection.ConnectionCount,
            WorldLocationProjectionMapCount: worldLocationProjection.MapCount,
            WorldLocationProjectionMapLocationCount: worldLocationProjection.MapLocationCount,
            WorldLocationProjectionMudRoomCount: worldLocationProjection.MudRoomCount,
            WorldLocationProjectionWorldZoneCount: worldLocationProjection.WorldZoneCount,
            WorldLocationProjectionSamples: worldLocationProjection.Locations
                .Take(5)
                .Select(static location => new WorldLocationProjectionSampleSmokeResult(
                    location.Id,
                    location.SourceKind,
                    location.SourceId,
                    location.Name,
                    location.ParentLocationId,
                    location.Connections.Count,
                    location.Interactions.Count))
                .ToArray(),
            WorldInteractionDiagnosticIssueCount: worldInteractionDiagnostics.IssueCount,
            WorldInteractionDiagnosticErrorCount: worldInteractionDiagnostics.ErrorCount,
            WorldInteractionDiagnosticWarningCount: worldInteractionDiagnostics.WarningCount,
            WorldInteractionDiagnosticIssues: worldInteractionDiagnostics.Issues
                .Select(static issue => new WorldInteractionDiagnosticIssueSmokeResult(
                    issue.Severity,
                    issue.Code,
                    issue.Scope,
                    issue.OwnerId,
                    issue.TargetId,
                    issue.Message))
                .ToArray(),
            GameplayLoopPhase: gameplayLoopSnapshot.CurrentPhase.ToString(),
            GameplayLoopActionCount: gameplayLoopSnapshot.Actions.Count,
            GameplayLoopSurfaceCount: gameplayLoopSnapshot.Surfaces.Count,
            GameplayLoopIntegrated: gameplayLoopSnapshot.Capabilities.IsIntegrated,
            FrameworkReady: frameworkReadiness.IsReady,
            FrameworkReadinessCheckCount: frameworkReadiness.CheckCount,
            FrameworkReadinessPassedCount: frameworkReadiness.PassedCount,
            FrameworkReadinessFrameworkIssueCount: frameworkReadiness.FrameworkIssueCount,
            FrameworkReadinessContentIssueCount: frameworkReadiness.ContentIssueCount,
            FrameworkReadinessWarningCount: frameworkReadiness.WarningCount,
            FrameworkReadinessIssues: frameworkReadiness.Issues
                .Take(SmokeIssueSampleLimit)
                .Select(static issue => new FrameworkReadinessIssueSmokeResult(
                    issue.Severity,
                    issue.Category,
                    issue.Code,
                    issue.Area,
                    issue.Message))
                .ToArray(),
            SaveVersion: saveGame.Version,
            SaveCharacterCount: saveGame.Characters.Count,
            OnlineState: onlineResult?.Status.State.ToString() ?? "Skipped",
            OnlineActivityCount: onlineResult?.Manifest.Activities.Count ?? 0,
            OnlineFrameworkCheckCount: onlineReadinessCheckCount,
            OnlineFrameworkPassedCount: onlineReadinessPassedCount,
            OnlineFrameworkIssueCount: onlineReadinessIssueCount);
    }

    private static string? ResolveSmokeConfigPath(
        HeadlessOptions options,
        string dataDirectory)
    {
        if (!string.IsNullOrWhiteSpace(options.SmokeConfigPath))
        {
            return Path.GetFullPath(options.SmokeConfigPath);
        }

        var defaultPath = Path.Combine(dataDirectory, SmokeConfigFileName);
        return File.Exists(defaultPath) ? defaultPath : null;
    }

    private static HeadlessSmokeConfig LoadSmokeConfig(string? smokeConfigPath)
    {
        if (string.IsNullOrWhiteSpace(smokeConfigPath))
        {
            return new HeadlessSmokeConfig();
        }

        if (!File.Exists(smokeConfigPath))
        {
            throw new FileNotFoundException($"Headless smoke config '{smokeConfigPath}' was not found.", smokeConfigPath);
        }

        var json = File.ReadAllText(smokeConfigPath);
        return JsonSerializer.Deserialize(json, GameHeadlessJsonContext.PortableDefault.HeadlessSmokeConfig)
            ?? throw new InvalidOperationException($"Unable to deserialize headless smoke config: {smokeConfigPath}");
    }

    private static GameConfig LoadGameConfig(string dataDirectory)
    {
        var configPath = Path.Combine(dataDirectory, GameConfigFileName);
        var json = File.ReadAllText(configPath);
        return JsonSerializer.Deserialize(json, GameHeadlessJsonContext.PortableDefault.GameConfig)
            ?? throw new InvalidOperationException($"Unable to deserialize game config: {configPath}");
    }

    private static IOnlineService BuildOnlineService(
        HeadlessOptions options,
        IDiagnosticLogger logger)
    {
        if (options.OnlineUrl is null)
        {
            return NullOnlineService.Instance;
        }

        var onlineOptions = new HttpOnlineServiceOptions(
            Enabled: true,
            BaseUrl: options.OnlineUrl,
            TimeoutMilliseconds: options.OnlineTimeoutMilliseconds,
            FallbackOffline: true,
            BattleReportSigningSecret: options.OnlineBattleReportSigningSecret);
        return new HttpOnlineService(onlineOptions, logger);
    }

    private static HeadlessContentToolingExport BuildContentToolingExport(
        HeadlessOptions options,
        SmokeResult smoke)
    {
        var dataDirectory = Path.GetFullPath(options.DataDirectory);
        var contentPackage = new JsonContentLoader().LoadPackageFromDirectory(dataDirectory);
        var repository = new JsonContentLoader().LoadFromPackage(contentPackage);
        var config = LoadGameConfig(dataDirectory);
        var state = new NewGameStateFactory(repository, config).Create(config.InitialPartyCharacterIds);
        var session = new GameSession(
            state,
            repository,
            NullDiagnosticLogger.Instance,
            config: config);

        return new HeadlessContentToolingExport(
            Version: HeadlessContentToolingExport.CurrentVersion,
            // 时钟守卫豁免（已登记于 docs/architecture/architecture-guards.md §5 J 组豁免清单）：
            // 这是导出文件的生成时间元数据（等同日志/文件名时间），不是游戏规则时间；Headless 也在守卫扫描范围外。
            GeneratedAtUtc: DateTimeOffset.UtcNow,
            DataDirectory: dataDirectory,
            WorldviewId: session.WorldviewService.ActiveWorldviewId,
            Smoke: smoke,
            BattleAiProfiles: BuildBattleAiProfileCatalog(session),
            BattleObjectiveCoverage: session.BattleObjectivePreviewService.GetCoverage(),
            BattleObjectivePreviews: session.BattleObjectivePreviewService.GetPreviews(),
            BattleResultProjectionCoverage: session.BattleEncounterResultPreviewService.GetCoverage(),
            BattleResultPreviews: session.BattleEncounterResultPreviewService.GetPreviews(),
            WorldLocationCatalog: session.WorldLocationCatalogService.BuildCatalog(),
            WorldLocationProjection: session.WorldLocationProjectionService.BuildProjection(),
            WorldInteractionDiagnostics: session.WorldInteractionContentDiagnosticService.Scan(),
            GameplayLoopSnapshot: session.GameplayLoopService.GetSnapshot(),
            StoryPresentation: session.StoryPresentationService.BuildReport(),
            FrameworkReadiness: session.GameFrameworkReadinessService.Scan());
    }

    private static BattleAiProfileCatalogExport BuildBattleAiProfileCatalog(GameSession session)
    {
        var profiles = session.ContentRepository.GetBattleAiProfiles()
            .OrderBy(static profile => profile.Id, StringComparer.Ordinal)
            .ToArray();
        var references = session.ContentRepository.GetBattles()
            .OrderBy(static battle => battle.Id, StringComparer.Ordinal)
            .SelectMany(BuildBattleAiProfileReferences)
            .ToArray();
        var referencesByProfile = references
            .GroupBy(static reference => reference.ProfileId, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.ToArray(), StringComparer.Ordinal);
        var usage = profiles
            .Select(profile =>
            {
                referencesByProfile.TryGetValue(profile.Id, out var profileReferences);
                profileReferences ??= [];
                return new BattleAiProfileUsageExport(
                    profile.Id,
                    profileReferences.Length,
                    profileReferences.Count(static reference => reference.Explicit),
                    profileReferences
                        .Select(static reference => reference.BattleId)
                        .Distinct(StringComparer.Ordinal)
                        .Count());
            })
            .ToArray();

        return new BattleAiProfileCatalogExport(
            Version: 1,
            Profiles: profiles,
            References: references,
            Usage: usage);
    }

    private static IEnumerable<BattleAiProfileReferenceExport> BuildBattleAiProfileReferences(BattleDefinition battle)
    {
        for (var index = 0; index < battle.Participants.Count; index++)
        {
            var participant = battle.Participants[index];
            yield return new BattleAiProfileReferenceExport(
                ResolveBattleAiProfileId(participant.AiProfileId),
                Explicit: !string.IsNullOrWhiteSpace(participant.AiProfileId),
                battle.Id,
                battle.Name,
                ParticipantKind: "participant",
                ParticipantIndex: index,
                participant.Team,
                participant.CharacterId,
                participant.PartyIndex,
                RandomTier: null,
                RandomBoss: null);
        }

        for (var index = 0; index < battle.RandomParticipants.Count; index++)
        {
            var participant = battle.RandomParticipants[index];
            yield return new BattleAiProfileReferenceExport(
                ResolveBattleAiProfileId(participant.AiProfileId),
                Explicit: !string.IsNullOrWhiteSpace(participant.AiProfileId),
                battle.Id,
                battle.Name,
                ParticipantKind: "random_participant",
                ParticipantIndex: index,
                participant.Team,
                CharacterId: null,
                PartyIndex: null,
                participant.Tier,
                participant.Boss);
        }
    }

    private static string ResolveBattleAiProfileId(string? aiProfileId) =>
        NormalizeOptionalId(aiProfileId) ?? BattleAiProfileIds.Default;

    private static string WriteContentToolingExport(
        HeadlessContentToolingExport export,
        string exportPath)
    {
        var fullPath = Path.GetFullPath(exportPath);
        var directoryPath = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        File.WriteAllText(fullPath, JsonSerializer.Serialize(export, GameHeadlessJsonContext.OutputIndentedCamelCase.HeadlessContentToolingExport));
        return fullPath;
    }

    /// <summary>
    /// 第二宿主玩法 contract 场景（roadmap Step 10）：无 Godot 环境下以确定性牌组启动卡牌对决、
    /// 分发命令并检查生命周期推进（快照 round-trip 由 smoke 主流程的 save/load 覆盖）。
    /// 牌组全为 2，开局与抽牌永远不爆，全链断言确定。
    /// </summary>
    private static CardDuelSmokeResult RunSmokeCardDuel(GameSession session)
    {
        var activity = session.CardDuelService.StartDuelWithDeck(
            Enumerable.Repeat(2, 20).ToList(),
            "headless_duel_run");
        if (activity.Phase != GameplayActivityPhase.Running)
        {
            throw new InvalidOperationException("Card duel smoke expected a running activity after start.");
        }

        var openingState = activity.State
            ?? throw new InvalidOperationException("Card duel smoke has no state after start.");
        if (openingState.PlayerHand.Count != 2 || openingState.DealerHand.Count != 2 || openingState.Deck.Count != 16)
        {
            throw new InvalidOperationException(
                "Card duel smoke expected 2/2 opening hands and 16 deck cards " +
                $"(got hand={openingState.PlayerHand.Count}, dealer={openingState.DealerHand.Count}, deck={openingState.Deck.Count}).");
        }

        session.CardDuelService.Dispatch(new CardDuelCommand(CardDuelCommand.Draw));

        var afterState = activity.State
            ?? throw new InvalidOperationException("Card duel smoke lost its state after draws.");
        if (afterState.PlayerHand.Count != 3 || afterState.Deck.Count != 15)
        {
            throw new InvalidOperationException(
                "Card duel smoke draw did not move exactly one card " +
                $"(hand {openingState.PlayerHand.Count}->{afterState.PlayerHand.Count}, deck {openingState.Deck.Count}->{afterState.Deck.Count}).");
        }

        if (activity.Phase != GameplayActivityPhase.Running)
        {
            throw new InvalidOperationException(
                "Card duel smoke resolved unexpectedly on a non-bust draw.");
        }

        return new CardDuelSmokeResult(
            activity.Phase.ToString(),
            afterState.PlayerHand.Count,
            afterState.Deck.Count,
            afterState.Events.Count);
    }

    private static ItemUseSmokeResult? RunSmokeItemUse(
        GameSession session,
        HeadlessSmokeConfig smokeConfig)
    {
        if (smokeConfig.ItemUse is null || !smokeConfig.ItemUse.Enabled)
        {
            return null;
        }

        var itemId = RequireConfiguredId(smokeConfig.ItemUse.ItemId, "itemUse.itemId");
        var targetCharacterId = RequireConfiguredId(smokeConfig.ItemUse.TargetCharacterId, "itemUse.targetCharacterId");
        var quantity = Math.Max(1, smokeConfig.ItemUse.Quantity);
        var damageHp = Math.Max(1, smokeConfig.ItemUse.DamageHpBeforeUse);
        var target = session.State.Party.GetMember(targetCharacterId);
        var targetHpBeforeDamage = target.CurrentHp;
        target.SetCurrentHp(Math.Max(0, target.CurrentHp - damageHp));
        var hpBefore = target.CurrentHp;
        var entry = AcquireSmokeItem(session, smokeConfig.ItemUse, itemId, quantity);

        var result = session.ItemUseService.Use(entry, targetCharacterId);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                $"Configured item use '{itemId}' on '{targetCharacterId}' failed: {result.Message}");
        }

        if (target.CurrentHp <= hpBefore)
        {
            throw new InvalidOperationException(
                $"Configured item use '{itemId}' did not restore HP for '{targetCharacterId}'.");
        }

        return new ItemUseSmokeResult(
            itemId,
            targetCharacterId,
            targetHpBeforeDamage,
            hpBefore,
            target.CurrentHp,
            ResolveInventoryQuantity(session, itemId));
    }

    private static BattleProjectionSmokeResult? RunSmokeBattleProjection(
        GameSession session,
        HeadlessSmokeConfig smokeConfig)
    {
        if (smokeConfig.BattleProjection is null || !smokeConfig.BattleProjection.Enabled)
        {
            return null;
        }

        var projectionConfig = smokeConfig.BattleProjection;
        var encounterId = NormalizeOptionalId(projectionConfig.EncounterId)
            ?? NormalizeOptionalId(smokeConfig.BattleEncounterId)
            ?? throw new InvalidOperationException("Headless smoke config 'battleProjection.encounterId' is required.");
        var outcome = BattleResultProjectionOutcomes.Normalize(projectionConfig.Outcome);
        if (!BattleResultProjectionOutcomes.IsKnown(outcome))
        {
            throw new InvalidOperationException(
                $"Headless smoke config 'battleProjection.outcome' is unsupported: {projectionConfig.Outcome}");
        }

        var expectedItemId = NormalizeOptionalId(projectionConfig.ExpectedItemId);
        var expectedStoryFlag = NormalizeOptionalId(projectionConfig.ExpectedStoryFlag);
        var silverBefore = session.State.Currency.Silver;
        var itemQuantityBefore = expectedItemId is null
            ? 0
            : ResolveInventoryQuantity(session, expectedItemId);

        var request = session.BattleEncounterService.Resolve(encounterId);
        var result = session.BattleEncounterResultProjectionService.Apply(request, outcome);
        if (!result.HasProjection)
        {
            throw new InvalidOperationException(
                $"Configured battle projection encounter '{encounterId}' has no projection for outcome '{outcome}'.");
        }

        var silverDelta = session.State.Currency.Silver - silverBefore;
        if (projectionConfig.ExpectedSilverDelta is { } expectedSilverDelta &&
            silverDelta != expectedSilverDelta)
        {
            throw new InvalidOperationException(
                $"Configured battle projection expected silver delta {expectedSilverDelta}, got {silverDelta}.");
        }

        var itemDelta = 0;
        if (expectedItemId is not null)
        {
            itemDelta = ResolveInventoryQuantity(session, expectedItemId) - itemQuantityBefore;
            var expectedItemQuantity = projectionConfig.ExpectedItemQuantity
                ?? throw new InvalidOperationException(
                    "Headless smoke config 'battleProjection.expectedItemQuantity' is required when expectedItemId is set.");
            if (itemDelta != expectedItemQuantity)
            {
                throw new InvalidOperationException(
                    $"Configured battle projection expected item '{expectedItemId}' delta {expectedItemQuantity}, got {itemDelta}.");
            }
        }

        if (expectedStoryFlag is not null)
        {
            if (!session.State.Story.TryGetVariable(expectedStoryFlag, out var flag) ||
                !flag.AsBoolean(expectedStoryFlag))
            {
                throw new InvalidOperationException(
                    $"Configured battle projection expected story flag '{expectedStoryFlag}' to be true.");
            }
        }

        return new BattleProjectionSmokeResult(
            result.EncounterId,
            result.Outcome,
            silverDelta,
            expectedItemId ?? string.Empty,
            itemDelta,
            expectedStoryFlag ?? string.Empty);
    }

    private static BattleTopologySmokeResult? RunSmokeBattleTopology(
        GameSession session,
        HeadlessSmokeConfig smokeConfig)
    {
        if (smokeConfig.BattleTopology is null || !smokeConfig.BattleTopology.Enabled)
        {
            return null;
        }

        var topologyConfig = smokeConfig.BattleTopology;
        var encounterId = RequireConfiguredId(topologyConfig.EncounterId, "battleTopology.encounterId");
        var request = session.BattleEncounterService.Resolve(encounterId);
        var deployment = session.BattleEncounterDeploymentService.Resolve(request);
        var selectedCharacterIds = ResolveSmokeCombatants(
            session,
            deployment,
            topologyConfig.SelectedCharacterIds);
        var battleState = session.BattleService.BuildBattleState(request.Battle, selectedCharacterIds);
        var topologyId = ResolveTopologyId(battleState.Grid.Topology.Kind);

        if (NormalizeOptionalId(topologyConfig.ExpectedTopology) is { } expectedTopology)
        {
            var expectedKind = BattleGridTopologyCatalog.Resolve(expectedTopology).Kind;
            if (battleState.Grid.Topology.Kind != expectedKind)
            {
                throw new InvalidOperationException(
                    $"Configured battle topology expected '{expectedTopology}', got '{topologyId}'.");
            }
        }

        if (topologyConfig.ExpectedWidth is { } expectedWidth &&
            battleState.Grid.Width != expectedWidth)
        {
            throw new InvalidOperationException(
                $"Configured battle topology expected width {expectedWidth}, got {battleState.Grid.Width}.");
        }

        if (topologyConfig.ExpectedHeight is { } expectedHeight &&
            battleState.Grid.Height != expectedHeight)
        {
            throw new InvalidOperationException(
                $"Configured battle topology expected height {expectedHeight}, got {battleState.Grid.Height}.");
        }

        if (topologyConfig.ExpectedBlockedCount is { } expectedBlockedCount &&
            battleState.Grid.Blocked.Count != expectedBlockedCount)
        {
            throw new InvalidOperationException(
                $"Configured battle topology expected blocked count {expectedBlockedCount}, got {battleState.Grid.Blocked.Count}.");
        }

        if (topologyConfig.ExpectedUnitCount is { } expectedUnitCount &&
            battleState.Units.Count != expectedUnitCount)
        {
            throw new InvalidOperationException(
                $"Configured battle topology expected unit count {expectedUnitCount}, got {battleState.Units.Count}.");
        }

        var source = battleState.Units.FirstOrDefault(unit => unit.Team == session.Config.BattlePlayerTeam)
            ?? battleState.Units[0];
        var target = battleState.Units.FirstOrDefault(unit => unit.Team != source.Team)
            ?? throw new InvalidOperationException(
                $"Configured battle topology encounter '{encounterId}' requires at least one enemy target.");
        var impactType = ResolveImpactType(topologyConfig.ImpactType);
        var impactPositions = BattleEngine.GetImpactPositions(
                battleState.Grid.Topology,
                source.Position,
                target.Position,
                impactType,
                topologyConfig.ImpactSize)
            .Where(battleState.Grid.Contains)
            .ToHashSet();

        if (topologyConfig.ExpectedImpactCount is { } expectedImpactCount &&
            impactPositions.Count != expectedImpactCount)
        {
            throw new InvalidOperationException(
                $"Configured battle topology expected impact count {expectedImpactCount}, got {impactPositions.Count}.");
        }

        return new BattleTopologySmokeResult(
            request.EncounterId,
            request.BattleId,
            topologyId,
            battleState.Grid.Width,
            battleState.Grid.Height,
            battleState.Grid.Blocked.Count,
            battleState.Units.Count,
            ResolveImpactTypeId(impactType),
            topologyConfig.ImpactSize,
            impactPositions.Count);
    }

    private static StackInventoryEntry AcquireSmokeItem(
        GameSession session,
        HeadlessSmokeItemUseConfig itemUse,
        string itemId,
        int quantity)
    {
        if (!string.IsNullOrWhiteSpace(itemUse.ShopId))
        {
            return BuySmokeItem(session, itemUse, itemId, quantity);
        }

        return session.InventoryService.AddItem(itemId, quantity);
    }

    private static StackInventoryEntry BuySmokeItem(
        GameSession session,
        HeadlessSmokeItemUseConfig itemUse,
        string itemId,
        int quantity)
    {
        var shopId = RequireConfiguredId(itemUse.ShopId, "itemUse.shopId");
        var shopView = session.ShopService.Open(shopId);
        var product = shopView.Products.FirstOrDefault(product =>
            string.Equals(product.Item.Id, itemId, StringComparison.Ordinal));
        if (product is null)
        {
            throw new InvalidOperationException(
                $"Configured item use shop '{shopId}' does not sell visible item '{itemId}'.");
        }

        var transaction = session.ShopService.Buy(shopId, product.ProductIndex, quantity);
        if (!transaction.Success)
        {
            throw new InvalidOperationException(
                $"Configured item use purchase '{itemId}' from '{shopId}' failed: {transaction.Message}");
        }

        return session.State.Inventory.GetStack(product.Item);
    }

    private static int ResolveInventoryQuantity(GameSession session, string itemId)
    {
        if (!session.ContentRepository.TryGetItem(itemId, out var item))
        {
            return 0;
        }

        return session.State.Inventory.ContainsStack(item)
            ? session.State.Inventory.GetStack(item).Quantity
            : 0;
    }

    private static string ResolveStoryCommandLine(HeadlessSmokeConfig smokeConfig) =>
        string.IsNullOrWhiteSpace(smokeConfig.StoryCommandLine)
            ? HeadlessSmokeConfig.DefaultStoryCommandLine
            : smokeConfig.StoryCommandLine.Trim();

    private static MudCommandResult EnterSmokeMudRoom(
        GameSession session,
        IReadOnlyList<MudRoomDefinition> rooms,
        HeadlessSmokeConfig smokeConfig)
    {
        var configuredRoomId = NormalizeOptionalId(smokeConfig.MudRoomId);
        if (configuredRoomId is not null)
        {
            var configuredResult = session.MudCommandService.EnterRoom(configuredRoomId);
            if (configuredResult.Success)
            {
                return configuredResult;
            }

            throw new InvalidOperationException(
                $"Configured MUD room '{configuredRoomId}' could not be entered: {configuredResult.Message}");
        }

        return TryEnterMudSmokeRoom(session, rooms)
            ?? throw new InvalidOperationException("Headless smoke could not enter any MUD room.");
    }

    private static ShopSmokeResult OpenSmokeShop(
        GameSession session,
        HeadlessSmokeConfig smokeConfig)
    {
        var configuredShopId = NormalizeOptionalId(smokeConfig.ShopId);
        if (configuredShopId is not null)
        {
            var configuredView = session.ShopService.Open(configuredShopId);
            if (configuredView.Products.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Configured shop '{configuredShopId}' has no visible products.");
            }

            return new ShopSmokeResult(configuredView.Definition.Id, configuredView.Products.Count);
        }

        return TryOpenSmokeShop(session)
            ?? throw new InvalidOperationException("Headless smoke could not open any shop with visible products.");
    }

    private static ShopSmokeResult? TryOpenSmokeShop(GameSession session)
    {
        foreach (var shop in session.ContentRepository.GetShops().OrderBy(static shop => shop.Id, StringComparer.Ordinal))
        {
            var view = session.ShopService.Open(shop.Id);
            if (view.Products.Count > 0)
            {
                return new ShopSmokeResult(view.Definition.Id, view.Products.Count);
            }
        }

        return null;
    }

    private static BattleSmokeResult BuildSmokeBattle(
        GameSession session,
        HeadlessSmokeConfig smokeConfig)
    {
        var configuredEncounterId = NormalizeOptionalId(smokeConfig.BattleEncounterId);
        if (configuredEncounterId is not null)
        {
            return BuildSmokeBattle(
                session,
                configuredEncounterId,
                smokeConfig.BattleSelectedCharacterIds,
                throwOnFailure: true)!;
        }

        return TryBuildSmokeBattle(session, smokeConfig.BattleSelectedCharacterIds)
            ?? throw new InvalidOperationException("Headless smoke could not resolve and build any battle state.");
    }

    private static BattleSmokeResult? TryBuildSmokeBattle(
        GameSession session,
        IReadOnlyList<string> configuredSelectedCharacterIds)
    {
        foreach (var encounter in session.ContentRepository.GetBattleEncounters().OrderBy(static encounter => encounter.Id, StringComparer.Ordinal))
        {
            var result = BuildSmokeBattle(
                session,
                encounter.Id,
                configuredSelectedCharacterIds,
                throwOnFailure: false);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }

    private static BattleSmokeResult? BuildSmokeBattle(
        GameSession session,
        string encounterId,
        IReadOnlyList<string> configuredSelectedCharacterIds,
        bool throwOnFailure)
    {
        if (!session.BattleEncounterService.TryResolve(encounterId, out var request, out var failureReason))
        {
            if (throwOnFailure)
            {
                throw new InvalidOperationException(failureReason);
            }

            return null;
        }

        try
        {
            var deployment = session.BattleEncounterDeploymentService.Resolve(request!);
            var selectedCharacterIds = ResolveSmokeCombatants(
                session,
                deployment,
                configuredSelectedCharacterIds);
            var battleState = session.BattleService.BuildBattleState(request!.Battle, selectedCharacterIds);
            if (battleState.Units.Count > 0)
            {
                return new BattleSmokeResult(request.EncounterId, request.BattleId, battleState.Units.Count);
            }

            if (throwOnFailure)
            {
                throw new InvalidOperationException(
                    $"Configured battle encounter '{encounterId}' built an empty battle state.");
            }

            return null;
        }
        catch (InvalidOperationException) when (!throwOnFailure)
        {
            return null;
        }
    }

    private static IReadOnlyList<string> ResolveSmokeCombatants(
        GameSession session,
        BattleEncounterDeploymentDecision deployment,
        IReadOnlyList<string> configuredSelectedCharacterIds)
    {
        var configuredSelection = configuredSelectedCharacterIds
            .Where(static characterId => !string.IsNullOrWhiteSpace(characterId))
            .Select(static characterId => characterId.Trim())
            .ToArray();
        if (configuredSelection.Length > 0)
        {
            ValidateConfiguredCombatants(session, deployment, configuredSelection);
            return configuredSelection;
        }

        if (!deployment.RequiresPlayerSelection)
        {
            return deployment.SelectedCharacterIds;
        }

        var selected = new List<string>();
        foreach (var member in session.State.Party.Members)
        {
            if (selected.Count >= deployment.DeploySlotCount)
            {
                break;
            }

            if (deployment.RequiredCharacterIds.Contains(member.Id))
            {
                selected.Add(member.Id);
            }
        }

        foreach (var member in session.State.Party.Members)
        {
            if (selected.Count >= deployment.DeploySlotCount)
            {
                break;
            }

            if (!selected.Contains(member.Id, StringComparer.Ordinal))
            {
                selected.Add(member.Id);
            }
        }

        return selected;
    }

    private static void ValidateConfiguredCombatants(
        GameSession session,
        BattleEncounterDeploymentDecision deployment,
        IReadOnlyList<string> selectedCharacterIds)
    {
        if (deployment.DeploySlotCount > 0 && selectedCharacterIds.Count > deployment.DeploySlotCount)
        {
            throw new InvalidOperationException(
                $"Configured battle encounter '{deployment.EncounterId}' selects {selectedCharacterIds.Count} characters but only {deployment.DeploySlotCount} deploy slots are available.");
        }

        foreach (var requiredCharacterId in deployment.RequiredCharacterIds)
        {
            if (!selectedCharacterIds.Contains(requiredCharacterId, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Configured battle encounter '{deployment.EncounterId}' requires character '{requiredCharacterId}' in selected combatants.");
            }
        }

        foreach (var characterId in selectedCharacterIds)
        {
            if (!session.State.Party.ContainsMember(characterId))
            {
                throw new InvalidOperationException(
                    $"Configured battle combatant '{characterId}' is not in the current party.");
            }
        }
    }

    private static MudCommandResult? TryEnterMudSmokeRoom(
        GameSession session,
        IReadOnlyList<MudRoomDefinition> rooms)
    {
        if (rooms.Count == 0)
        {
            return null;
        }

        var roomIds = rooms
            .Select(static room => room.Id)
            .ToHashSet(StringComparer.Ordinal);
        var candidates = new List<string>();
        if (roomIds.Contains(session.WorldMapService.CurrentZoneId))
        {
            candidates.Add(session.WorldMapService.CurrentZoneId);
        }

        candidates.AddRange(rooms.Select(static room => room.Id));

        var tried = new HashSet<string>(StringComparer.Ordinal);
        foreach (var roomId in candidates)
        {
            if (!tried.Add(roomId))
            {
                continue;
            }

            var result = session.MudCommandService.EnterRoom(roomId);
            if (result.Success)
            {
                return result;
            }
        }

        return null;
    }

    private static int ResolveSmokeMudActionCount(GameSession session)
    {
        var view = session.MudCommandService.GetCurrentRoomView()
            ?? throw new InvalidOperationException("Headless smoke entered a MUD room but no current room view was available.");
        if (view.Actions.Count == 0)
        {
            throw new InvalidOperationException($"Headless smoke MUD room '{view.Id}' has no projected actions.");
        }

        return view.Actions.Count;
    }

    private static void PrintCardDuelResult(CardDuelPackageSmokeResult result, bool jsonOutput)
    {
        if (jsonOutput)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, GameHeadlessJsonContext.OutputIndentedCamelCase.CardDuelPackageSmokeResult));
            return;
        }

        Console.WriteLine("Card duel package smoke completed.");
        Console.WriteLine($"Game: {result.GameId}");
        Console.WriteLine($"Start phase: {result.StartPhase}");
        Console.WriteLine($"Opening hand: {result.OpeningHandCount}");
        Console.WriteLine($"Active cleared after load: {result.ActiveClearedAfterLoad}");
        Console.WriteLine($"Restored hand: {result.RestoredHandCount}");
        Console.WriteLine($"Stale token rejected: {result.StaleTokenRejected}");
        Console.WriteLine($"Completion phase: {result.CompletionPhase}");
    }

    private static void PrintResult(SmokeResult result, bool jsonOutput)
    {
        if (jsonOutput)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, GameHeadlessJsonContext.OutputIndentedCamelCase.SmokeResult));
            return;
        }

        Console.WriteLine("Headless smoke completed.");
        Console.WriteLine($"Data: {result.DataDirectory}");
        Console.WriteLine($"Game: {result.GameId}");
        Console.WriteLine($"Smoke config: {FormatOptional(result.SmokeConfigPath)}");
        Console.WriteLine($"Worldview: {result.WorldviewId}");
        Console.WriteLine($"Party members: {result.PartyCount}");
        Console.WriteLine($"Content: characters={result.CharacterCount}, items={result.ItemCount}, shops={result.ShopCount}, battles={result.BattleCount}, battleEncounters={result.BattleEncounterCount}, storySegments={result.StorySegmentCount}, mudRooms={result.MudRoomCount}, mudActions={result.MudActionCount}");
        Console.WriteLine($"Story presentation: dialogue={result.StoryPresentationDialogueCount}, choices={result.StoryPresentationChoiceCount}, battles={result.StoryPresentationBattleCount}, commands={result.StoryPresentationCommandCount}, issues={result.StoryPresentationIssueCount}, errors={result.StoryPresentationErrorCount}, unknownCommands={result.StoryPresentationUnknownCommandCount}");
        Console.WriteLine($"Story command: {result.StoryCommand}");
        Console.WriteLine($"MUD room: {FormatOptional(result.MudRoom)}");
        Console.WriteLine($"Shop: {FormatOptional(result.Shop)}, products={result.ShopProductCount}");
        Console.WriteLine($"Item use: item={FormatOptional(result.ItemUseItem)}, target={FormatOptional(result.ItemUseTarget)}, hp={result.ItemUseTargetHpBefore}->{result.ItemUseTargetHpAfter}, remaining={result.ItemUseInventoryRemaining}");
        Console.WriteLine($"Battle: encounter={FormatOptional(result.BattleEncounter)}, battle={FormatOptional(result.Battle)}, units={result.BattleUnitCount}");
        Console.WriteLine($"Battle projection: encounter={FormatOptional(result.BattleProjectionEncounter)}, outcome={FormatOptional(result.BattleProjectionOutcome)}, silverDelta={result.BattleProjectionSilverDelta}, item={FormatOptional(result.BattleProjectionItem)} x{result.BattleProjectionItemDelta}, flag={FormatOptional(result.BattleProjectionStoryFlag)}");
        Console.WriteLine($"Battle topology: encounter={FormatOptional(result.BattleTopologyEncounter)}, battle={FormatOptional(result.BattleTopologyBattle)}, topology={FormatOptional(result.BattleTopology)}, size={result.BattleTopologyWidth}x{result.BattleTopologyHeight}, blocked={result.BattleTopologyBlockedCount}, units={result.BattleTopologyUnitCount}, impact={FormatOptional(result.BattleTopologyImpactType)}:{result.BattleTopologyImpactSize}->{result.BattleTopologyImpactCount}");
        Console.WriteLine($"Battle result projection coverage: fullyConfigured={result.BattleResultProjectionFullyConfiguredCount}/{result.BattleEncounterCount}, issues={result.BattleResultProjectionIssueCount}, missing={result.BattleResultProjectionMissingCount}, empty={result.BattleResultProjectionWithoutWritebackCount}, refs={result.BattleResultProjectionReferenceIssueCount}");
        foreach (var issue in result.BattleResultProjectionIssues.Take(5))
        {
            Console.WriteLine($"  - {issue.EncounterId} {issue.Outcome}: {issue.Status} {FormatOptional(issue.Detail)}");
        }

        if (result.BattleResultProjectionIssueCount > result.BattleResultProjectionIssues.Count)
        {
            Console.WriteLine($"  ... {result.BattleResultProjectionIssueCount - result.BattleResultProjectionIssues.Count} more projection issues; use --export for the full tooling list.");
        }

        Console.WriteLine($"World location projection: locations={result.WorldLocationProjectionLocationCount}, interactions={result.WorldLocationProjectionInteractionCount}, connections={result.WorldLocationProjectionConnectionCount}, maps={result.WorldLocationProjectionMapCount}, mapLocations={result.WorldLocationProjectionMapLocationCount}, mudRooms={result.WorldLocationProjectionMudRoomCount}, worldZones={result.WorldLocationProjectionWorldZoneCount}");
        foreach (var sample in result.WorldLocationProjectionSamples.Take(5))
        {
            Console.WriteLine($"  - {sample.Id} [{sample.SourceKind}] {sample.Name}: connections={sample.ConnectionCount}, interactions={sample.InteractionCount}");
        }

        if (result.WorldLocationProjectionLocationCount > result.WorldLocationProjectionSamples.Count)
        {
            Console.WriteLine($"  ... {result.WorldLocationProjectionLocationCount - result.WorldLocationProjectionSamples.Count} more locations; use --json for samples.");
        }

        Console.WriteLine($"World interaction diagnostics: issues={result.WorldInteractionDiagnosticIssueCount}, errors={result.WorldInteractionDiagnosticErrorCount}, warnings={result.WorldInteractionDiagnosticWarningCount}");
        foreach (var issue in result.WorldInteractionDiagnosticIssues.Take(5))
        {
            Console.WriteLine($"  - [{issue.Severity}] {issue.Code} {issue.OwnerId}: {issue.Message}");
        }

        if (result.WorldInteractionDiagnosticIssues.Count > 5)
        {
            Console.WriteLine($"  ... {result.WorldInteractionDiagnosticIssues.Count - 5} more world interaction issues; use --json for the full list.");
        }

        Console.WriteLine($"Gameplay loop: integrated={result.GameplayLoopIntegrated}, phase={result.GameplayLoopPhase}, surfaces={result.GameplayLoopSurfaceCount}, actions={result.GameplayLoopActionCount}");
        Console.WriteLine($"Framework readiness: ready={result.FrameworkReady}, checks={result.FrameworkReadinessPassedCount}/{result.FrameworkReadinessCheckCount}, frameworkIssues={result.FrameworkReadinessFrameworkIssueCount}, contentIssues={result.FrameworkReadinessContentIssueCount}, warnings={result.FrameworkReadinessWarningCount}");
        foreach (var issue in result.FrameworkReadinessIssues.Take(5))
        {
            Console.WriteLine($"  - [{issue.Severity}/{issue.Category}] {issue.Code} {issue.Area}: {issue.Message}");
        }

        if (result.FrameworkReadinessContentIssueCount + result.FrameworkReadinessFrameworkIssueCount + result.FrameworkReadinessWarningCount > result.FrameworkReadinessIssues.Count)
        {
            Console.WriteLine("  ... more readiness issues; use --json or --export for the full list.");
        }

        Console.WriteLine($"Save: version={result.SaveVersion}, characters={result.SaveCharacterCount}");
        Console.WriteLine($"Online: state={result.OnlineState}, activities={result.OnlineActivityCount}, frameworkChecks={result.OnlineFrameworkPassedCount}/{result.OnlineFrameworkCheckCount}, frameworkIssues={result.OnlineFrameworkIssueCount}");
    }

    private static string FormatOptional(string value) =>
        string.IsNullOrWhiteSpace(value) ? "none" : value;

    private static string? NormalizeOptionalId(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string RequireConfiguredId(string? value, string path) =>
        NormalizeOptionalId(value)
        ?? throw new InvalidOperationException($"Headless smoke config '{path}' is required.");

    private static string ResolveTopologyId(BattleGridTopologyKind kind) =>
        kind switch
        {
            BattleGridTopologyKind.Square4 => BattleGridTopologyIds.Square4,
            BattleGridTopologyKind.Square8 => BattleGridTopologyIds.Square8,
            BattleGridTopologyKind.HexPointy => BattleGridTopologyIds.HexPointy,
            BattleGridTopologyKind.HexFlat => BattleGridTopologyIds.HexFlat,
            _ => kind.ToString(),
        };

    private static SkillImpactType ResolveImpactType(string? value)
    {
        var normalized = string.IsNullOrWhiteSpace(value)
            ? "single"
            : value.Trim().ToLowerInvariant();
        return normalized switch
        {
            "single" => SkillImpactType.Single,
            "plus" => SkillImpactType.Plus,
            "star" => SkillImpactType.Star,
            "line" => SkillImpactType.Line,
            "square" => SkillImpactType.Square,
            "fan" => SkillImpactType.Fan,
            "ring" => SkillImpactType.Ring,
            "x" => SkillImpactType.X,
            "cleave" => SkillImpactType.Cleave,
            _ => throw new InvalidOperationException(
                $"Headless smoke config 'battleTopology.impactType' is unsupported: {value}"),
        };
    }

    private static string ResolveImpactTypeId(SkillImpactType impactType) =>
        impactType switch
        {
            SkillImpactType.Single => "single",
            SkillImpactType.Plus => "plus",
            SkillImpactType.Star => "star",
            SkillImpactType.Line => "line",
            SkillImpactType.Square => "square",
            SkillImpactType.Fan => "fan",
            SkillImpactType.Ring => "ring",
            SkillImpactType.X => "x",
            SkillImpactType.Cleave => "cleave",
            _ => impactType.ToString(),
        };
}

public sealed record HeadlessOptions(
    string DataDirectory,
    string GameId,
    IReadOnlyList<string> InitialPartyIds,
    string? SmokeConfigPath,
    string? OnlineUrl,
    int OnlineTimeoutMilliseconds,
    string OnlineBattleReportSigningSecret,
    string? ExportPath,
    bool JsonOutput)
{
    private const string DefaultDataDirectory = "data";

    public static HeadlessOptions Parse(string[] args)
    {
        var dataDirectory = DefaultDataDirectory;
        string? gameId = null;
        var initialPartyIds = new List<string>();
        string? smokeConfigPath = null;
        string? onlineUrl = null;
        string? exportPath = null;
        var onlineTimeoutMilliseconds = 3000;
        var onlineBattleReportSigningSecret = string.Empty;
        var jsonOutput = false;

        for (var index = 0; index < args.Length; index += 1)
        {
            var arg = args[index];
            switch (arg)
            {
                case "--data":
                    dataDirectory = ReadValue(args, ref index, arg);
                    break;
                case "--game":
                    gameId = ReadValue(args, ref index, arg);
                    break;
                case "--party":
                    initialPartyIds = ReadValue(args, ref index, arg)
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToList();
                    break;
                case "--smoke-config":
                    smokeConfigPath = ReadValue(args, ref index, arg);
                    break;
                case "--online-url":
                    onlineUrl = ReadValue(args, ref index, arg);
                    break;
                case "--online-timeout-ms":
                    onlineTimeoutMilliseconds = int.Parse(ReadValue(args, ref index, arg));
                    break;
                case "--online-battle-report-secret":
                    onlineBattleReportSigningSecret = ReadValue(args, ref index, arg).Trim();
                    break;
                case "--export":
                    exportPath = ReadValue(args, ref index, arg);
                    break;
                case "--json":
                    jsonOutput = true;
                    break;
                case "--help":
                case "-h":
                    PrintHelp();
                    Environment.Exit(0);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown argument: {arg}");
            }
        }

        return new HeadlessOptions(
            dataDirectory,
            gameId ?? ResolveDefaultGameId(dataDirectory),
            initialPartyIds,
            smokeConfigPath,
            onlineUrl,
            Math.Clamp(onlineTimeoutMilliseconds, 500, 30000),
            onlineBattleReportSigningSecret,
            exportPath,
            jsonOutput);
    }

    private static string ResolveDefaultGameId(string dataDirectory)
    {
        var fullPath = Path.GetFullPath(dataDirectory);
        if (Directory.Exists(fullPath))
        {
            var identity = ContentPackageReader.ReadIdentity(new FileSystemContentSource(fullPath));
            if (identity is not null && !string.IsNullOrWhiteSpace(identity.GameId))
            {
                return identity.GameId;
            }
        }

        return ContentPackageIdentity.Current.GameId;
    }

    private static string ReadValue(string[] args, ref int index, string argumentName)
    {
        if (index + 1 >= args.Length)
        {
            throw new InvalidOperationException($"Argument '{argumentName}' requires a value.");
        }

        index += 1;
        return args[index];
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Game.Headless smoke runner");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --data <path>                 Content directory. Default: data");
        Console.WriteLine("  --game <id>                   Game package id (auto-detected from content-package.json, default: xianwu).");
        Console.WriteLine("  --party <id,id>               Override initial party ids.");
        Console.WriteLine("  --smoke-config <path>         Optional deterministic smoke scenario config.");
        Console.WriteLine("  --online-url <url>            Optional online platform base URL.");
        Console.WriteLine("  --online-timeout-ms <ms>      Online timeout. Default: 3000");
        Console.WriteLine("  --online-battle-report-secret <secret>");
        Console.WriteLine("                                Optional HMAC secret for battle report submission.");
        Console.WriteLine("  --export <path>              Write full content tooling diagnostics JSON.");
        Console.WriteLine("  --json                       Print machine-readable JSON to stdout.");
    }
}

public sealed record HeadlessSmokeConfig
{
    public const string DefaultStoryCommandLine = "log \"Headless smoke test\"";

    public int Version { get; set; } = 1;

    public List<string> InitialPartyIds { get; set; } = [];

    public int InitialSilver { get; set; }

    public string StoryCommandLine { get; set; } = DefaultStoryCommandLine;

    public string? MudRoomId { get; set; }

    public string? ShopId { get; set; }

    public string? BattleEncounterId { get; set; }

    public List<string> BattleSelectedCharacterIds { get; set; } = [];

    public HeadlessSmokeItemUseConfig? ItemUse { get; set; }

    public HeadlessSmokeBattleProjectionConfig? BattleProjection { get; set; }

    public HeadlessSmokeBattleTopologyConfig? BattleTopology { get; set; }
}

public sealed record HeadlessSmokeItemUseConfig
{
    public bool Enabled { get; set; } = true;

    public string? ShopId { get; set; }

    public string? ItemId { get; set; }

    public int Quantity { get; set; } = 1;

    public string? TargetCharacterId { get; set; }

    public int DamageHpBeforeUse { get; set; } = 1;
}

public sealed record HeadlessSmokeBattleTopologyConfig
{
    public bool Enabled { get; set; } = true;

    public string? EncounterId { get; set; }

    public List<string> SelectedCharacterIds { get; set; } = [];

    public string? ExpectedTopology { get; set; }

    public int? ExpectedWidth { get; set; }

    public int? ExpectedHeight { get; set; }

    public int? ExpectedBlockedCount { get; set; }

    public int? ExpectedUnitCount { get; set; }

    public string ImpactType { get; set; } = "star";

    public int ImpactSize { get; set; } = 1;

    public int? ExpectedImpactCount { get; set; }
}

public sealed record HeadlessContentToolingExport(
    int Version,
    DateTimeOffset GeneratedAtUtc,
    string DataDirectory,
    string WorldviewId,
    SmokeResult Smoke,
    BattleAiProfileCatalogExport BattleAiProfiles,
    BattleObjectivePreviewCoverage BattleObjectiveCoverage,
    IReadOnlyList<BattleObjectivePreview> BattleObjectivePreviews,
    BattleEncounterResultPreviewCoverage BattleResultProjectionCoverage,
    IReadOnlyList<BattleEncounterResultPreview> BattleResultPreviews,
    WorldLocationCatalogDefinition WorldLocationCatalog,
    WorldLocationProjectionReport WorldLocationProjection,
    WorldInteractionContentDiagnosticReport WorldInteractionDiagnostics,
    GameplayLoopSnapshot GameplayLoopSnapshot,
    StoryPresentationReport StoryPresentation,
    GameFrameworkReadinessReport FrameworkReadiness)
{
    public const int CurrentVersion = 8;
}

public sealed record BattleAiProfileCatalogExport(
    int Version,
    IReadOnlyList<BattleAiProfileDefinition> Profiles,
    IReadOnlyList<BattleAiProfileReferenceExport> References,
    IReadOnlyList<BattleAiProfileUsageExport> Usage);

public sealed record BattleAiProfileReferenceExport(
    string ProfileId,
    bool Explicit,
    string BattleId,
    string BattleName,
    string ParticipantKind,
    int ParticipantIndex,
    int Team,
    string? CharacterId,
    int? PartyIndex,
    int? RandomTier,
    bool? RandomBoss);

public sealed record BattleAiProfileUsageExport(
    string ProfileId,
    int ReferenceCount,
    int ExplicitReferenceCount,
    int BattleCount);

public sealed record SmokeResult(
    string DataDirectory,
    string GameId,
    string SmokeConfigPath,
    ContentPackageIdentity ContentPackageIdentity,
    int LoadedSourceCount,
    string CardDuelPhase,
    int CardDuelPlayerHandCount,
    int CardDuelDeckCount,
    int CardDuelEventCount,
    int CardDuelRestoredHandCount,
    string WorldviewId,
    int PartyCount,
    int CharacterCount,
    int ItemCount,
    int ShopCount,
    int BattleCount,
    int BattleEncounterCount,
    int StorySegmentCount,
    int StoryPresentationDialogueCount,
    int StoryPresentationChoiceCount,
    int StoryPresentationBattleCount,
    int StoryPresentationCommandCount,
    int StoryPresentationIssueCount,
    int StoryPresentationErrorCount,
    int StoryPresentationUnknownCommandCount,
    int StoryInvocationCommandCount,
    int StoryInvocationPredicateCount,
    int StoryInvocationDeferredCount,
    int StoryInvocationErrorCount,
    IReadOnlyList<StoryInvocationIssueSmokeResult> StoryInvocationIssues,
    int MudRoomCount,
    int MudActionCount,
    string StoryCommand,
    string MudRoom,
    string Shop,
    int ShopProductCount,
    string ItemUseItem,
    string ItemUseTarget,
    int ItemUseTargetHpBefore,
    int ItemUseTargetHpAfter,
    int ItemUseInventoryRemaining,
    string BattleEncounter,
    string Battle,
    int BattleUnitCount,
    string BattleProjectionEncounter,
    string BattleProjectionOutcome,
    int BattleProjectionSilverDelta,
    string BattleProjectionItem,
    int BattleProjectionItemDelta,
    string BattleProjectionStoryFlag,
    string BattleTopologyEncounter,
    string BattleTopologyBattle,
    string BattleTopology,
    int BattleTopologyWidth,
    int BattleTopologyHeight,
    int BattleTopologyBlockedCount,
    int BattleTopologyUnitCount,
    string BattleTopologyImpactType,
    int BattleTopologyImpactSize,
    int BattleTopologyImpactCount,
    int BattleResultProjectionFullyConfiguredCount,
    int BattleResultProjectionIssueCount,
    int BattleResultProjectionMissingCount,
    int BattleResultProjectionWithoutWritebackCount,
    int BattleResultProjectionReferenceIssueCount,
    IReadOnlyList<BattleResultProjectionIssueSmokeResult> BattleResultProjectionIssues,
    int WorldLocationProjectionLocationCount,
    int WorldLocationProjectionInteractionCount,
    int WorldLocationProjectionConnectionCount,
    int WorldLocationProjectionMapCount,
    int WorldLocationProjectionMapLocationCount,
    int WorldLocationProjectionMudRoomCount,
    int WorldLocationProjectionWorldZoneCount,
    IReadOnlyList<WorldLocationProjectionSampleSmokeResult> WorldLocationProjectionSamples,
    int WorldInteractionDiagnosticIssueCount,
    int WorldInteractionDiagnosticErrorCount,
    int WorldInteractionDiagnosticWarningCount,
    IReadOnlyList<WorldInteractionDiagnosticIssueSmokeResult> WorldInteractionDiagnosticIssues,
    string GameplayLoopPhase,
    int GameplayLoopActionCount,
    int GameplayLoopSurfaceCount,
    bool GameplayLoopIntegrated,
    bool FrameworkReady,
    int FrameworkReadinessCheckCount,
    int FrameworkReadinessPassedCount,
    int FrameworkReadinessFrameworkIssueCount,
    int FrameworkReadinessContentIssueCount,
    int FrameworkReadinessWarningCount,
    IReadOnlyList<FrameworkReadinessIssueSmokeResult> FrameworkReadinessIssues,
    int SaveVersion,
    int SaveCharacterCount,
    string OnlineState,
    int OnlineActivityCount,
    int OnlineFrameworkCheckCount,
    int OnlineFrameworkPassedCount,
    int OnlineFrameworkIssueCount);

public sealed record StoryInvocationIssueSmokeResult(
    string Code,
    string Status,
    string InvocationKind,
    string Name,
    string SourceId,
    string JsonPointer,
    string Message);

public sealed record BattleResultProjectionIssueSmokeResult(
    string EncounterId,
    string EncounterName,
    string BattleId,
    string BattleName,
    string Outcome,
    string Status,
    string Detail);

public sealed record WorldLocationProjectionSampleSmokeResult(
    string Id,
    string SourceKind,
    string SourceId,
    string Name,
    string? ParentLocationId,
    int ConnectionCount,
    int InteractionCount);

public sealed record WorldInteractionDiagnosticIssueSmokeResult(
    string Severity,
    string Code,
    string Scope,
    string OwnerId,
    string? TargetId,
    string Message);

public sealed record FrameworkReadinessIssueSmokeResult(
    string Severity,
    string Category,
    string Code,
    string Area,
    string Message);

public sealed record ShopSmokeResult(
    string ShopId,
    int ProductCount);

public sealed record BattleSmokeResult(
    string EncounterId,
    string BattleId,
    int UnitCount);

public sealed record CardDuelSmokeResult(
    string Phase,
    int PlayerHandCount,
    int DeckCount,
    int EventCount);

public sealed record ItemUseSmokeResult(
    string ItemId,
    string TargetCharacterId,
    int HpBeforeDamage,
    int HpBefore,
    int HpAfter,
    int RemainingQuantity);

public sealed record HeadlessSmokeBattleProjectionConfig
{
    public bool Enabled { get; set; } = true;

    public string? EncounterId { get; set; }

    public string Outcome { get; set; } = BattleResultProjectionOutcomes.Win;

    public int? ExpectedSilverDelta { get; set; }

    public string? ExpectedItemId { get; set; }

    public int? ExpectedItemQuantity { get; set; }

    public string? ExpectedStoryFlag { get; set; }
}

public sealed record BattleProjectionSmokeResult(
    string EncounterId,
    string Outcome,
    int SilverDelta,
    string ItemId,
    int ItemDelta,
    string StoryFlag);

public sealed record BattleTopologySmokeResult(
    string EncounterId,
    string BattleId,
    string Topology,
    int Width,
    int Height,
    int BlockedCount,
    int UnitCount,
    string ImpactType,
    int ImpactSize,
    int ImpactCount);
