using Game.Application;
using Game.Content.Loading;
using Game.Core.Affix;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Quest;
using Game.Core.Story;

namespace Game.Tests;

public sealed class StoryServiceTests
{
    [Fact]
    public async Task RunAsync_ExecutesBuiltInStoryFlowAndUpdatesStoryState()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_intro",
                            [
                                new DialogueStep("narrator", "start"),
                                new CommandStep("set_flag", [new LiteralExprNode(ExprValue.FromString("opened"))]),
                                new CommandStep("log", [new LiteralExprNode(ExprValue.FromString("踏入江湖"))]),
                                new JumpStep("story_second"),
                            ]),
                        new Segment(
                            "story_second",
                            [
                                new BranchStep(
                                    [
                                        new BranchCase(
                                            new PredicateExprNode(
                                                "should_finish",
                                                [new LiteralExprNode(ExprValue.FromString("story_intro"))]),
                                            [
                                                new CommandStep(
                                                    "custom_cmd",
                                                    [new VariableExprNode("external_number")]),
                                                new CommandStep(
                                                    "item",
                                                    [
                                                        new LiteralExprNode(ExprValue.FromString("quest_token")),
                                                        new LiteralExprNode(ExprValue.FromNumber(2)),
                                                    ]),
                                            ]),
                                    ],
                                    null),
                                new BranchStep(
                                    [
                                        new BranchCase(
                                            new PredicateExprNode(
                                                "have_item",
                                                [
                                                    new LiteralExprNode(ExprValue.FromString("quest_token")),
                                                    new LiteralExprNode(ExprValue.FromNumber(2)),
                                                ]),
                                            [
                                                new CommandStep(
                                                    "get_money",
                                                    [new LiteralExprNode(ExprValue.FromNumber(50))]),
                                            ]),
                                    ],
                                    null),
                                new CommandStep("map", [new LiteralExprNode(ExprValue.FromString("town"))]),
                            ]),
                    ]),
            ],
            items:
            [
                new NormalItemDefinition
                {
                    Id = "quest_token",
                    Name = "quest_token",
                    Type = ItemType.QuestItem,
                },
            ],
            maps:
            [
                new MapDefinition
                {
                    Id = "town",
                    Name = "town",
                    Kind = MapKind.Small,
                },
            ]);

        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);
        var storyStateChanges = 0;
        using var subscription = session.Events.Subscribe<StoryStateChangedEvent>(_ => storyStateChanges++);

        var result = await session.StoryService.ExecuteWithResultAsync("story_intro");

        Assert.Equal(StoryDsl.StoryRunCompletion.Completed, result.Completion);
        Assert.Equal("story_second", result.FinalSegment);
        Assert.Single(host.Dialogues);
        Assert.Equal(2, host.CustomCommands.Count);
        Assert.Equal("custom_cmd", host.CustomCommands[0].Name);
        Assert.Equal(7d, host.CustomCommands[0].Args[0].AsNumber("custom_cmd"));
        Assert.Equal("map", host.CustomCommands[1].Name);
        Assert.Equal("town", host.CustomCommands[1].Args[0].AsString("map"));
        Assert.True(session.State.Story.IsStoryCompleted("story_intro"));
        Assert.True(session.State.Story.IsStoryCompleted("story_second"));
        Assert.Equal("story_second", session.State.Story.LastStoryId);
        Assert.Equal(3, storyStateChanges);
        Assert.True(session.State.Story.TryGetVariable("opened", out var opened));
        Assert.True(opened.AsBoolean("opened"));
        var journalEntry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("踏入江湖", journalEntry.Text);
        Assert.True(session.State.Inventory.ContainsStack(repository.GetItem("quest_token"), 2));
        Assert.Equal(50, session.State.Currency.Silver);
    }

    [Fact]
    public async Task ExecuteAsync_CommandResultJumpSwitchesToTargetSegment()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "start",
                            [
                                new CommandStep("jump_cmd", [new LiteralExprNode(ExprValue.FromString("target"))]),
                                new CommandStep("custom_cmd", [new LiteralExprNode(ExprValue.FromString("should_not_run"))]),
                            ]),
                        new Segment(
                            "target",
                            [
                                new CommandStep("custom_cmd", [new LiteralExprNode(ExprValue.FromString("landed"))]),
                            ]),
                    ]),
            ]);

        var host = new RecordingRuntimeHost();
        host.CommandJumps["jump_cmd"] = "target";
        var session = new GameSession(new GameState(), repository, host);

        var result = await session.StoryService.ExecuteWithResultAsync("start");

        Assert.Equal(StoryDsl.StoryRunCompletion.Completed, result.Completion);
        Assert.Equal("target", result.FinalSegment);
        Assert.Collection(
            host.CustomCommands,
            command => Assert.Equal("jump_cmd", command.Name),
            command =>
            {
                Assert.Equal("custom_cmd", command.Name);
                Assert.Equal("landed", command.Args[0].AsString("custom_cmd"));
            });
        Assert.True(session.State.Story.IsStoryCompleted("start"));
        Assert.True(session.State.Story.IsStoryCompleted("target"));
    }

    [Fact]
    public async Task RunAsync_QuestCommandsDriveQuestService()
    {
        var quest = new QuestDefinition(
            "quest_linjie",
            "临界试炼",
            "整理临界残页。",
            QuestType.Main,
            1,
            [
                new QuestObjectiveDefinition(
                    "collect_fragment",
                    ObjectiveType.Collect,
                    "临界残页",
                    1,
                    "获得临界残页"),
            ],
            new QuestRewardDefinition(
                Experience: 0,
                Gold: 80,
                Items: []));
        var repository = TestContentFactory.CreateRepository(
            quests: [quest],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "quest_story",
                            [
                                new CommandStep(
                                    "quest_accept",
                                    [
                                        new LiteralExprNode(ExprValue.FromString(quest.Id)),
                                        new LiteralExprNode(ExprValue.FromString("npc_zhuo_hai")),
                                    ]),
                                new CommandStep(
                                    "quest_advance",
                                    [
                                        new LiteralExprNode(ExprValue.FromString(quest.Id)),
                                        new LiteralExprNode(ExprValue.FromString("collect_fragment")),
                                        new LiteralExprNode(ExprValue.FromNumber(1)),
                                    ]),
                                new CommandStep(
                                    "quest_complete",
                                    [new LiteralExprNode(ExprValue.FromString(quest.Id))]),
                            ]),
                    ]),
            ]);
        var session = new GameSession(new GameState(), repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("quest_story");

        Assert.Contains(quest.Id, session.State.Quests.CompletedQuestIds);
        Assert.False(session.State.Quests.ActiveQuests.ContainsKey(quest.Id));
        Assert.Equal(80, session.State.Currency.Silver);
    }

    [Fact]
    public async Task RunAsync_CompleteBeatAppliesDataDrivenQuestAndJournalOnce()
    {
        var rewardItem = new NormalItemDefinition
        {
            Id = "beat_reward",
            Name = "Beat Reward",
            Type = ItemType.QuestItem,
        };
        var quest = new QuestDefinition(
            "quest_beat",
            "Beat Quest",
            "Complete the beat.",
            QuestType.Main,
            1,
            [
                new QuestObjectiveDefinition(
                    "finish",
                    ObjectiveType.TriggerEvent,
                    "beat_story",
                    1,
                    "Finish beat"),
            ],
            new QuestRewardDefinition(
                Experience: 0,
                Gold: 80,
                Items: [new QuestRewardItemDefinition(rewardItem.Id, 1)]));
        var beat = new StoryBeatDefinition
        {
            Id = "beat_story",
            Name = "Beat Story",
            SegmentId = "beat_segment",
            Quest = new StoryBeatQuestDefinition
            {
                QuestId = quest.Id,
                GiverNpcId = "npc_beat",
                Advances =
                [
                    new StoryBeatQuestAdvanceDefinition
                    {
                        ObjectiveId = "finish",
                        Amount = 1,
                    },
                ],
            },
            SetFlags = ["beat_fixed_flag"],
            Log = "Beat completed.",
            Suggest = "Beat suggestion.",
        };
        var repository = TestContentFactory.CreateRepository(
            quests: [quest],
            items: [rewardItem],
            storyBeats: [beat],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            beat.SegmentId,
                            [
                                new CommandStep(
                                    "complete_beat",
                                    [new LiteralExprNode(ExprValue.FromString(beat.Id))]),
                            ]),
                    ]),
            ]);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync(beat.SegmentId);
        await session.StoryService.ExecuteAsync(beat.SegmentId);

        Assert.Contains(quest.Id, session.State.Quests.CompletedQuestIds);
        Assert.Equal(80, session.State.Currency.Silver);
        Assert.True(session.State.Inventory.ContainsStack(repository.GetItem(rewardItem.Id), 1));
        Assert.True(session.State.Story.TryGetVariable("beat_fixed_flag", out var fixedFlag));
        Assert.True(fixedFlag.AsBoolean("beat_fixed_flag"));
        Assert.True(session.State.Story.TryGetVariable(StoryBeatStateKeys.CompletedFlag(beat.Id), out var beatFlag));
        Assert.True(beatFlag.AsBoolean("beat completion"));
        var journalEntry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("Beat completed.", journalEntry.Text);
        var suggestion = Assert.Single(host.CustomCommands.Where(command => command.Name == "suggest"));
        Assert.Equal("Beat suggestion.", suggestion.Args[0].AsString("suggest"));
    }

    [Fact]
    public async Task ExecuteAsync_ExecutesBuiltInStoryFlowAndUpdatesStoryState()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_intro",
                            [
                                new DialogueStep("narrator", "start"),
                                new CommandStep("set_flag", [new LiteralExprNode(ExprValue.FromString("opened"))]),
                                new CommandStep("log", [new LiteralExprNode(ExprValue.FromString("踏入江湖"))]),
                                new JumpStep("story_second"),
                            ]),
                        new Segment(
                            "story_second",
                            [
                                new BranchStep(
                                    [
                                        new BranchCase(
                                            new PredicateExprNode(
                                                "should_finish",
                                                [new LiteralExprNode(ExprValue.FromString("story_intro"))]),
                                            [
                                                new CommandStep(
                                                    "custom_cmd",
                                                    [new VariableExprNode("external_number")]),
                                                new CommandStep(
                                                    "item",
                                                    [
                                                        new LiteralExprNode(ExprValue.FromString("quest_token")),
                                                        new LiteralExprNode(ExprValue.FromNumber(2)),
                                                    ]),
                                            ]),
                                    ],
                                    null),
                                new BranchStep(
                                    [
                                        new BranchCase(
                                            new PredicateExprNode(
                                                "have_item",
                                                [
                                                    new LiteralExprNode(ExprValue.FromString("quest_token")),
                                                    new LiteralExprNode(ExprValue.FromNumber(2)),
                                                ]),
                                            [
                                                new CommandStep(
                                                    "get_money",
                                                    [new LiteralExprNode(ExprValue.FromNumber(50))]),
                                            ]),
                                    ],
                                    null),
                                new CommandStep("map", [new LiteralExprNode(ExprValue.FromString("town"))]),
                            ]),
                    ]),
            ],
            items:
            [
                new NormalItemDefinition
                {
                    Id = "quest_token",
                    Name = "quest_token",
                    Type = ItemType.QuestItem,
                },
            ],
            maps:
            [
                new MapDefinition
                {
                    Id = "town",
                    Name = "town",
                    Kind = MapKind.Small,
                },
            ]);

        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("story_intro");

        Assert.Single(host.Dialogues);
        Assert.Equal(2, host.CustomCommands.Count);
        Assert.Equal("custom_cmd", host.CustomCommands[0].Name);
        Assert.Equal(7d, host.CustomCommands[0].Args[0].AsNumber("custom_cmd"));
        Assert.Equal("map", host.CustomCommands[1].Name);
        Assert.Equal("town", host.CustomCommands[1].Args[0].AsString("map"));
        Assert.True(session.State.Story.IsStoryCompleted("story_intro"));
        Assert.True(session.State.Story.IsStoryCompleted("story_second"));
        Assert.Equal("story_second", session.State.Story.LastStoryId);
        Assert.True(session.State.Story.TryGetVariable("opened", out var opened));
        Assert.True(opened.AsBoolean("opened"));
        var journalEntry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("踏入江湖", journalEntry.Text);
        Assert.True(session.State.Inventory.ContainsStack(repository.GetItem("quest_token"), 2));
        Assert.Equal(50, session.State.Currency.Silver);
    }

    [Fact]
    public async Task ExecuteAsync_ResolvesCurrencyProjectionVariablesFromGameState()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "currency_projection",
                            [
                                new CommandStep(
                                    "custom_cmd",
                                    [
                                        new VariableExprNode("money"),
                                        new VariableExprNode("silver"),
                                        new VariableExprNode("gold"),
                                        new VariableExprNode("yuanbao"),
                                    ]),
                            ]),
                    ]),
            ]);
        var state = new GameState();
        state.Currency.AddSilver(120);
        state.Currency.AddGold(3);
        state.Story.SetVariable("money", ExprValue.FromNumber(999));
        var host = new RecordingRuntimeHost();
        var session = new GameSession(state, repository, host);

        await session.StoryService.ExecuteAsync("currency_projection");

        var command = Assert.Single(host.CustomCommands);
        Assert.Equal("custom_cmd", command.Name);
        Assert.Equal(120, command.Args[0].AsNumber("money"));
        Assert.Equal(120, command.Args[1].AsNumber("silver"));
        Assert.Equal(3, command.Args[2].AsNumber("gold"));
        Assert.Equal(3, command.Args[3].AsNumber("yuanbao"));
    }

    [Fact]
    public async Task ExecuteAsync_SetTimeKeyRegistersExpiringStoryTarget()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "start_timer",
                            [
                                new CommandStep(
                                    "set_time_key",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("rescue")),
                                        new LiteralExprNode(ExprValue.FromNumber(3)),
                                        new LiteralExprNode(ExprValue.FromString("rescue_timeout")),
                                    ]),
                            ]),
                        new Segment(
                            "rescue_timeout",
                            [
                                new CommandStep("custom_cmd", [new LiteralExprNode(ExprValue.FromString("timeout"))]),
                            ]),
                    ]),
            ]);
        var session = new GameSession(new GameState(), repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("start_timer");

        var timeKey = Assert.Single(session.State.Story.TimeKeys.Values);
        Assert.Equal("rescue", timeKey.Key);
        Assert.Equal(3, timeKey.LimitDays);
        Assert.Equal("rescue_timeout", timeKey.TargetStoryId);
        Assert.Equal(1, timeKey.StartedAt.Year);
        Assert.Equal(1, timeKey.StartedAt.Month);
        Assert.Equal(1, timeKey.StartedAt.Day);
        Assert.Equal(TimeSlot.Chen, timeKey.StartedAt.TimeSlot);
        Assert.Equal(4, timeKey.DeadlineAt.Day);

        session.State.Clock.AdvanceDays(3);
        Assert.Empty(session.StoryTimeKeyExpirationService.CheckExpired());

        session.State.Clock.AdvanceTimeSlots(1);
        var expired = Assert.Single(session.StoryTimeKeyExpirationService.CheckExpired());
        Assert.Equal("rescue", expired.Key);
        Assert.Equal("rescue_timeout", expired.TargetStoryId);
        Assert.True(session.State.Story.HasTimeKey("rescue"));
        Assert.Equal(expired, Assert.Single(session.StoryTimeKeyExpirationService.CheckExpired()));

        Assert.True(session.StoryTimeKeyExpirationService.Acknowledge(expired));
        Assert.Empty(session.State.Story.TimeKeys);
        Assert.False(session.StoryTimeKeyExpirationService.Acknowledge(expired));
    }

    [Fact]
    public async Task ExecuteAsync_SetTimeKeyWithoutStoryOnlyClearsExpiredKey()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "start_timer",
                            [
                                new CommandStep(
                                    "set_time_key",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("cooldown")),
                                        new LiteralExprNode(ExprValue.FromNumber(1)),
                                    ]),
                            ]),
                    ]),
            ]);
        var session = new GameSession(new GameState(), repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("start_timer");

        var timeKey = Assert.Single(session.State.Story.TimeKeys.Values);
        Assert.Equal("cooldown", timeKey.Key);
        Assert.Equal(1, timeKey.LimitDays);
        Assert.Empty(timeKey.TargetStoryId);

        session.State.Clock.AdvanceDays(1);
        Assert.Empty(session.StoryTimeKeyExpirationService.CheckExpired());
        Assert.True(session.State.Story.HasTimeKey("cooldown"));

        session.State.Clock.AdvanceTimeSlots(1);
        Assert.Empty(session.StoryTimeKeyExpirationService.CheckExpired());
        Assert.False(session.State.Story.HasTimeKey("cooldown"));
    }

    [Fact]
    public void Expiration_AcknowledgeDoesNotRemoveReplacementTimeKey()
    {
        var session = new GameSession(
            new GameState(),
            TestContentFactory.CreateRepository(),
            new RecordingRuntimeHost());
        session.State.Story.SetTimeKey("rescue", session.State.Clock, 1, "timeout_old");
        session.State.Clock.AdvanceDays(1);
        session.State.Clock.AdvanceTimeSlots(1);
        var expired = Assert.Single(session.StoryTimeKeyExpirationService.CheckExpired());

        var replacement = session.State.Story.SetTimeKey("rescue", session.State.Clock, 3, "timeout_new");

        Assert.False(session.StoryTimeKeyExpirationService.Acknowledge(expired));
        Assert.Same(replacement, session.State.Story.TimeKeys["rescue"]);
    }

    [Fact]
    public async Task ExecuteAsync_ClearTimeKeyCancelsExpiration()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "timer_flow",
                            [
                                new CommandStep(
                                    "set_time_key",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("rescue")),
                                        new LiteralExprNode(ExprValue.FromNumber(1)),
                                        new LiteralExprNode(ExprValue.FromString("rescue_timeout")),
                                    ]),
                                new CommandStep(
                                    "clear_time_key",
                                    [new LiteralExprNode(ExprValue.FromString("rescue"))]),
                            ]),
                        new Segment("rescue_timeout", []),
                    ]),
            ]);
        var session = new GameSession(new GameState(), repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("timer_flow");

        Assert.Empty(session.State.Story.TimeKeys);
        session.State.Clock.AdvanceDays(1);
        Assert.Empty(session.StoryTimeKeyExpirationService.CheckExpired());
    }

    [Fact]
    public async Task ExecuteAsync_AllowsJumpingToSegmentFromAnotherStoryScript()
    {
        var repository = TestContentFactory.CreateRepository(
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "start",
                            [
                                new JumpStep("external_segment"),
                            ]),
                    ]),
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "external_segment",
                            [
                                new CommandStep("custom_cmd", [new LiteralExprNode(ExprValue.FromString("ok"))]),
                            ]),
                    ]),
            ]);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("start");

        var command = Assert.Single(host.CustomCommands);
        Assert.Equal("custom_cmd", command.Name);
        Assert.Equal("ok", command.Args[0].AsString("custom_cmd"));
        Assert.True(session.State.Story.IsStoryCompleted("start"));
        Assert.True(session.State.Story.IsStoryCompleted("external_segment"));
    }

    [Fact]
    public async Task ExecuteAsync_LearnCommandSupportsSkillsTalentsAndSpecialSkills()
    {
        var externalSkill = TestContentFactory.CreateExternalSkill("starter_sword");
        var internalSkill = TestContentFactory.CreateInternalSkill("inner_breath");
        var talent = new TalentDefinition
        {
            Id = "iron_body",
            Name = "Iron Body",
            Affixes = [new StatModifierAffix(StatType.Gengu, ModifierValue.Add(3))],
        };
        var specialSkill = new SpecialSkillDefinition(
            "flash_step",
            "Flash Step",
            "",
            "",
            0,
            new SkillCostDefinition(),
            new SkillTargetingDefinition(),
            "",
            "",
            null,
            []);
        var characterDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var repository = TestContentFactory.CreateRepository(
            characters: [characterDefinition],
            externalSkills: [externalSkill],
            internalSkills: [internalSkill],
            talents: [talent],
            specialSkills: [specialSkill],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "learn_all",
                            [
                                new CommandStep(
                                    "learn",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("skill")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("starter_sword")),
                                        new LiteralExprNode(ExprValue.FromNumber(5)),
                                    ]),
                                new CommandStep(
                                    "learn",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("skill")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("inner_breath")),
                                        new LiteralExprNode(ExprValue.FromNumber(4)),
                                    ]),
                                new CommandStep(
                                    "learn",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("talent")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("iron_body")),
                                    ]),
                                new CommandStep(
                                    "learn",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("skill")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("flash_step")),
                                    ]),
                            ]),
                    ]),
            ]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", characterDefinition, state.EquipmentInstanceFactory);
        var party = new Party();
        party.AddMember(hero);
        state.SetParty(party);
        var session = new GameSession(state, repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("learn_all");

        Assert.Equal(5, hero.GetExternalSkillLevel("starter_sword"));
        Assert.Equal(4, hero.GetInternalSkillLevel("inner_breath"));
        Assert.True(hero.HasTalent("iron_body"));
        Assert.True(hero.HasEffectiveTalent("iron_body"));
        Assert.Equal(3, hero.GetStat(StatType.Gengu));
        Assert.Contains(hero.SpecialSkills, skill => skill.Definition.Id == "flash_step" && skill.IsActive);
    }

    [Fact]
    public async Task ExecuteAsync_UpgradeCommandSupportsStatsAndSkillLevels()
    {
        var externalAffix = new SkillAffixDefinition(
            new StatModifierAffix(StatType.Gengu, ModifierValue.Add(5)),
            MinimumLevel: 5);
        var externalSkill = TestContentFactory.CreateExternalSkill(
            "focus_strike",
            affixes: [externalAffix]);
        var internalAffix = new SkillAffixDefinition(
            new StatModifierAffix(StatType.Dingli, ModifierValue.Add(7)),
            MinimumLevel: 4);
        var internalSkill = TestContentFactory.CreateInternalSkill(
            "breath_control",
            affixes: [internalAffix]);
        var characterDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 20,
                [StatType.Gengu] = 10,
            },
            externalSkills: [new InitialExternalSkillEntryDefinition(externalSkill, Level: 3)]);
        var repository = TestContentFactory.CreateRepository(
            characters: [characterDefinition],
            externalSkills: [externalSkill],
            internalSkills: [internalSkill],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "upgrade_growth",
                            [
                                new CommandStep(
                                    "upgrade",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("maxhp")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromNumber(10)),
                                    ]),
                                new CommandStep(
                                    "upgrade",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("external")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("focus_strike")),
                                        new LiteralExprNode(ExprValue.FromNumber(2)),
                                    ]),
                                new CommandStep(
                                    "upgrade",
                                    [
                                        new LiteralExprNode(ExprValue.FromString("skill")),
                                        new LiteralExprNode(ExprValue.FromString("hero")),
                                        new LiteralExprNode(ExprValue.FromString("breath_control")),
                                        new LiteralExprNode(ExprValue.FromNumber(4)),
                                    ]),
                            ]),
                    ]),
            ]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", characterDefinition, state.EquipmentInstanceFactory);
        var party = new Party();
        party.AddMember(hero);
        state.SetParty(party);
        var session = new GameSession(state, repository, new RecordingRuntimeHost());

        await session.StoryService.ExecuteAsync("upgrade_growth");

        Assert.Equal(30, hero.GetBaseStat(StatType.MaxHp));
        Assert.Equal(5, hero.GetExternalSkillLevel("focus_strike"));
        Assert.Equal(4, hero.GetInternalSkillLevel("breath_control"));
        Assert.Equal(15, hero.GetStat(StatType.Gengu));
        Assert.Equal(7, hero.GetStat(StatType.Dingli));
    }

    [Fact]
    public async Task ExecuteAsync_SupportsLegacyWeaponStatAndYuanbaoPredicates()
    {
        var repository = TestContentFactory.CreateRepository(
            characters:
            [
                TestContentFactory.CreateCharacterDefinition("hero"),
            ],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "legacy_predicates",
                            [
                                CreatePredicateBranch(
                                    "have_yuanbao",
                                    [ExprValue.FromNumber(1)],
                                    "gold_enough",
                                    "gold_not_enough"),
                                CreatePredicateBranch(
                                    "have_yuanbao",
                                    [ExprValue.FromNumber(2)],
                                    "gold_two_enough",
                                    "gold_two_not_enough"),
                                CreatePredicateBranch(
                                    "jianfa_less_than",
                                    [ExprValue.FromString("hero"), ExprValue.FromNumber(80)],
                                    "jianfa_lt_80",
                                    "jianfa_gte_80"),
                                CreatePredicateBranch(
                                    "quanzhang_less_than",
                                    [ExprValue.FromString("hero"), ExprValue.FromNumber(80)],
                                    "quanzhang_lt_80",
                                    "quanzhang_gte_80"),
                                CreatePredicateBranch(
                                    "daofa_less_than",
                                    [ExprValue.FromString("hero"), ExprValue.FromNumber(80)],
                                    "daofa_lt_80",
                                    "daofa_gte_80"),
                                CreatePredicateBranch(
                                    "qimen_less_than",
                                    [ExprValue.FromString("hero"), ExprValue.FromNumber(80)],
                                    "qimen_lt_80",
                                    "qimen_gte_80"),
                            ]),
                    ]),
            ]);

        var state = new GameState();
        state.Currency.AddGold(1);
        var hero = TestContentFactory.CreateCharacterInstance("hero", repository.GetCharacter("hero"), state.EquipmentInstanceFactory);
        hero.AddBaseStat(StatType.Jianfa, 79);
        hero.AddBaseStat(StatType.Quanzhang, 80);
        hero.AddBaseStat(StatType.Daofa, 10);
        hero.AddBaseStat(StatType.Qimen, 81);
        var party = new Party();
        party.AddMember(hero);
        state.SetParty(party);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(state, repository, host);

        await session.StoryService.ExecuteAsync("legacy_predicates");

        Assert.Equal(
            [
                "custom_cmd:gold_enough",
                "custom_cmd:gold_two_not_enough",
                "custom_cmd:jianfa_lt_80",
                "custom_cmd:quanzhang_gte_80",
                "custom_cmd:daofa_lt_80",
                "custom_cmd:qimen_gte_80",
            ],
            host.CustomCommands.Select(command => $"{command.Name}:{command.Args[0].AsString(command.Name)}").ToArray());
    }

    [Fact]
    public async Task ExecuteAsync_InterpolatesMaleAndFemalePlaceholdersInDialogueAndChoice()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId);
        var femaleDefinition = TestContentFactory.CreateCharacterDefinition("女主");
        var repository = TestContentFactory.CreateRepository(
            characters:
            [
                heroDefinition,
                femaleDefinition,
            ],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "interpolation",
                            [
                                new DialogueStep("$FEMALE$", "$MALE$, hello."),
                                new ChoiceStep(
                                    new ChoicePrompt("narrator", "go with $FEMALE$?"),
                                    [
                                        new ChoiceOption("$MALE$, go.", []),
                                        new ChoiceOption("wait.", []),
                                    ]),
                            ]),
                    ]),
            ]);

        var state = new GameState();
        var party = new Party();
        var hero = TestContentFactory.CreateCharacterInstance(Party.HeroCharacterId, heroDefinition, state.EquipmentInstanceFactory);
        hero.Name = "HeroName";
        party.AddMember(hero);

        var female = TestContentFactory.CreateCharacterInstance("女主", femaleDefinition, state.EquipmentInstanceFactory);
        female.Name = "FemaleName";
        party.AddReserve(female);
        state.SetParty(party);

        var host = new RecordingRuntimeHost();
        var session = new GameSession(state, repository, host);

        await session.StoryService.ExecuteAsync("interpolation");

        var dialogue = Assert.Single(host.Dialogues);
        Assert.Equal("FemaleName", dialogue.Speaker);
        Assert.Equal("HeroName, hello.", dialogue.Text);

        var choice = Assert.Single(host.Choices);
        Assert.Equal("narrator", choice.PromptSpeaker);
        Assert.Equal("go with FemaleName?", choice.PromptText);
        Assert.Equal("HeroName, go.", choice.Options[0].Text);
        Assert.Equal("wait.", choice.Options[1].Text);
    }

    [Fact]
    public async Task ExecuteAsync_InterpolatesPlaceholdersFromCharacterDefinitionsWhenRosterDoesNotContainCharacters()
    {
        var repository = TestContentFactory.CreateRepository(
            characters:
            [
                TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId),
                TestContentFactory.CreateCharacterDefinition("女主"),
            ],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "interpolation_fallback",
                            [
                                new DialogueStep("narrator", "$MALE$ meets $FEMALE$."),
                            ]),
                    ]),
            ]);

        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("interpolation_fallback");

        var dialogue = Assert.Single(host.Dialogues);
        Assert.Equal("主角 meets 女主.", dialogue.Text);
    }

    [Fact]
    public async Task ExecuteAsync_StoryBattleResultProjectionDefaultsOff()
    {
        var battle = CreateBattle("battle_gate");
        var encounter = CreateProjectedEncounter(
            "encounter_gate",
            battle.Id,
            journalLog: "Gate cleared.",
            silver: 25,
            flag: "gate_cleared");
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_battle",
                            [
                                new BattleStep(
                                    encounter.Id,
                                    new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                                    {
                                        [BattleOutcome.Win] = [CreateCustomCommandStep("win")],
                                        [BattleOutcome.Lose] = [],
                                    }),
                            ]),
                    ]),
            ]);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("story_battle");

        var battleContext = Assert.Single(host.Battles);
        Assert.False(battleContext.ApplyResultProjection);
        Assert.Equal(0, session.State.Currency.Silver);
        Assert.Empty(session.State.Journal.Entries);
        Assert.False(session.State.Story.TryGetVariable("gate_cleared", out _));
        Assert.Empty(session.State.BattleHistory.Entries);
        Assert.Empty(host.ActionResults);
        var command = Assert.Single(host.CustomCommands);
        Assert.Equal("win", command.Args[0].AsString("custom_cmd"));
    }

    [Fact]
    public async Task ExecuteAsync_StoryBattleResultProjectionOptInAppliesEncounterProjection()
    {
        var battle = CreateBattle("battle_gate");
        var encounter = CreateProjectedEncounter(
            "encounter_gate",
            battle.Id,
            journalLog: "Gate cleared.",
            silver: 25,
            flag: "gate_cleared");
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_battle",
                            [
                                new BattleStep(
                                    encounter.Id,
                                    new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                                    {
                                        [BattleOutcome.Win] = [CreateCustomCommandStep("win")],
                                        [BattleOutcome.Lose] = [],
                                    },
                                    ApplyResultProjection: true),
                            ]),
                    ]),
            ]);
        var host = new RecordingRuntimeHost
        {
            NextBattleRunId = "story-battle-run-001",
        };
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("story_battle");

        var battleContext = Assert.Single(host.Battles);
        Assert.True(battleContext.ApplyResultProjection);
        Assert.Equal(25, session.State.Currency.Silver);
        var entry = Assert.Single(session.State.Journal.Entries);
        Assert.Equal("Gate cleared.", entry.Text);
        Assert.True(session.State.Story.TryGetVariable("gate_cleared", out var flag));
        Assert.True(flag.AsBoolean("gate_cleared"));
        var historyEntry = Assert.Single(session.State.BattleHistory.Entries);
        Assert.Equal(BattleHistoryEntryKinds.EncounterProjection, historyEntry.Kind);
        Assert.Equal(BattleHistorySources.Story, historyEntry.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Win, historyEntry.Outcome);
        Assert.Equal(encounter.Id, historyEntry.EncounterId);
        Assert.Equal("story-battle-run-001", historyEntry.RunId);
        Assert.True(historyEntry.Projection!.HasProjection);
        Assert.Equal(2, historyEntry.Projection.EffectCount);
        Assert.Empty(host.ActionResults);
        var command = Assert.Single(host.CustomCommands);
        Assert.Equal("win", command.Args[0].AsString("custom_cmd"));
    }

    [Fact]
    public async Task ExecuteAsync_StoryBattleResultProjectionOptInAppliesLoseProjection()
    {
        var battle = CreateBattle("battle_gate");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Lose,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = -30,
                            ClampSpendToAvailable = true,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = "gate_failed",
                        },
                    ],
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_battle",
                            [
                                new BattleStep(
                                    encounter.Id,
                                    new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                                    {
                                        [BattleOutcome.Win] = [],
                                        [BattleOutcome.Lose] = [CreateCustomCommandStep("lose")],
                                    },
                                    ApplyResultProjection: true),
                            ]),
                    ]),
            ]);
        var host = new RecordingRuntimeHost
        {
            NextBattleOutcome = BattleOutcome.Lose,
        };
        var state = new GameState();
        state.Currency.AddSilver(8);
        var session = new GameSession(state, repository, host);

        await session.StoryService.ExecuteAsync("story_battle");

        Assert.Equal(0, session.State.Currency.Silver);
        Assert.True(session.State.Story.TryGetVariable("gate_failed", out var flag));
        Assert.True(flag.AsBoolean("gate_failed"));
        var historyEntry = Assert.Single(session.State.BattleHistory.Entries);
        Assert.Equal(BattleHistorySources.Story, historyEntry.Source);
        Assert.Equal(BattleResultProjectionOutcomes.Lose, historyEntry.Outcome);
        Assert.Equal(encounter.Id, historyEntry.EncounterId);
        Assert.True(historyEntry.Projection!.HasProjection);
        Assert.Equal(2, historyEntry.Projection.EffectCount);
        var command = Assert.Single(host.CustomCommands);
        Assert.Equal("lose", command.Args[0].AsString("custom_cmd"));
    }

    [Fact]
    public async Task ExecuteAsync_StoryBattleResultProjectionForwardsFollowUpFlowToHost()
    {
        var battle = CreateBattle("battle_gate");
        var encounter = new BattleEncounterDefinition
        {
            Id = "encounter_gate",
            BattleId = battle.Id,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    Flow = new InteractionFlowDefinition
                    {
                        Type = InteractionFlowTypes.Story,
                        TargetId = "after_battle",
                    },
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            battles: [battle],
            battleEncounters: [encounter],
            storyScripts:
            [
                new StoryScript(
                    1,
                    [
                        new Segment(
                            "story_battle",
                            [
                                new BattleStep(
                                    encounter.Id,
                                    new Dictionary<BattleOutcome, IReadOnlyList<Step>>
                                    {
                                        [BattleOutcome.Win] = [],
                                        [BattleOutcome.Lose] = [],
                                    },
                                    ApplyResultProjection: true),
                            ]),
                        new Segment("after_battle", []),
                    ]),
            ]);
        var host = new RecordingRuntimeHost();
        var session = new GameSession(new GameState(), repository, host);

        await session.StoryService.ExecuteAsync("story_battle");

        var actionResult = Assert.Single(host.ActionResults);
        Assert.Equal(GameActionOutcome.StoryRequested, actionResult.Outcome);
        Assert.Equal("after_battle", actionResult.TargetId);
        Assert.NotNull(actionResult.FlowRequest);
        Assert.Equal(InteractionFlowKind.Story, actionResult.FlowRequest!.Kind);
    }

    private static BattleDefinition CreateBattle(string id) =>
        new()
        {
            Id = id,
            Name = id,
            MapId = "test_map",
            Participants = [],
            RandomParticipants = [],
        };

    private static BattleEncounterDefinition CreateProjectedEncounter(
        string id,
        string battleId,
        string journalLog,
        int silver,
        string flag) =>
        new()
        {
            Id = id,
            BattleId = battleId,
            ResultProjections =
            [
                new BattleResultProjectionDefinition
                {
                    Outcome = BattleResultProjectionOutcomes.Win,
                    JournalLog = journalLog,
                    Effects =
                    [
                        new BattleResultCurrencyEffectDefinition
                        {
                            Currency = BattleResultProjectionCurrencies.Silver,
                            Amount = silver,
                        },
                        new BattleResultSetStoryFlagEffectDefinition
                        {
                            Flag = flag,
                        },
                    ],
                },
            ],
        };

    private static BranchStep CreatePredicateBranch(
        string predicateName,
        IReadOnlyList<ExprValue> args,
        string whenTrue,
        string whenFalse)
    {
        return new BranchStep(
            [
                new BranchCase(
                    new PredicateExprNode(
                        predicateName,
                        args.Select(static arg => new LiteralExprNode(arg)).ToArray()),
                    [CreateCustomCommandStep(whenTrue)]),
            ],
            [CreateCustomCommandStep(whenFalse)]);
    }

    private static CommandStep CreateCustomCommandStep(string value) =>
        new(
            "custom_cmd",
            [new LiteralExprNode(ExprValue.FromString(value))]);

    private sealed class RecordingRuntimeHost : IRpgStoryHost, IStoryActionResultHost
    {
        public List<DialogueContext> Dialogues { get; } = [];
        public List<ChoiceContext> Choices { get; } = [];

        public List<(string Name, IReadOnlyList<ExprValue> Args)> CustomCommands { get; } = [];

        public Dictionary<string, string> CommandJumps { get; } = new(StringComparer.Ordinal);

        public List<BattleContext> Battles { get; } = [];

        public List<GameActionResult> ActionResults { get; } = [];

        public BattleOutcome NextBattleOutcome { get; set; } = BattleOutcome.Win;

        public string? NextBattleRunId { get; set; }

        public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken)
        {
            Dialogues.Add(dialogue);
            return ValueTask.CompletedTask;
        }

        public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            name switch
            {
                "external_number" => ValueTask.FromResult(ExprValue.FromNumber(7)),
                _ => ValueTask.FromException<ExprValue>(new InvalidOperationException($"Unknown variable '{name}'.")),
            };

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<bool>(new InvalidOperationException($"Unknown predicate '{name}'."));

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken)
        {
            CustomCommands.Add((name, args));
            return CommandJumps.TryGetValue(name, out var target)
                ? ValueTask.FromResult(StoryCommandResult.Jump(target))
                : ValueTask.FromResult(StoryCommandResult.None);
        }

        public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken)
        {
            Choices.Add(choice);
            return ValueTask.FromResult(0);
        }

        public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken)
        {
            Battles.Add(battle);
            return ValueTask.FromResult(new BattleResolution(NextBattleOutcome, NextBattleRunId));
        }

        public ValueTask HandleActionResultAsync(
            GameActionResult actionResult,
            CancellationToken cancellationToken)
        {
            ActionResults.Add(actionResult);
            return ValueTask.CompletedTask;
        }
    }
}

