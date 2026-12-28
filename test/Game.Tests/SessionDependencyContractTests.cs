using Game.Application;
using Game.Application.Composition;
using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Story;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 会话依赖收敛验收（roadmap Step 4）：
/// 代表性 Battle/Story/World/Progression 服务的公共构造不再依赖完整 GameSession；
/// 成长模块上下文参与读档 ReplaceState 同步；新服务可以只用模块上下文构造。
/// </summary>
public sealed class SessionDependencyContractTests
{
    public static TheoryData<Type> RepresentativeServices => new()
    {
        typeof(BattleHistoryService),
        typeof(StoryTimeKeyExpirationService),
        typeof(WorldTriggerService),
        typeof(SkillMasteryService),
        typeof(LifeOriginService),
        // 2026-11-06 第二批：Battle 部署/结果预览/重放诊断 与 World 位置投影。
        typeof(BattleEncounterDeploymentService),
        typeof(BattleEncounterResultPreviewService),
        typeof(BattleReplayDiagnosticService),
        typeof(WorldLocationProjectionService),
        // 2026-11-07 第三批：World 时间谓词、剧情变量解析、世界 NPC 遭遇规则解析。
        typeof(WorldTimePredicates),
        typeof(StoryVariableResolver),
        typeof(WorldNpcEncounterService),
    };

    [Theory]
    [MemberData(nameof(RepresentativeServices))]
    public void RepresentativeServices_DoNotTakeGameSessionInAnyConstructor(Type serviceType)
    {
        var constructors = serviceType.GetConstructors();
        Assert.NotEmpty(constructors);

        var offending = constructors
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => parameter.ParameterType == typeof(GameSession))
            .Select(parameter => parameter.Name)
            .ToList();

        Assert.True(
            offending.Count == 0,
            $"{serviceType.Name} must not depend on the full GameSession; " +
            $"offending constructor parameters: {string.Join(", ", offending)}");
    }

    [Fact]
    public void GameSession_CapabilityPortsAndProgressionContextStayInternal()
    {
        // roadmap Step 4：Session 公开面不得增长——能力端口与模块上下文保持 internal。
        var publicMembers = typeof(GameSession)
            .GetProperties()
            .Where(property => property.GetMethod is { IsPublic: true })
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in new[] { "Clock", "RandomService", "ProgressionContext" })
        {
            Assert.False(
                publicMembers.Contains(name),
                $"GameSession.{name} must stay internal; the public surface must not grow.");
        }
    }

    [Fact]
    public void ReplaceState_SynchronizesProgressionModuleContext()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var replacement = new GameState();

        session.ReplaceState(replacement);

        Assert.Same(replacement, session.State);
        Assert.Same(replacement, session.BattleContext.State);
        Assert.Same(replacement, session.StoryContext.State);
        Assert.Same(replacement, session.WorldContext.State);
        Assert.Same(replacement, session.ProgressionContext.State);
    }

    [Fact]
    public void BattleEncounterDeploymentService_ReadsStateThroughModuleContextAfterReplaceState()
    {
        // 回归：若服务直接捕获构造时的 GameState 引用，读档 ReplaceState 后会继续用旧队伍。
        var repository = TestContentFactory.CreateRepository(
            characters:
            [
                TestContentFactory.CreateCharacterDefinition("hero"),
                TestContentFactory.CreateCharacterDefinition("replacement"),
            ],
            battles:
            [
                new BattleDefinition
                {
                    Id = "battle_gate",
                    Name = "battle_gate",
                    MapId = "test_map",
                    Participants =
                    [
                        new BattleParticipantDefinition
                        {
                            Position = new GridPosition(0, 0),
                            Team = 1,
                            Facing = 1,
                            PartyIndex = 0,
                        },
                    ],
                },
            ],
            battleEncounters:
            [
                new BattleEncounterDefinition
                {
                    Id = "encounter_gate",
                    BattleId = "battle_gate",
                    Deployment = new BattleEncounterDeploymentDefinition { AllowSelection = false },
                },
            ]);

        var oldState = new GameState();
        oldState.SetParty(CreateParty(oldState, repository, ["hero"]));
        var session = new GameSession(oldState, repository);
        var request = session.BattleEncounterService.Resolve("encounter_gate");

        var replacementState = new GameState();
        replacementState.SetParty(CreateParty(replacementState, repository, ["replacement"]));
        session.ReplaceState(replacementState);

        var decision = session.BattleEncounterDeploymentService.Resolve(request);

        Assert.Equal(["replacement"], decision.SelectedCharacterIds);
    }

    [Fact]
    public void WorldLocationProjectionService_WorksFromCatalogServiceOnly()
    {
        // 只依赖同模块的 WorldLocationCatalogService，无需完整 Session。
        var repository = TestContentFactory.CreateRepository(
            maps: [new MapDefinition { Id = "world_map", Name = "World Map" }]);
        var state = new GameState();
        var worldContext = new WorldModuleContext(state, repository, new GameConfig(), new SessionEvents());
        var catalog = new WorldLocationCatalogService(worldContext);

        var projection = new WorldLocationProjectionService(catalog);

        Assert.Same(catalog.BuildCatalog(), projection.BuildCatalog());
        Assert.True(projection.BuildProjection().LocationCount > 0);
    }

    [Fact]
    public void BattleEncounterResultPreviewService_WorksFromBattleContentPortsOnly()
    {
        // 只依赖 BattleEncounterService + 5 个既有内容端口，无需完整 Session。
        var battle = new BattleDefinition { Id = "battle_gate", Name = "Gate Battle", MapId = "test_map" };
        var encounter = new BattleEncounterDefinition { Id = "encounter_gate", BattleId = battle.Id };
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter]);
        var state = new GameState();
        var battleContext = new BattleModuleContext(state, repository, new GameConfig(), new SessionEvents());

        var service = new BattleEncounterResultPreviewService(
            new BattleEncounterService(battleContext),
            repository,
            repository,
            repository,
            repository,
            repository);

        var preview = service.GetPreview("encounter_gate");

        Assert.Equal("encounter_gate", preview.EncounterId);
        Assert.Equal(battle.Id, preview.BattleId);
        Assert.Equal(3, preview.Outcomes.Count);
    }

    [Fact]
    public void BattleReplayDiagnosticService_WorksFromReportLookupDelegateOnly()
    {
        // 只依赖只读按 runId 查询委托，无需完整 Session（也避免与 BattleReportService 形成构造环）。
        var report = new BattleReport(
            "run_1",
            "battle_gate",
            "story",
            BattleResultProjectionOutcomes.Win,
            new Game.Core.Persistence.ClockRecord(1, 1, 1, TimeSlot.Chen),
            new Game.Core.Persistence.ClockRecord(1, 1, 1, TimeSlot.Si),
            [],
            null,
            null,
            null,
            null,
            []);
        var lookups = new List<string>();

        var service = new BattleReplayDiagnosticService(runId =>
        {
            lookups.Add(runId);
            return report;
        });

        var diagnostic = service.InspectReport("run_1");

        Assert.Equal(["run_1"], lookups);
        Assert.Equal("run_1", diagnostic.RunId);
        Assert.False(diagnostic.HasSession);
    }

    private static Party CreateParty(
        GameState state,
        IContentRepository repository,
        IReadOnlyList<string> characterIds)
    {
        var party = new Party();
        foreach (var characterId in characterIds)
        {
            party.AddMember(TestContentFactory.CreateCharacterInstance(
                characterId,
                repository.GetCharacter(characterId),
                state.EquipmentInstanceFactory));
        }

        return party;
    }

    [Fact]
    public void SkillMasteryService_WorksFromModuleContextOnly()
    {
        // 新服务只需要模块上下文（状态 + 配置 + 成长内容端口 + 事件），无需完整 Session。
        var skill = TestContentFactory.CreateExternalSkill("sword");
        var state = new GameState();
        var context = new ProgressionModuleContext(
            state,
            new GameConfig(),
            TestContentFactory.CreateRepository(externalSkills: [skill]),
            new SessionEvents());

        var service = new SkillMasteryService(context);
        var newBonus = service.GrantMaxLevelBonus(skill.Id, 3);

        Assert.Equal(3, newBonus);
        Assert.Equal(3, state.SkillMastery.GetMaxLevelBonus(skill.Id));
        Assert.Equal(
            context.Config.MaxExternalSkillLevel + 3,
            service.GetEffectiveMaxLevel(skill.Id));
    }

    [Fact]
    public void LifeOriginService_GrantsStatPointsViaInjectedContract()
    {
        var talent = new Game.Core.Definitions.LifeOriginTalentDefinition
        {
            Id = "tough_body",
            Name = "tough_body",
            Grade = 1,
            Weight = 1,
            BonusStatPoints = 2,
            Tags = ["test"],
        };
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(
            "hero", TestContentFactory.CreateCharacterDefinition("hero"), state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var context = new ProgressionModuleContext(
            state,
            new GameConfig(),
            TestContentFactory.CreateRepository(lifeOriginTalents: [talent]),
            new SessionEvents());

        var granted = new List<(string CharacterId, int Points)>();
        var service = new LifeOriginService(
            context,
            grantStatPoints: (characterId, points) => granted.Add((characterId, points)),
            random: new Game.Foundation.Engine.DeterministicRandomService(5));

        var result = service.SelectTalent("hero", talent.Id);

        Assert.Equal(talent.Id, result.Talent.Id);
        var grant = Assert.Single(granted);
        Assert.Equal(("hero", 2), grant);
    }

    [Fact]
    public void WorldTimePredicates_WorksFromWorldModuleContextOnly()
    {
        // 只依赖世界模块上下文的状态，无需完整 Session。
        var state = new GameState();
        state.World.Location.ChangeMap("world_map");
        state.World.MapEventProgress.MarkCompleted("world_map|village|0");
        var context = new WorldModuleContext(
            state,
            TestContentFactory.CreateRepository(),
            new GameConfig(),
            new SessionEvents());

        var binder = new GamePredicateBinder(new WorldTimePredicates(context));

        Assert.True(Evaluate(binder, "current_map", ExprValue.FromString("world_map")));
        Assert.False(Evaluate(binder, "current_map", ExprValue.FromString("other_map")));
        Assert.True(Evaluate(binder, "event_completed", ExprValue.FromString("world_map|village|0")));
        Assert.False(Evaluate(binder, "event_completed", ExprValue.FromString("missing_event")));
        Assert.True(Evaluate(binder, "event_not_completed", ExprValue.FromString("missing_event")));
        // 默认时辰为 Chen（ClockState.cs:20）。
        Assert.True(Evaluate(binder, "time_slot", ExprValue.FromString("chen")));
        Assert.False(Evaluate(binder, "not_in_time", ExprValue.FromString("chen")));
        // 默认 1 年 1 月 1 日 → TotalDays = 0。
        Assert.False(Evaluate(binder, "exceed_day", ExprValue.FromNumber(0)));
        Assert.True(Evaluate(binder, "not_exceed_day", ExprValue.FromNumber(0)));
    }

    [Fact]
    public void WorldTimePredicates_ReadsReplacedStateAfterReplaceState()
    {
        // 回归：谓词不得捕获构造时的 GameState；读档 ReplaceState 后必须读取新状态。
        var oldState = new GameState();
        oldState.World.Location.ChangeMap("old_map");
        var repository = TestContentFactory.CreateRepository();
        var session = new GameSession(oldState, repository);
        var binder = new GamePredicateBinder(new WorldTimePredicates(session.WorldContext));

        Assert.True(Evaluate(binder, "current_map", ExprValue.FromString("old_map")));

        var newState = new GameState();
        newState.World.Location.ChangeMap("new_map");
        newState.World.MapEventProgress.MarkCompleted("new_event");
        newState.Clock.AdvanceDays(5);
        session.ReplaceState(newState);

        Assert.True(Evaluate(binder, "current_map", ExprValue.FromString("new_map")));
        Assert.False(Evaluate(binder, "current_map", ExprValue.FromString("old_map")));
        Assert.True(Evaluate(binder, "event_completed", ExprValue.FromString("new_event")));
        Assert.True(Evaluate(binder, "exceed_day", ExprValue.FromNumber(3)));
    }

    [Fact]
    public void StoryVariableResolver_WorksFromStoryModuleContextOnly()
    {
        // 只依赖剧情模块上下文的状态，无需完整 Session。
        var state = new GameState();
        state.Currency.AddSilver(120);
        state.Currency.AddGold(3);
        state.Adventure.SetRound(7);
        state.Adventure.SetSect("huashan");
        state.Adventure.SetRank(2.5);
        state.SpecialBattle.SetZhenlongqijuLevel(4);
        var context = new StoryModuleContext(state, TestContentFactory.CreateRepository(), new SessionEvents());

        var resolver = new StoryVariableResolver(context);

        Assert.True(resolver.TryGetVariable("money", out var money));
        Assert.Equal(120, money.AsNumber("money"));
        Assert.True(resolver.TryGetVariable("yuanbao", out var gold));
        Assert.Equal(3, gold.AsNumber("yuanbao"));
        Assert.True(resolver.TryGetVariable("round", out var round));
        Assert.Equal(7, round.AsNumber("round"));
        Assert.True(resolver.TryGetVariable("game_mode", out var mode));
        Assert.Equal("normal", mode.AsString("game_mode"));
        Assert.True(resolver.TryGetVariable("menpai", out var sect));
        Assert.Equal("huashan", sect.AsString("menpai"));
        Assert.True(resolver.TryGetVariable("rank", out var rank));
        Assert.Equal(2.5, rank.AsNumber("rank"));
        // zhenlong_level 对外是内部等级 + 1（StoryVariableResolver.cs:52）。
        Assert.True(resolver.TryGetVariable("zhenlong_level", out var zhenlong));
        Assert.Equal(5, zhenlong.AsNumber("zhenlong_level"));
        Assert.False(resolver.TryGetVariable("unknown_variable", out _));
    }

    [Fact]
    public void StoryVariableResolver_ReadsReplacedStateAfterReplaceState()
    {
        // 回归：解析器不得捕获构造时的 GameState；读档 ReplaceState 后必须读取新状态。
        var oldState = new GameState();
        oldState.Currency.AddSilver(10);
        oldState.Adventure.SetSect("old_sect");
        var session = new GameSession(oldState, TestContentFactory.CreateRepository());
        var resolver = new StoryVariableResolver(session.StoryContext);

        Assert.True(resolver.TryGetVariable("money", out var before));
        Assert.Equal(10, before.AsNumber("money"));

        var newState = new GameState();
        newState.Currency.AddSilver(999);
        newState.Adventure.SetSect("new_sect");
        session.ReplaceState(newState);

        Assert.True(resolver.TryGetVariable("money", out var after));
        Assert.Equal(999, after.AsNumber("money"));
        Assert.True(resolver.TryGetVariable("menpai", out var sect));
        Assert.Equal("new_sect", sect.AsString("menpai"));
    }

    [Fact]
    public void WorldNpcEncounterService_WorksFromWorldContentPortOnly()
    {
        // 只依赖世界内容端口（遭遇规则表），无需完整 Session 或 GameState。
        var rule = new WorldNpcEncounterRuleDefinition
        {
            Id = "level_1_20",
            MinNpcLevel = 1,
            MaxNpcLevel = 20,
            MapId = "sample_map",
            NameFormat = "{npcName} Lv{npcLevel}",
            PlayerParticipants =
            [
                new BattleParticipantDefinition
                {
                    Position = new GridPosition(2, 1),
                    Team = 1,
                    Facing = 1,
                    PartyIndex = 0,
                },
            ],
            Enemies =
            [
                new WorldNpcEncounterEnemyDefinition
                {
                    Position = new GridPosition(8, 1),
                    Team = 2,
                    Facing = 0,
                    Tier = 1,
                    NameFormat = "{npcName} Lv{npcLevel}",
                },
            ],
        };
        IWorldContent content = TestContentFactory.CreateRepository(worldNpcEncounterRules: [rule]);
        var service = new WorldNpcEncounterService(content);
        var npc = new WorldNpcDefinition { Id = "npc guard", Name = "Gate Guard", ZoneId = "zone", Level = 12 };

        Assert.True(service.CanCreateBattle(npc, out var failureReason));
        Assert.Null(failureReason);

        Assert.True(service.TryCreateBattle(npc, out var battle, out var createFailure));
        Assert.Null(createFailure);
        Assert.NotNull(battle);
        Assert.Equal("world_npc_npc_guard", battle!.Id);
        Assert.Equal("Gate Guard Lv12", battle.Name);
        Assert.Equal("sample_map", battle.MapId);
        var enemy = Assert.Single(battle.RandomParticipants);
        Assert.Equal("Gate Guard Lv12", enemy.Name);

        // 超出规则等级区间时不生成战斗。
        var tooStrong = npc with { Id = "npc_boss", Level = 99 };
        Assert.False(service.CanCreateBattle(tooStrong, out var missingRuleReason));
        Assert.Contains("has no encounter rule", missingRuleReason);
        Assert.False(service.TryCreateBattle(tooStrong, out var noBattle, out _));
        Assert.Null(noBattle);
    }

    private static bool Evaluate(GamePredicateBinder binder, string name, params ExprValue[] args)
    {
        Assert.True(
            binder.TryEvaluate(name, args, CancellationToken.None, out var result),
            $"predicate '{name}' was not bound");
        return result.GetAwaiter().GetResult();
    }
}
