using System.Text.Json;
using Game.Application;
using Game.Content.Loading;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Serialization;
using Game.Core.Story;
using Game.Headless;

using Game.Foundation.Serialization;

namespace Game.Tests;

[Trait("Scope", "HostRepo")]
public sealed class HeadlessSmokeConfigTests
{
    private static string RealContentDirectoryPath =>
        Path.Combine(AppContext.BaseDirectory, "data");

    [Fact]
    public void RealSmokeConfig_TargetsRunnableContent()
    {
        var smokeConfig = LoadSmokeConfig();
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(smokeConfig.InitialPartyIds);
        state.Currency.AddSilver(smokeConfig.InitialSilver);
        var session = new GameSession(state, repository, config: gameConfig);

        var mudResult = session.MudCommandService.EnterRoom(smokeConfig.MudRoomId!);
        Assert.True(mudResult.Success);

        var shopView = session.ShopService.Open(smokeConfig.ShopId!);
        Assert.NotEmpty(shopView.Products);
        Assert.NotNull(smokeConfig.ItemUse);
        var itemUse = smokeConfig.ItemUse!;
        var product = Assert.Single(shopView.Products.Where(product => product.Item.Id == itemUse.ItemId));
        Assert.True(session.ShopService.Buy(shopView.Definition.Id, product.ProductIndex, itemUse.Quantity).Success);
        var target = session.State.Party.GetMember(itemUse.TargetCharacterId!);
        target.SetCurrentHp(Math.Max(0, target.CurrentHp - itemUse.DamageHpBeforeUse));
        var hpBeforeUse = target.CurrentHp;
        var itemEntry = session.State.Inventory.GetStack(product.Item);
        var itemUseResult = session.ItemUseService.Use(itemEntry, target.Id);
        Assert.True(itemUseResult.Success);
        Assert.True(target.CurrentHp > hpBeforeUse);

        var battleRequest = session.BattleEncounterService.Resolve(smokeConfig.BattleEncounterId!);
        var deployment = session.BattleEncounterDeploymentService.Resolve(battleRequest);
        Assert.True(smokeConfig.BattleSelectedCharacterIds.Count <= deployment.DeploySlotCount);
        foreach (var characterId in smokeConfig.BattleSelectedCharacterIds)
        {
            Assert.True(session.State.Party.ContainsMember(characterId));
        }

        var battleState = session.BattleService.BuildBattleState(
            battleRequest.Battle,
            smokeConfig.BattleSelectedCharacterIds);
        Assert.NotEmpty(battleState.Units);

        Assert.NotNull(smokeConfig.BattleProjection);
        var battleProjection = smokeConfig.BattleProjection!;
        var projectionEncounterId = string.IsNullOrWhiteSpace(battleProjection.EncounterId)
            ? smokeConfig.BattleEncounterId!
            : battleProjection.EncounterId!;
        var projectionRequest = session.BattleEncounterService.Resolve(projectionEncounterId);
        var silverBeforeProjection = session.State.Currency.Silver;
        var itemQuantityBeforeProjection = string.IsNullOrWhiteSpace(battleProjection.ExpectedItemId)
            ? 0
            : ResolveInventoryQuantity(session, battleProjection.ExpectedItemId);

        var projectionResult = session.BattleEncounterResultProjectionService.Apply(
            projectionRequest,
            battleProjection.Outcome);

        Assert.True(projectionResult.HasProjection);
        Assert.NotNull(battleProjection.ExpectedSilverDelta);
        Assert.Equal(
            battleProjection.ExpectedSilverDelta.Value,
            session.State.Currency.Silver - silverBeforeProjection);
        if (!string.IsNullOrWhiteSpace(battleProjection.ExpectedItemId))
        {
            Assert.NotNull(battleProjection.ExpectedItemQuantity);
            Assert.Equal(
                battleProjection.ExpectedItemQuantity.Value,
                ResolveInventoryQuantity(session, battleProjection.ExpectedItemId) - itemQuantityBeforeProjection);
        }
        if (!string.IsNullOrWhiteSpace(battleProjection.ExpectedStoryFlag))
        {
            Assert.True(session.State.Story.TryGetVariable(battleProjection.ExpectedStoryFlag, out var flag));
            Assert.True(flag.AsBoolean(battleProjection.ExpectedStoryFlag));
        }
    }

    [Fact]
    public void RealSmokeConfig_BattleTopologyTargetsRunnableHexContent()
    {
        var smokeConfig = LoadSmokeConfig();
        Assert.NotNull(smokeConfig.BattleTopology);
        var topologyConfig = smokeConfig.BattleTopology!;
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(smokeConfig.InitialPartyIds);
        var session = new GameSession(state, repository, config: gameConfig);

        var request = session.BattleEncounterService.Resolve(topologyConfig.EncounterId!);
        var deployment = session.BattleEncounterDeploymentService.Resolve(request);
        Assert.True(topologyConfig.SelectedCharacterIds.Count <= deployment.DeploySlotCount);
        foreach (var characterId in topologyConfig.SelectedCharacterIds)
        {
            Assert.True(session.State.Party.ContainsMember(characterId));
        }

        var battleState = session.BattleService.BuildBattleState(
            request.Battle,
            topologyConfig.SelectedCharacterIds);
        var expectedTopology = BattleGridTopologyCatalog.Resolve(topologyConfig.ExpectedTopology);
        Assert.Equal(expectedTopology.Kind, battleState.Grid.Topology.Kind);
        Assert.Equal(topologyConfig.ExpectedWidth, battleState.Grid.Width);
        Assert.Equal(topologyConfig.ExpectedHeight, battleState.Grid.Height);
        Assert.Equal(topologyConfig.ExpectedBlockedCount, battleState.Grid.Blocked.Count);
        Assert.Equal(topologyConfig.ExpectedUnitCount, battleState.Units.Count);
        Assert.Equal("star", topologyConfig.ImpactType);

        var source = Assert.Single(battleState.Units.Where(unit => unit.Team == gameConfig.BattlePlayerTeam), unit =>
            unit.Character.Id == topologyConfig.SelectedCharacterIds[0]);
        var target = battleState.Units.First(unit => unit.Team != source.Team);
        var impactPositions = BattleEngine.GetImpactPositions(
                battleState.Grid.Topology,
                source.Position,
                target.Position,
                SkillImpactType.Star,
                topologyConfig.ImpactSize)
            .Where(battleState.Grid.Contains)
            .ToHashSet();
        Assert.Equal(topologyConfig.ExpectedImpactCount, impactPositions.Count);
    }

    [Fact]
    public void RealContent_BattleResultProjectionCoverageCanBeScanned()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(gameConfig.InitialPartyCharacterIds);
        var journalCountBefore = state.Journal.Entries.Count;
        var battleHistoryCountBefore = state.BattleHistory.Entries.Count;
        var session = new GameSession(state, repository, config: gameConfig);

        var coverage = session.BattleEncounterResultPreviewService.GetCoverage();

        Assert.Equal(repository.GetBattleEncounters().Count, coverage.EncounterCount);
        Assert.Equal(
            coverage.MissingProjectionCount + coverage.ProjectionWithoutWritebackCount + coverage.ReferenceIssueCount,
            coverage.IssueCount);
        Assert.All(
            coverage.Issues,
            issue =>
            {
                Assert.False(string.IsNullOrWhiteSpace(issue.EncounterId));
                Assert.False(string.IsNullOrWhiteSpace(issue.BattleId));
                Assert.Contains(
                    issue.Status,
                    [
                        BattleEncounterResultPreviewService.StatusMissingProjection,
                        BattleEncounterResultPreviewService.StatusProjectionWithoutWriteback,
                        BattleEncounterResultPreviewService.StatusMissingItemReference,
                        BattleEncounterResultPreviewService.StatusMissingFlowTarget,
                        BattleEncounterResultPreviewService.StatusMissingFlowReference,
                    ]);
            });
        Assert.Equal(journalCountBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryCountBefore, session.State.BattleHistory.Entries.Count);
    }

    [Fact]
    public void RealContent_WorldInteractionDiagnosticsCanBeScanned()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(gameConfig.InitialPartyCharacterIds);
        var silverBefore = state.Currency.Silver;
        var goldBefore = state.Currency.Gold;
        var journalCountBefore = state.Journal.Entries.Count;
        var battleHistoryCountBefore = state.BattleHistory.Entries.Count;
        var session = new GameSession(state, repository, config: gameConfig);

        var report = session.WorldInteractionContentDiagnosticService.Scan();

        Assert.Equal(repository.GetMaps().Count, report.MapCount);
        Assert.Equal(repository.GetMudRooms().Count, report.MudRoomCount);
        Assert.Equal(repository.GetWorldZones().Count, report.WorldZoneCount);
        Assert.Equal(repository.GetWorldNpcs().Count, report.WorldNpcCount);
        Assert.Equal(report.ErrorCount + report.WarningCount, report.IssueCount);
        Assert.All(
            report.Issues,
            issue =>
            {
                Assert.Contains(
                    issue.Severity,
                    [
                        WorldInteractionContentDiagnosticService.SeverityError,
                        WorldInteractionContentDiagnosticService.SeverityWarning,
                    ]);
                Assert.False(string.IsNullOrWhiteSpace(issue.Code));
                Assert.False(string.IsNullOrWhiteSpace(issue.Scope));
                Assert.False(string.IsNullOrWhiteSpace(issue.OwnerId));
                Assert.False(string.IsNullOrWhiteSpace(issue.Message));
            });
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(goldBefore, session.State.Currency.Gold);
        Assert.Equal(journalCountBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryCountBefore, session.State.BattleHistory.Entries.Count);
    }

    [Fact]
    public void RealContent_WorldLocationProjectionCanBeBuiltWithoutSideEffects()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(RealContentDirectoryPath);
        var gameConfig = LoadGameConfig();
        var state = new NewGameStateFactory(repository, gameConfig).Create(gameConfig.InitialPartyCharacterIds);
        var silverBefore = state.Currency.Silver;
        var goldBefore = state.Currency.Gold;
        var inventoryBefore = state.Inventory.Entries.Count;
        var journalCountBefore = state.Journal.Entries.Count;
        var battleHistoryCountBefore = state.BattleHistory.Entries.Count;
        var mudOutputCountBefore = state.MudSession.OutputBuffer.Count;
        var session = new GameSession(state, repository, config: gameConfig);

        var projection = session.WorldLocationProjectionService.BuildProjection();

        Assert.Equal(repository.GetMaps().Count, projection.MapCount);
        Assert.Equal(repository.GetMaps().Sum(static map => map.Locations.Count), projection.MapLocationCount);
        Assert.Equal(repository.GetMudRooms().Count, projection.MudRoomCount);
        Assert.Equal(repository.GetWorldZones().Count, projection.WorldZoneCount);
        Assert.Equal(
            projection.MapCount + projection.MapLocationCount + projection.MudRoomCount + projection.WorldZoneCount,
            projection.LocationCount);
        Assert.True(projection.InteractionCount > 0);
        Assert.True(projection.ConnectionCount > 0);
        Assert.All(
            projection.Locations,
            location =>
            {
                Assert.False(string.IsNullOrWhiteSpace(location.Id));
                Assert.False(string.IsNullOrWhiteSpace(location.SourceKind));
                Assert.False(string.IsNullOrWhiteSpace(location.SourceId));
                Assert.False(string.IsNullOrWhiteSpace(location.Name));
            });
        Assert.Equal(silverBefore, session.State.Currency.Silver);
        Assert.Equal(goldBefore, session.State.Currency.Gold);
        Assert.Equal(inventoryBefore, session.State.Inventory.Entries.Count);
        Assert.Equal(journalCountBefore, session.State.Journal.Entries.Count);
        Assert.Equal(battleHistoryCountBefore, session.State.BattleHistory.Entries.Count);
        Assert.Equal(mudOutputCountBefore, session.State.MudSession.OutputBuffer.Count);
    }

    [Fact]
    public async Task HeadlessMain_CanWriteContentToolingExport()
    {
        var exportPath = Path.Combine(
            Path.GetTempPath(),
            $"jyxr-headless-content-export-{Guid.NewGuid():N}.json");

        try
        {
            var exitCode = 0;
            try
            {
                exitCode = await Program.Main(
                [
                    "--data",
                    RealContentDirectoryPath,
                    "--json",
                    "--export",
                    exportPath,
                ]);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    $"Headless main threw: {exception.GetType().Name}: {exception.Message}",
                    exception);
            }

            if (exitCode != 0)
            {
                // Program.Main 把异常写入 Console.Error（xunit 捕获显示在测试输出中）。
                throw new InvalidOperationException(
                    $"Headless main returned {exitCode}; see test output for the stderr exception.");
            }

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(exportPath));

            using var document = JsonDocument.Parse(File.ReadAllText(exportPath));
            var root = document.RootElement;
            Assert.Equal(HeadlessContentToolingExport.CurrentVersion, root.GetProperty("version").GetInt32());
            Assert.True(root.GetProperty("smoke").GetProperty("partyCount").GetInt32() > 0);
            var smoke = root.GetProperty("smoke");
            var smokeProjectionIssueCount = smoke.GetProperty("battleResultProjectionIssueCount").GetInt32();
            var smokeProjectionIssueSamples = smoke.GetProperty("battleResultProjectionIssues").GetArrayLength();
            Assert.Equal(0, smokeProjectionIssueCount);
            Assert.True(smokeProjectionIssueSamples <= 10);
            Assert.True(smokeProjectionIssueSamples <= smokeProjectionIssueCount);
            Assert.True(smoke.GetProperty("frameworkReady").GetBoolean());
            Assert.True(smoke.GetProperty("frameworkReadinessCheckCount").GetInt32() > 0);
            Assert.True(smoke.GetProperty("frameworkReadinessFrameworkIssueCount").GetInt32() == 0);
            Assert.Equal(0, smoke.GetProperty("frameworkReadinessContentIssueCount").GetInt32());
            Assert.True(smoke.GetProperty("gameplayLoopIntegrated").GetBoolean());
            Assert.True(smoke.GetProperty("gameplayLoopSurfaceCount").GetInt32() >= 5);
            Assert.True(smoke.GetProperty("gameplayLoopActionCount").GetInt32() > 0);
            Assert.True(smoke.GetProperty("storyPresentationDialogueCount").GetInt32() > 0);
            Assert.True(smoke.GetProperty("storyPresentationCommandCount").GetInt32() > 0);
            Assert.True(root.GetProperty("battleObjectiveCoverage").GetProperty("battleCount").GetInt32() > 0);
            Assert.True(root.GetProperty("battleObjectivePreviews").GetArrayLength() > 0);
            Assert.True(root.GetProperty("battleResultProjectionCoverage").GetProperty("encounterCount").GetInt32() > 0);
            Assert.True(root.GetProperty("battleResultPreviews").GetArrayLength() > 0);
            Assert.Equal(
                WorldLocationCatalogDefinition.CurrentVersion,
                root.GetProperty("worldLocationCatalog").GetProperty("version").GetInt32());
            Assert.True(root.GetProperty("worldLocationCatalog").GetProperty("locations").GetArrayLength() > 0);
            Assert.True(root.GetProperty("worldLocationProjection").GetProperty("locationCount").GetInt32() > 0);
            Assert.True(root.GetProperty("worldLocationProjection").GetProperty("locations").GetArrayLength() > 0);
            Assert.True(root.GetProperty("worldInteractionDiagnostics").GetProperty("mapCount").GetInt32() > 0);
            var gameplayLoopSnapshot = root.GetProperty("gameplayLoopSnapshot");
            Assert.True(gameplayLoopSnapshot.GetProperty("capabilities").GetProperty("isIntegrated").GetBoolean());
            Assert.True(gameplayLoopSnapshot.GetProperty("actions").GetArrayLength() > 0);
            var storyPresentation = root.GetProperty("storyPresentation");
            Assert.True(storyPresentation.GetProperty("segmentCount").GetInt32() > 0);
            Assert.True(storyPresentation.GetProperty("interactiveStepCount").GetInt32() > 0);
            var readiness = root.GetProperty("frameworkReadiness");
            Assert.True(readiness.GetProperty("isFrameworkReady").GetBoolean());
            Assert.True(readiness.GetProperty("checkCount").GetInt32() > 0);
            Assert.True(readiness.GetProperty("frameworkIssueCount").GetInt32() == 0);
        }
        finally
        {
            if (File.Exists(exportPath))
            {
                File.Delete(exportPath);
            }
        }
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

    private static HeadlessSmokeConfig LoadSmokeConfig()
    {
        var path = Path.Combine(RealContentDirectoryPath, "smoke-config.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<HeadlessSmokeConfig>(json, GameJson.Default)
            ?? throw new InvalidOperationException($"Unable to deserialize smoke config: {path}");
    }

    private static GameConfig LoadGameConfig()
    {
        var path = Path.Combine(RealContentDirectoryPath, "game-config.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<GameConfig>(json, GameJson.Default)
            ?? throw new InvalidOperationException($"Unable to deserialize game config: {path}");
    }
}
