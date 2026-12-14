using System.Reflection;
using Game.Application;
using Xunit;

namespace Game.Tests.Architecture;

/// <summary>
/// 规则组 F：会话公开面基线守卫（roadmap §15 Step 4 验收「Session 公开面不再增长」）。
/// <see cref="GameSession"/> 的公开成员是存量兼容门面（Godot 宿主装配/UI 消费），
/// 基线**只减不增**：新增服务必须经 internal 模块 context / 能力端口暴露
/// （<c>Clock</c>/<c>RandomService</c>/<c>ProgressionContext</c> 即该模式）。
/// 确需新增公开成员时，在同一变更中更新基线并写明理由（谁消费、为何不能走模块 context/端口）——
/// 该基线变更即人工审查点，规则与豁免纪律见 docs/architecture/architecture-guards.md 规则组 F。
/// </summary>
public sealed class GameSessionPublicSurfaceGuardTests
{
    // F1 基线（2026-11-06 建立）：与 src/Game.Application/GameSession.cs:148-249 的 public 属性一一对应。
    private static readonly IReadOnlySet<string> PublicPropertyBaseline =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "Events",
            "State",
            "Profile",
            "OnlineIdentity",
            "Config",
            "Settings",
            "ContentRepository",
            "BattleContext",
            "StoryContext",
            "WorldContext",
            "GameActionContext",
            "OnlinePlatformService",
            "OnlineIdentityService",
            "OnlineBattleReportPayloadBuilder",
            "OnlineBattleReportQueueService",
            "OnlineRewardService",
            "OnlineAccountService",
            "OnlineCloudSaveService",
            "OnlineLeaderboardService",
            "OnlineMailboxService",
            "OnlineAnnouncementService",
            "OnlineQuestService",
            "WorldviewService",
            "SaveGameService",
            "ProfileService",
            "SessionFlowService",
            "RomanceService",
            "EndingResolverService",
            "RomanceDiagnosticService",
            "PartyService",
            "InventoryService",
            "ChestService",
            "CharacterService",
            "SkillMasteryService",
            "LifeOriginService",
            "ItemUseService",
            "BattleItemUseService",
            "ShopService",
            "EquipmentRefinementService",
            "BattleHistoryService",
            "BattleReportService",
            "BattleReplayDiagnosticService",
            "BattleReplayPlaybackService",
            "BattleObjectivePreviewService",
            "BattleAiTurnService",
            "BattleService",
            "BattleEncounterService",
            "BattleEncounterDeploymentService",
            "BattleEncounterResultProjectionService",
            "BattleEncounterResultPreviewService",
            "BattleEncounterFlowService",
            "SpecialBattleService",
            "WorldTriggerService",
            "MapService",
            "GameActionDispatcher",
            "MudCommandService",
            "WorldLocationCatalogService",
            "WorldLocationProjectionService",
            "WorldInteractionContentDiagnosticService",
            "GameplayLoopService",
            "StoryPresentationService",
            "StoryInvocationAuditService",
            "ProfileOwnershipAuditService",
            "GameFrameworkReadinessService",
            "StoryTimeKeyExpirationService",
            "StoryService",
            "CultivationService",
            "DeathPenaltyService",
            "AlchemyService",
            "HomeService",
            "ExplorationService",
            "BondService",
            "VenueService",
            "QuestService",
            "ArtifactService",
            "FormationService",
            "MountService",
            "DungeonService",
            "ActivityService",
            "AchievementService",
            "SkillService",
            "RosterService",
            "StorageService",
            "EconomyService",
            "WorldBossService",
            "FactionService",
            "CardDuelService",
            "WorldMapService",
            "WorldNpcEncounterService",
            "EventEngineService",
        };

    // F1 基线（2026-11-06 建立）：GameSession.cs:251-268 的 public 方法。
    private static readonly IReadOnlySet<string> PublicMethodBaseline =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "ReplaceState",
            "ReplaceProfile",
            "ReplaceOnlineIdentity",
        };

    [Fact]
    public void GameSession_PublicSurface_DoesNotGrowBeyondBaseline()
    {
        var sessionType = typeof(GameSession);

        var currentProperties = sessionType
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .ToArray();
        var currentMethods = sessionType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            // 排除属性访问器等编译器生成的 SpecialName 方法（get_X/set_X 已由属性基线覆盖）。
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .ToArray();

        var addedProperties = currentProperties
            .Where(name => !PublicPropertyBaseline.Contains(name))
            .ToArray();
        var addedMethods = currentMethods
            .Where(name => !PublicMethodBaseline.Contains(name))
            .ToArray();
        var staleBaselineEntries = PublicPropertyBaseline
            .Where(name => !currentProperties.Contains(name))
            .Concat(PublicMethodBaseline.Where(name => !currentMethods.Contains(name)))
            .ToArray();

        var problems = new List<string>();
        if (addedProperties.Length > 0)
        {
            problems.Add(
                "New public properties on GameSession (public surface must not grow):\n  " +
                string.Join("\n  ", addedProperties));
        }

        if (addedMethods.Length > 0)
        {
            problems.Add(
                "New public methods on GameSession (public surface must not grow):\n  " +
                string.Join("\n  ", addedMethods));
        }

        if (staleBaselineEntries.Length > 0)
        {
            problems.Add(
                "Baseline entries no longer present on GameSession (baseline is shrink-only; " +
                "drop them in the same change that removed the members):\n  " +
                string.Join("\n  ", staleBaselineEntries));
        }

        Assert.True(
            problems.Count == 0,
            "GameSession public surface baseline violated (docs/architecture/architecture-guards.md rule group F).\n" +
            "New capabilities must be exposed via internal module contexts / capability ports. " +
            "If a public member is genuinely required, update " +
            nameof(GameSessionPublicSurfaceGuardTests) + " baselines in the same change with a justification " +
            "(who consumes it and why a module context / port cannot serve).\n" +
            string.Join("\n", problems));
    }
}
