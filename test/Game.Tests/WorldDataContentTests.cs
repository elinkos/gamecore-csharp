using Game.Application;
using Game.Content.Loading;
using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Cultivation;
using Game.Core.Definitions;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Quest;
using Game.Core.Story;
using Game.Core.Worldview;

namespace Game.Tests;

public sealed class WorldDataContentTests
{
    [Fact]
    [Trait("Scope", "HostRepo")]
    public void FormalStoryInvocations_MatchRuntimeCapabilitySchemas()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);

        var report = session.StoryInvocationAuditService.Audit();

        Assert.True(
            report.IsReady,
            string.Join(Environment.NewLine, report.Issues
                .Where(issue => issue.Status == StoryInvocationAuditStatus.Invalid)
                 .Select(issue => $"{issue.Code} {issue.SourceId}{issue.JsonPointer}: {issue.Message}")));
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void SessionFlow_SeparatesCampaignFromPostStorySandbox()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var config = new GameConfig
        {
            WorldviewId = "xianwu",
            InitialPartyCharacterIds = ["主角"],
            CampaignPartyCharacterIds = ["沈照夜"],
            PostStorySandboxElapsedYears = 30,
            PostStorySandboxMudRoomId = "free_jianghu_inn",
        };
        var session = new GameSession(new GameState(), repository, config: config);

        session.SessionFlowService.StartCampaign();
        Assert.Equal(AdventureRunMode.Campaign, session.State.Adventure.RunMode);
        Assert.Contains(session.State.Party.Members, character => character.Id == "沈照夜");
        Assert.Equal(1, session.State.Clock.Year);

        session.SessionFlowService.StartPostStorySandbox();
        Assert.Equal(AdventureRunMode.PostStorySandbox, session.State.Adventure.RunMode);
        Assert.Contains(session.State.Party.Members, character => character.Id == "主角");
        Assert.Equal(31, session.State.Clock.Year);
        Assert.Equal("free_jianghu_inn", session.State.MudSession.CurrentRoomId);
        Assert.True(session.MudCommandService.EnterInitialRoom().Success);
        Assert.Equal("free_jianghu_inn", session.State.MudSession.CurrentRoomId);
    }

    [Fact]
    [Trait("Scope", "HostRepo")]
    public void FormalTextMap_ProjectsGuiheDialogueFlowAndBranchStory()
    {
        var repository = new JsonContentLoader().LoadFromDirectory(
            Path.Combine(AppContext.BaseDirectory, "data"));
        var session = new GameSession(new GameState(), repository);

        Assert.True(session.MudCommandService.EnterRoom("zyty_guihe_entrance").Success);
        Assert.True(session.MudCommandService.ExecuteAction("go:east").Success);

        var ask = session.MudCommandService.GetCurrentRoomView()!.Actions
            .Single(action => action.TargetId == "ask_soup_girl");
        Assert.Equal(InteractionFlowTypes.Story, ask.FlowType);
        Assert.Equal("zyty_guihe_ask_aflu", ask.FlowTargetId);
        Assert.Contains(repository.GetStorySegments(),
            entry => entry.Id == "zyty_guihe_ask_aflu");

        var arrayStory = repository.GetStorySegment("zyty_guihe_inspect_array");
        Assert.Contains(arrayStory.Segment.Steps,
            step => step is StoryDsl.BranchStep);

		Assert.Equal(6, repository.GetMudRooms().Count(room => room.Id.StartsWith("zyty_guihe_", StringComparison.Ordinal)));
		Assert.True(repository.TryGetMudRoom("zyty_guihe_storyteller", out _));
		Assert.False(repository.TryGetMudRoom("zyty_guihe_north_bank", out _));
    }

	[Fact]
	[Trait("Scope", "HostRepo")]
    public void FormalTextMap_UsesCanonicalGuiheExplorationWithoutInventedResolutionRoute()
	{
		var repository = new JsonContentLoader().LoadFromDirectory(
			Path.Combine(AppContext.BaseDirectory, "data"));

		Assert.DoesNotContain(repository.GetStorySegments(), segment => segment.Id == "zyty_guihe_break_ferry_lock");
		Assert.DoesNotContain(repository.GetBattleEncounters(), encounter => encounter.Id.StartsWith("zyty_guihe_", StringComparison.Ordinal));
		Assert.Equal("zyty_guihe_pier", repository.GetMudRoom("zyty_guihe_mark").Exits.Single().TargetRoomId);
		Assert.Contains(repository.GetMudRoom("zyty_guihe_storyteller").Interactables,
			action => action.Id == "hear_longming_rumor");
	}

	[Fact]
	[Trait("Scope", "HostRepo")]
	public void ZhaoyeFirstFourChapters_HaveStableEntrancesAndFormalBattleWritebacks()
	{
		var repository = new JsonContentLoader().LoadFromDirectory(
			Path.Combine(AppContext.BaseDirectory, "data"));

		foreach (var segmentId in new[]
		{
			"zyty.c01.cold_open",
			"zyty.c02.mountain_gate",
			"zyty.c03.stop_cloud",
			"zyty.c04.south_sea",
			"zyty.c04.tide_recovery",
		})
		{
			Assert.True(repository.TryGetStorySegment(segmentId, out _));
		}

		foreach (var encounterId in new[]
		{
			"zyty.c01.encounter.xuanhai_snow_road",
			"zyty.c01.encounter.river_lamp_array",
			"zyty.c01.encounter.yan_guhong_duel",
			"zyty.c01.encounter.han_wenqu_final",
			"zyty.c02.encounter.mountain_sword_array",
			"zyty.c02.encounter.ancestor_trials",
			"zyty.c02.encounter.discipline_puppet",
			"zyty.c03.encounter.stop_cloud_warehouse",
			"zyty.c03.encounter.stop_cloud_infirmary",
			"zyty.c03.encounter.stop_cloud_lamp_platform",
			"zyty.c03.encounter.stop_cloud_rooftop",
			"zyty.c04.encounter.south_sea_flagship",
			"zyty.c04.encounter.wreck_tide_recovery",
			"zyty.c04.encounter.sea_league_duel",
			"zyty.c04.encounter.tide_prison_assault",
		})
		{
			var encounter = repository.GetBattleEncounter(encounterId);
			Assert.Equal(encounterId, encounter.BattleId);
			Assert.Equal(3, encounter.ResultProjections.Count);
			Assert.Equal(BattleGridTopologyIds.HexPointy, repository.GetBattle(encounter.BattleId).Field.Topology);
			if (encounterId.StartsWith("zyty.c04.", StringComparison.Ordinal))
			{
				var battle = repository.GetBattle(encounter.BattleId);
				Assert.Equal("nanhai_chaodeng", battle.MapId);
				Assert.Equal(11, battle.Field.Width);
				Assert.Equal(4, battle.Field.Height);
			}
		}

		foreach (var characterId in new[]
		{
			"柳惊涛",
			"议盟旗舰统领",
			"议盟潮阵水手",
			"海盗王庭回潮守卫",
			"旧海盟决斗手",
			"潮牢守卫",
		})
		{
			Assert.True(repository.TryGetCharacter(characterId, out _));
		}

		Assert.Equal("头像.柳惊涛", repository.GetCharacter("柳惊涛").Portrait);
		Assert.Equal("generated/api_zhaoye/portraits/liu_jingtao.png", repository.GetResource("头像.柳惊涛").Value);
		Assert.Equal("generated/api_zhaoye/scenes/scene_nanhai_chaodeng.png", repository.GetResource("UI.照夜南海潮灯背景").Value);
		Assert.Equal("generated/api_zhaoye/items/second_lamp_box.png", repository.GetResource("物品.第二灯灯匣").Value);

		var flagshipBattle = Assert.IsType<StoryDsl.InteractionStep>(
			Assert.Single(repository.GetStorySegment("zyty.c04.flagship_battle").Segment.Steps));
		Assert.Equal("zyty.c04.flagship_resolution",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(flagshipBattle.Outcomes["win"])).Target);
		Assert.Equal("zyty.c04.flagship_failure",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(flagshipBattle.Outcomes["lose"])).Target);
		Assert.Equal("zyty.c04.flagship_failure",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(flagshipBattle.Outcomes["timeout"])).Target);

		var fleetMeeting = repository.GetStorySegment("zyty.c04.fleet_meeting").Segment;
		Assert.DoesNotContain(fleetMeeting.Steps,
			step => step is StoryDsl.CommandStep command && command.Name == "join");
		var oldRiverRecord = repository.GetStorySegment("zyty.c04.old_river_record").Segment;
		Assert.Contains(oldRiverRecord.Steps,
			step => step is StoryDsl.CommandStep command && command.Name == "join");
	}

	[Fact]
	[Trait("Scope", "HostRepo")]
	public void ZhaoyeChapterFive_HasStableEntranceAndFormalWritebacks()
	{
		var repository = new JsonContentLoader().LoadFromDirectory(
			Path.Combine(AppContext.BaseDirectory, "data"));

		Assert.True(repository.TryGetStorySegment("zyty.c05.red_silk", out _));

		foreach (var encounterId in new[]
		{
			"zyty.c05.encounter.taixu_siege",
			"zyty.c05.encounter.magic_platform_duel",
			"zyty.c05.encounter.lamp_retrieval",
		})
		{
			var encounter = repository.GetBattleEncounter(encounterId);
			Assert.Equal(encounterId, encounter.BattleId);
			Assert.Equal(3, encounter.ResultProjections.Count);
			var battle = repository.GetBattle(encounter.BattleId);
			Assert.Equal(BattleGridTopologyIds.HexPointy, battle.Field.Topology);
			Assert.Equal("beiming_moyuan", battle.MapId);
			Assert.Equal(11, battle.Field.Width);
			Assert.Equal(4, battle.Field.Height);
		}

		foreach (var characterId in new[]
		{
			"宁红绡",
			"萧沉璧",
			"太虚魔台守",
			"太虚问鼎长老",
		})
		{
			Assert.True(repository.TryGetCharacter(characterId, out _));
		}

		Assert.Equal("头像.宁红绡", repository.GetCharacter("宁红绡").Portrait);
		Assert.Equal("generated/api_zhaoye/portraits/ning_hongxiao.png", repository.GetResource("头像.宁红绡").Value);
		Assert.Equal("generated/api_zhaoye/scenes/scene_beiming_moyuan.png", repository.GetResource("UI.照夜北冥魔台背景").Value);

		var duelBattle = Assert.IsType<StoryDsl.InteractionStep>(
			Assert.Single(repository.GetStorySegment("zyty.c05.platform_duel").Segment.Steps, step => step is StoryDsl.InteractionStep));
		Assert.Equal("zyty.c05.duel_won",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(duelBattle.Outcomes["win"])).Target);
		Assert.Equal("zyty.c05.duel_lost",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(duelBattle.Outcomes["lose"])).Target);
		Assert.Equal("zyty.c05.duel_interrupted",
			Assert.IsType<StoryDsl.JumpStep>(Assert.Single(duelBattle.Outcomes["timeout"])).Target);
	}

    [Fact]
    public void WorldEventJsonLoader_LoadsStructuredWorldEvents()
    {
        var definitions = WorldEventJsonLoader.LoadFromJson(
            """
            {
              "format": "world_events.v1",
              "version": 1,
              "events": [
                {
                  "id": "life_10003",
                  "sourceId": "10003",
                  "name": "You became ill.",
                  "description": "You became ill.",
                  "postDescription": "Medicine was expensive.",
                  "trigger": "on_travel",
                  "category": "life",
                  "effects": {
                    "lifeAttributes": {
                      "MNY": -1,
                      "SPR": -1
                    }
                  }
                }
              ]
            }
            """);

        var definition = Assert.Single(definitions);
        Assert.Equal("life_10003", definition.Id);
        Assert.Equal("life", definition.Category);
        Assert.Equal("10003", definition.SourceId);
        Assert.Equal(EventTrigger.OnTravel, definition.Trigger);
        Assert.Equal("Medicine was expensive.", definition.PostDescription);
        Assert.Equal(-1, definition.Effects!.LifeAttributeChanges!["MNY"]);
        Assert.Equal(-1, definition.Effects.LifeAttributeChanges!["SPR"]);
    }

    [Fact]
    public void WorldEventJsonLoader_LoadsTypedConditionsBranchesAndEffects()
    {
        var definitions = WorldEventJsonLoader.LoadFromJson(
            """
            {
              "format": "world_events.v1",
              "version": 1,
              "source": "test",
              "events": [
                {
                  "id": "life_10000",
                  "sourceId": "10000",
                  "name": "You died.",
                  "description": "You died.",
                  "trigger": "on_travel",
                  "weight": 0,
                  "once": true
                },
                {
                  "id": "life_10003",
                  "sourceId": "10003",
                  "name": "You became ill.",
                  "description": "You became ill.",
                  "postDescription": "Medicine was expensive.",
                  "trigger": "on_travel",
                  "weight": 80,
                  "category": "life_origin",
                  "include": {
                    "type": "event_seen_any",
                    "eventIds": [ "life_10009" ]
                  },
                  "exclude": {
                    "type": "trait_any",
                    "traitIds": [ "1001" ]
                  },
                  "branches": [
                    {
                      "when": {
                        "type": "all",
                        "conditions": [
                          {
                            "type": "life_attribute",
                            "attributeId": "STR",
                            "op": "<",
                            "value": 2
                          },
                          {
                            "type": "life_attribute",
                            "attributeId": "MNY",
                            "op": "<",
                            "value": 3
                          }
                        ]
                      },
                      "targetEventId": "life_10000"
                    }
                  ],
                  "effects": {
                    "lifeAttributes": {
                      "MNY": -1,
                      "SPR": -1
                    },
                    "resources": {
                      "silver": -1
                    },
                    "setFlag": "illness_seen",
                    "setFlagValue": true
                  }
                }
              ]
            }
            """);

        Assert.Equal(2, definitions.Count);
        var definition = definitions.Single(e => e.Id == "life_10003");
        Assert.Equal("10003", definition.SourceId);
        Assert.Equal(EventTrigger.OnTravel, definition.Trigger);
        Assert.Equal("life_origin", definition.Category);
        Assert.Equal("Medicine was expensive.", definition.PostDescription);
        Assert.Equal(-1, definition.Effects!.LifeAttributeChanges!["MNY"]);
        Assert.Equal(-1, definition.Effects.LifeAttributeChanges!["SPR"]);
        Assert.Equal(-1, definition.Effects.ResourceChanges!["silver"]);
        Assert.Equal("illness_seen", definition.Effects.SetFlag);
        Assert.True(definition.Effects.SetFlagValue);

        var include = Assert.IsType<EventSeenAnyCondition>(definition.IncludeCondition);
        Assert.Equal(["life_10009"], include.EventIds);
        var exclude = Assert.IsType<EventTraitAnyCondition>(definition.ExcludeCondition);
        Assert.Equal(["1001"], exclude.TraitIds);
        var branch = Assert.Single(definition.Branches!);
        Assert.Equal("life_10000", branch.TargetEventId);
        var branchCondition = Assert.IsType<EventConditionAll>(branch.Condition);
        Assert.Equal(2, branchCondition.Conditions.Count);
    }

    [Fact]
    public void WorldEventJsonLoader_RejectsMissingBranchTarget()
    {
        var error = Assert.Throws<ContentLoadException>(() =>
            WorldEventJsonLoader.LoadFromJson(
                """
                {
                  "format": "world_events.v1",
                  "version": 1,
                  "events": [
                    {
                      "id": "life_10003",
                      "name": "You became ill.",
                      "description": "You became ill.",
                      "trigger": "on_travel",
                      "branches": [
                        {
                          "when": {
                            "type": "life_attribute",
                            "attributeId": "STR",
                            "op": "<",
                            "value": 2
                          },
                          "targetEventId": "life_missing"
                        }
                      ]
                    }
                  ]
                }
                """));

        Assert.Contains("references missing event 'life_missing'", error.Message);
    }

    [Fact]
    public void WorldEventJsonLoader_RejectsEmptyNestedConditions()
    {
        var error = Assert.Throws<ContentLoadException>(() =>
            WorldEventJsonLoader.LoadFromJson(
                """
                {
                  "format": "world_events.v1",
                  "version": 1,
                  "events": [
                    {
                      "id": "life_10003",
                      "name": "You became ill.",
                      "description": "You became ill.",
                      "trigger": "on_travel",
                      "include": {
                        "type": "all",
                        "conditions": []
                      }
                    }
                  ]
                }
                """));

        Assert.Contains("must declare at least one nested condition", error.Message);
    }

    [Fact]
    public void EventEngineService_UsesStructuredConditionsAndBranches()
    {
        var worldEvents = WorldEventJsonLoader.LoadFromJson(
            """
            {
              "format": "world_events.v1",
              "version": 1,
              "events": [
                {
                  "id": "life_10000",
                  "name": "You died.",
                  "description": "You died.",
                  "trigger": "on_travel",
                  "weight": 0,
                  "once": true
                },
                {
                  "id": "life_10003",
                  "name": "You became ill.",
                  "description": "You became ill.",
                  "trigger": "on_travel",
                  "include": {
                    "type": "event_seen_any",
                    "eventIds": [ "life_10009" ]
                  },
                  "exclude": {
                    "type": "trait_any",
                    "traitIds": [ "1001" ]
                  },
                  "branches": [
                    {
                      "when": {
                        "type": "all",
                        "conditions": [
                          {
                            "type": "life_attribute",
                            "attributeId": "STR",
                            "op": "<",
                            "value": 2
                          },
                          {
                            "type": "life_attribute",
                            "attributeId": "MNY",
                            "op": "<",
                            "value": 3
                          }
                        ]
                      },
                      "targetEventId": "life_10000"
                    }
                  ],
                  "effects": {
                    "lifeAttributes": {
                      "MNY": -1,
                      "STR": -1
                    }
                  }
                }
              ]
            }
            """);
        var session = CreateWorldEventSession(worldEvents);

        Assert.Null(session.EventEngineService.TryTrigger(EventTrigger.OnTravel));

        session.State.LifeOrigin.AddHistoryEvent("life_10009");
        session.State.LifeOrigin.SetAttribute("STR", 2);
        session.State.LifeOrigin.SetAttribute("MNY", 2);

        var triggered = session.EventEngineService.TryTrigger(EventTrigger.OnTravel);

        Assert.Equal("life_10003", triggered?.Id);
        Assert.True(session.EventEngineService.HasTriggered("life_10003"));
        Assert.True(session.EventEngineService.HasTriggered("life_10000"));
    }

    [Fact]
    public void EventEngineService_ExcludesEventsByStructuredTraitCondition()
    {
        var worldEvents = WorldEventJsonLoader.LoadFromJson(
            """
            {
              "format": "world_events.v1",
              "version": 1,
              "events": [
                {
                  "id": "life_10003",
                  "name": "You became ill.",
                  "description": "You became ill.",
                  "trigger": "on_travel",
                  "include": {
                    "type": "event_seen_any",
                    "eventIds": [ "life_10009" ]
                  },
                  "exclude": {
                    "type": "trait_any",
                    "traitIds": [ "1001" ]
                  }
                }
              ]
            }
            """);
        var session = CreateWorldEventSession(worldEvents);

        session.State.LifeOrigin.AddHistoryEvent("life_10009");
        session.State.LifeOrigin.AddTrait("1001");

        Assert.Null(session.EventEngineService.TryTrigger(EventTrigger.OnTravel));
    }

    private static GameSession CreateWorldEventSession(IReadOnlyList<EventDefinition> worldEvents) =>
        new(
            new GameState(),
            TestContentFactory.CreateRepository(
                worldEvents: worldEvents,
                worldviewRepository: new InMemoryWorldviewRepository
                {
                    ActiveWorldviewId = "xianwu",
                    Worldviews = new Dictionary<string, WorldviewDefinition>(StringComparer.Ordinal)
                    {
                        ["xianwu"] = new()
                        {
                            Id = "xianwu",
                            Name = "Xianwu",
                            Genre = "xianwu",
                            Features = [WorldviewFeatureIds.WorldEvents],
                        },
                    },
                }));

    private static void AssertCharacterLoadout(
        CharacterDefinition character,
        IReadOnlyList<string> talents,
        IReadOnlyList<string> specialSkills,
        IReadOnlyList<string> internalSkills,
        IReadOnlyList<string> equipment,
        IReadOnlyList<string> externalSkills)
    {
        Assert.Equal(talents, character.TalentIds);
        Assert.Equal(specialSkills, character.SpecialSkillIds ?? []);
        Assert.Equal(internalSkills, character.InternalSkills.Select(skill => skill.Id));
        Assert.Equal(equipment, character.EquipmentIds);
        Assert.Equal(externalSkills, character.ExternalSkills.Select(skill => skill.Id));
    }

    private static IEnumerable<string> GetVisibleLoadoutText(
        IContentRepository repository,
        CharacterDefinition character)
    {
        yield return character.Name;

        foreach (var talentId in character.TalentIds)
        {
            var talent = repository.GetTalent(talentId);
            yield return talent.Id;
            yield return talent.Name;
            yield return talent.Description;
        }

        foreach (var skill in character.SpecialSkillIds ?? [])
        {
            var definition = repository.GetSpecialSkill(skill);
            yield return definition.Id;
            yield return definition.Name;
            yield return definition.Description;
        }

        foreach (var skill in character.InternalSkills)
        {
            var definition = repository.GetInternalSkill(skill.Id);
            yield return definition.Id;
            yield return definition.Name;
            yield return definition.Description;
        }

        foreach (var skill in character.ExternalSkills)
        {
            var definition = repository.GetExternalSkill(skill.Id);
            yield return definition.Id;
            yield return definition.Name;
            yield return definition.Description;
        }

        foreach (var equipmentId in character.EquipmentIds)
        {
            var definition = repository.GetEquipment(equipmentId);
            yield return definition.Id;
            yield return definition.Name;
            yield return definition.Description;
        }
    }

    private static IEnumerable<IReadOnlyList<string>> CollectCommandArguments(
        StoryDsl.StorySegment segment,
        string commandName) =>
        CollectCommandArguments(segment.Steps, commandName);

    private static IEnumerable<IReadOnlyList<string>> CollectCommandArguments(
        IReadOnlyList<StoryDsl.StoryStep> steps,
        string commandName)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case StoryDsl.CommandStep command when command.Name == commandName:
                    yield return command.Arguments.Select(FormatExprNode).ToArray();
                    break;
                case StoryDsl.ChoiceStep choice:
                    foreach (var args in choice.Options.SelectMany(option => CollectCommandArguments(option.Steps, commandName)))
                    {
                        yield return args;
                    }

                    break;
                case StoryDsl.InteractionStep battle:
                    foreach (var args in battle.Outcomes.Values.SelectMany(outcome => CollectCommandArguments(outcome, commandName)))
                    {
                        yield return args;
                    }

                    break;
                case StoryDsl.BranchStep branch:
                    foreach (var args in branch.Cases.SelectMany(branchCase => CollectCommandArguments(branchCase.Steps, commandName)))
                    {
                        yield return args;
                    }

                    if (branch.Fallback is not null)
                    {
                        foreach (var args in CollectCommandArguments(branch.Fallback, commandName))
                        {
                            yield return args;
                        }
                    }

                    break;
            }
        }
    }

    private static IEnumerable<string> CollectVisibleStoryText(StoryDsl.StorySegment segment) =>
        CollectVisibleStoryText(segment.Steps);

    private static IEnumerable<string> CollectVisibleStoryText(IReadOnlyList<StoryDsl.StoryStep> steps)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case StoryDsl.DialogueStep dialogue:
                    yield return dialogue.Speaker;
                    yield return dialogue.Text;
                    break;
                case StoryDsl.ChoiceStep choice:
                    yield return choice.Prompt.Speaker;
                    yield return choice.Prompt.Text;
                    foreach (var option in choice.Options)
                    {
                        yield return option.Text;
                        foreach (var text in CollectVisibleStoryText(option.Steps))
                        {
                            yield return text;
                        }
                    }

                    break;
                case StoryDsl.InteractionStep battle:
                    foreach (var text in battle.Outcomes.Values.SelectMany(CollectVisibleStoryText))
                    {
                        yield return text;
                    }

                    break;
                case StoryDsl.BranchStep branch:
                    foreach (var text in branch.Cases.SelectMany(branchCase => CollectVisibleStoryText(branchCase.Steps)))
                    {
                        yield return text;
                    }

                    if (branch.Fallback is not null)
                    {
                        foreach (var text in CollectVisibleStoryText(branch.Fallback))
                        {
                            yield return text;
                        }
                    }

                    break;
            }
        }
    }

    private static IEnumerable<string> CollectPredicateArguments(
        StoryDsl.StoryExpression expression,
        string predicateName)
    {
        switch (expression)
        {
            case StoryDsl.PredicateExpression predicate when predicate.Name == predicateName:
                foreach (var argument in predicate.Arguments)
                {
                    yield return FormatExprNode(argument);
                }

                break;
            case StoryDsl.UnaryExpression unary:
                foreach (var argument in CollectPredicateArguments(unary.Operand, predicateName))
                {
                    yield return argument;
                }

                break;
            case StoryDsl.BinaryExpression binary:
                foreach (var argument in CollectPredicateArguments(binary.Left, predicateName))
                {
                    yield return argument;
                }
                foreach (var argument in CollectPredicateArguments(binary.Right, predicateName))
                {
                    yield return argument;
                }

                break;
        }
    }

    private static string FormatExprNode(StoryDsl.StoryExpression expr) =>
        expr switch
        {
            StoryDsl.LiteralExpression literal => literal.Value.Kind switch
            {
                StoryDsl.StoryValueKind.String => literal.Value.Text ?? "",
                StoryDsl.StoryValueKind.Number => literal.Value.Number.ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture),
                StoryDsl.StoryValueKind.Boolean => literal.Value.Boolean.ToString(),
                _ => literal.Value.ToString() ?? "",
            },
            StoryDsl.VariableExpression variable => variable.Name,
            _ => expr.ToString() ?? "",
        };
}
