using Game.Content.Loading;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Event;
using Game.Core.Model;
using Game.Core.Story;
using Game.Core.Worldview;
using GrantModelAffix = Game.Core.Affix.GrantModelAffix;
using GrantTalentAffix = Game.Core.Affix.GrantTalentAffix;

namespace Game.Tests;

public sealed class ContentLoadingTests
{
    private static string SampleContentDirectoryPath =>
        Path.Combine(AppContext.BaseDirectory, "SampleData", "sample-content");

    [Fact]
    public void JsonLoader_LoadsSamplePackage()
    {
        var loader = new JsonContentLoader();
        var repository = loader.LoadFromDirectory(SampleContentDirectoryPath);

        Assert.NotNull(repository.GetBattle("sample_battle"));
        Assert.NotNull(repository.GetBattleAiProfile("sample_cautious"));
        Assert.NotNull(repository.GetExternalSkill("fireball"));
        Assert.NotNull(repository.GetBuff("burning"));
        Assert.NotNull(repository.GetTalent("bloodlust"));
        Assert.NotNull(repository.GetLifeOriginTalent("sample_spirit_seed"));
        Assert.NotNull(repository.GetGameTip("sample_tip"));
        Assert.NotNull(repository.GetGrowTemplate("sample_growth"));
        var map = repository.GetMap("sample_map");
        Assert.NotNull(map);
        Assert.Equal(MapKind.Small, map.Kind);
        Assert.Equal(new MapPosition(1, 2), Assert.Single(map.Locations).Position);
        Assert.Equal("Sample Room", repository.GetMudRoom("sample_room").Name);
        Assert.Equal("sample_battle", repository.GetWorldNpcBattle("npc_guard").BattleId);
        Assert.Contains(repository.GetWorldNpcEncounterRules(), rule => rule.Id == "sample_world_npc");
        Assert.NotNull(repository.GetResource("sample_music"));
        Assert.NotNull(repository.GetSect("sample_sect"));
        Assert.NotNull(repository.GetShop("sample_shop"));
        Assert.Contains(repository.GetShops(), shop => shop.Id == "sample_shop");
        Assert.NotNull(repository.GetTower("sample_tower"));
        Assert.NotNull(repository.WorldviewRepository);
        Assert.Equal("sample", repository.WorldviewRepository.ActiveWorldviewId);
        var worldview = repository.WorldviewRepository.GetWorldview("sample");
        Assert.Contains(WorldviewFeatureIds.JyxCore, worldview.Features);
        Assert.Equal("world", worldview.WorldData.Directory);
        Assert.Equal("zones.json", worldview.WorldData.Zones);
        Assert.Equal("sample_coin", worldview.Terms["currency"]);
        Assert.Equal("sample_life", worldview.Settings["eventEffectProfile"]);
        var eventEffectProfile = repository.GetEventEffectProfile("sample_life");
        Assert.Contains(eventEffectProfile.Rules, rule => rule.Source == "MNY");
        var worldEvent = repository.GetWorldEvent("sample_event");
        Assert.Equal(EventTrigger.OnTravel, worldEvent.Trigger);
        Assert.Equal(-1, worldEvent.Effects!.LifeAttributeChanges!["MNY"]);
    }

    [Fact]
    public void JsonLoader_LoadsBattleFieldTopology()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "hex_battle",
                    "name": "Hex Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 7,
                      "height": 6,
                      "topology": "hex_pointy",
                      "movement": {
                        "defaultMoveCost": 2,
                        "enemyZoneOfControlExtraCost": 3
                      },
                      "blocked": [
                        { "x": 6, "y": 5 }
                      ],
                      "cells": [
                        {
                          "position": { "x": 1, "y": 1 },
                          "moveCost": 4,
                          "tags": [ "mud" ]
                        }
                      ],
                      "objects": [
                        {
                          "id": "gate",
                          "name": "Gate",
                          "position": { "x": 3, "y": 3 },
                          "blocksMovement": true,
                          "interactable": true,
                          "interactionRange": 1,
                          "tags": [ "switch" ],
                          "effects": [
                            {
                              "type": "add_hp",
                              "target": { "type": "self" },
                              "value": 10
                            }
                          ]
                        }
                      ],
                      "triggers": [
                        {
                          "id": "spring",
                          "name": "Spring",
                          "timing": "on_enter",
                          "position": { "x": 2, "y": 2 },
                          "radius": 1,
                          "team": 1,
                          "tags": [ "field" ],
                          "effects": [
                            {
                              "type": "add_rage",
                              "target": { "type": "self" },
                              "value": 1
                            }
                          ]
                        }
                      ]
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var field = repository.GetBattle("hex_battle").Field;
            Assert.Equal(7, field.Width);
            Assert.Equal(6, field.Height);
            Assert.Equal(BattleGridTopologyIds.HexPointy, field.Topology);
            Assert.Equal(new GridPosition(6, 5), Assert.Single(field.Blocked));
            Assert.Equal(2, field.Movement.DefaultMoveCost);
            Assert.Equal(3, field.Movement.EnemyZoneOfControlExtraCost);
            var cell = Assert.Single(field.Cells);
            Assert.Equal(new GridPosition(1, 1), cell.Position);
            Assert.Equal(4, cell.MoveCost);
            Assert.Equal(["mud"], cell.Tags);
            var battleObject = Assert.Single(field.Objects);
            Assert.Equal("gate", battleObject.Id);
            Assert.Equal("Gate", battleObject.Name);
            Assert.Equal(new GridPosition(3, 3), battleObject.Position);
            Assert.True(battleObject.BlocksMovement);
            Assert.True(battleObject.Interactable);
            Assert.Contains("switch", battleObject.Tags);
            var effect = Assert.IsType<AddHpBattleEffectDefinition>(Assert.Single(battleObject.Effects));
            Assert.Equal(10, effect.Value);
            var trigger = Assert.Single(field.Triggers);
            Assert.Equal("spring", trigger.Id);
            Assert.Equal("Spring", trigger.Name);
            Assert.Equal(BattleFieldTriggerTimings.OnEnter, trigger.Timing);
            Assert.Equal(new GridPosition(2, 2), trigger.Position);
            Assert.Equal(1, trigger.Radius);
            Assert.Equal(1, trigger.Team);
            Assert.Contains("field", trigger.Tags);
            var triggerEffect = Assert.IsType<AddRageBattleEffectDefinition>(Assert.Single(trigger.Effects));
            Assert.Equal(1, triggerEffect.Value);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "movement": { "defaultMoveCost": 0 },
          "blocked": []
        }
        """, "defaultMoveCost")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "movement": { "enemyZoneOfControlExtraCost": -1 },
          "blocked": []
        }
        """, "enemyZoneOfControlExtraCost")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "cells": [
            { "position": { "x": 1, "y": 1 }, "moveCost": 0 }
          ]
        }
        """, "moveCost")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "cells": [
            { "position": { "x": 5, "y": 1 }, "moveCost": 1 }
          ]
        }
        """, "exceeds battle grid")]
    public void JsonLoader_RejectsInvalidBattleFieldCellRules(string fieldJson, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_field_battle",
                    "name": "Bad Field Battle",
                    "mapId": "sample_map",
                    "field": {{fieldJson}},
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "objects": [
            { "id": "", "position": { "x": 1, "y": 1 } }
          ]
        }
        """, "empty id")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "objects": [
            { "id": "gate", "position": { "x": 5, "y": 1 } }
          ]
        }
        """, "exceeds battle grid")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "objects": [
            { "id": "gate", "position": { "x": 1, "y": 1 }, "interactionRange": -1 }
          ]
        }
        """, "interactionRange")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "blocked": [],
          "objects": [
            {
              "id": "trap",
              "position": { "x": 1, "y": 1 },
              "effects": [
                {
                  "type": "cancel_hit"
                }
              ]
            }
          ]
        }
        """, "hook-only effect")]
    public void JsonLoader_RejectsInvalidBattleFieldObjects(string fieldJson, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_object_battle",
                    "name": "Bad Object Battle",
                    "mapId": "sample_map",
                    "field": {{fieldJson}},
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_ResolvesBattleFieldObjectEffectReferences()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["buffs.json"] =
                """
                [
                  {
                    "id": "object_boost",
                    "name": "Object Boost",
                    "isDebuff": false,
                    "affixes": []
                  }
                ]
                """,
            ["battles.json"] =
                """
                [
                  {
                    "id": "object_effect_battle",
                    "name": "Object Effect Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 4,
                      "height": 4,
                      "objects": [
                        {
                          "id": "banner",
                          "position": { "x": 1, "y": 1 },
                          "interactable": true,
                          "effects": [
                            {
                              "type": "apply_buff",
                              "target": { "type": "self" },
                              "buffId": "object_boost",
                              "level": 1,
                              "duration": 2
                            }
                          ]
                        }
                      ]
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var effect = Assert.IsType<ApplyBuffBattleEffectDefinition>(
                Assert.Single(repository.GetBattle("object_effect_battle").Field.Objects.Single().Effects));
            Assert.Same(repository.GetBuff("object_boost"), effect.Buff);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_ResolvesBattleFieldTriggerEffectReferences()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["buffs.json"] =
                """
                [
                  {
                    "id": "trigger_boost",
                    "name": "Trigger Boost",
                    "isDebuff": false,
                    "affixes": []
                  }
                ]
                """,
            ["battles.json"] =
                """
                [
                  {
                    "id": "trigger_effect_battle",
                    "name": "Trigger Effect Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 4,
                      "height": 4,
                      "triggers": [
                        {
                          "id": "banner",
                          "timing": "action_start",
                          "effects": [
                            {
                              "type": "apply_buff",
                              "target": { "type": "self" },
                              "buffId": "trigger_boost",
                              "level": 1,
                              "duration": 2
                            }
                          ]
                        }
                      ]
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var effect = Assert.IsType<ApplyBuffBattleEffectDefinition>(
                Assert.Single(repository.GetBattle("trigger_effect_battle").Field.Triggers.Single().Effects));
            Assert.Same(repository.GetBuff("trigger_boost"), effect.Buff);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsBattleReactions()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "reaction_battle",
                    "name": "Reaction Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": [],
                    "reactions": [
                      {
                        "id": "counter",
                        "name": "Counter",
                        "timing": "after_damage_taken",
                        "priority": 10,
                        "chance": 100,
                        "maxTriggersPerBattle": 1,
                        "requiredTeam": 1,
                        "maxDistance": 1,
                        "effects": [
                          {
                            "type": "damage",
                            "target": { "type": "target" },
                            "value": 40
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var reaction = Assert.Single(repository.GetBattle("reaction_battle").Reactions);
            Assert.Equal("counter", reaction.Id);
            Assert.Equal("Counter", reaction.Name);
            Assert.Equal(BattleReactionTimings.AfterDamageTaken, reaction.Timing);
            Assert.Equal(10, reaction.Priority);
            Assert.Equal(1, reaction.RequiredTeam);
            var effect = Assert.IsType<DamageBattleEffectDefinition>(Assert.Single(reaction.Effects));
            Assert.Equal(40, effect.Value);
            Assert.IsType<TargetBattleTargetSelectorDefinition>(effect.Target);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsBattleChains()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["external-skills.json"] =
                """
                [
                  {
                    "id": "ally_strike",
                    "name": "Ally Strike",
                    "type": "quanzhang",
                    "targeting": {
                      "castSize": 3,
                      "impactType": "single",
                      "impactSize": 0
                    }
                  }
                ]
                """,
            ["battles.json"] =
                """
                [
                  {
                    "id": "chain_battle",
                    "name": "Chain Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": [],
                    "chains": [
                      {
                        "id": "double_strike",
                        "name": "Double Strike",
                        "kind": "combo",
                        "timing": "after_skill_hit",
                        "priority": 20,
                        "chance": 100,
                        "maxTriggersPerBattle": 2,
                        "maxTriggersPerAction": 1,
                        "maxDepth": 2,
                        "requiredSourceTeam": 1,
                        "maxDistance": 2,
                        "actor": { "type": "source" },
                        "target": { "type": "trigger_target" },
                        "skillHit": {
                          "skillId": "ally_strike",
                          "hitCount": 2,
                          "damageMultiplier": 0.5,
                          "applyBuffs": true,
                          "gainRage": true,
                          "triggerNestedChains": false,
                          "requireSkillAvailable": true,
                          "consumeResources": true,
                          "applyCooldown": true
                        },
                        "effects": [
                          {
                            "type": "add_rage",
                            "target": { "type": "source" },
                            "value": 1
                          }
                        ],
                        "conditions": [
                          { "type": "damage_positive" }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var chain = Assert.Single(repository.GetBattle("chain_battle").Chains);
            Assert.Equal("double_strike", chain.Id);
            Assert.Equal("Double Strike", chain.Name);
            Assert.Equal(BattleChainKinds.Combo, chain.Kind);
            Assert.Equal(BattleChainTimings.AfterSkillHit, chain.Timing);
            Assert.Equal(20, chain.Priority);
            Assert.Equal(2, chain.MaxTriggersPerBattle);
            Assert.Equal(1, chain.RequiredSourceTeam);
            Assert.Equal(2, chain.MaxDistance);
            Assert.IsType<SourceBattleChainActorSelectorDefinition>(chain.Actor);
            Assert.IsType<TriggerTargetBattleChainTargetSelectorDefinition>(chain.Target);
            Assert.NotNull(chain.SkillHit);
            Assert.Equal("ally_strike", chain.SkillHit!.SkillId);
            Assert.Equal(2, chain.SkillHit!.HitCount);
            Assert.Equal(0.5d, chain.SkillHit.DamageMultiplier);
            Assert.True(chain.SkillHit.ApplyBuffs);
            Assert.True(chain.SkillHit.GainRage);
            Assert.False(chain.SkillHit.TriggerNestedChains);
            Assert.True(chain.SkillHit.RequireSkillAvailable);
            Assert.True(chain.SkillHit.ConsumeResources);
            Assert.True(chain.SkillHit.ApplyCooldown);
            Assert.IsType<AddRageBattleEffectDefinition>(Assert.Single(chain.Effects));
            Assert.IsType<DamagePositiveBattleChainConditionDefinition>(Assert.Single(chain.Conditions));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        [
          {
            "id": "",
            "effects": [
              {
                "type": "damage",
                "target": { "type": "source" },
                "value": 1
              }
            ]
          }
        ]
        """, "empty id")]
    [InlineData("""
        [
          {
            "id": "counter",
            "timing": "unknown",
            "effects": [
              {
                "type": "damage",
                "target": { "type": "source" },
                "value": 1
              }
            ]
          }
        ]
        """, "timing")]
    [InlineData("""
        [
          {
            "id": "counter",
            "chance": 101,
            "effects": [
              {
                "type": "damage",
                "target": { "type": "source" },
                "value": 1
              }
            ]
          }
        ]
        """, "chance")]
    [InlineData("""
        [
          {
            "id": "counter",
            "effects": []
          }
        ]
        """, "at least one effect")]
    [InlineData("""
        [
          {
            "id": "counter",
            "effects": [
              {
                "type": "cancel_hit"
              }
            ]
          }
        ]
        """, "hook-only effect")]
    [InlineData("""
        [
          {
            "id": "counter",
            "effects": [
              {
                "type": "damage",
                "target": { "type": "source" },
                "value": 0
              }
            ]
          }
        ]
        """, "damage effect")]
    public void JsonLoader_RejectsInvalidBattleReactions(string reactionsJson, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_reaction_battle",
                    "name": "Bad Reaction Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": [],
                    "reactions": {{reactionsJson}}
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        [
          {
            "id": "",
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "empty id")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "kind": "burst",
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "kind")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "timing": "before_skill_cast",
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "timing")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "chance": 101,
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "chance")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "effects": []
          }
        ]
        """, "skillHit or at least one effect")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "actor": { "type": "nearby_allies_of_source", "radius": -1 },
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "radius")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "target": { "type": "nearby_enemies_of_actor", "radius": -1 },
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "radius")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "skillHit": { "hitCount": 0, "damageMultiplier": 1.0 }
          }
        ]
        """, "hitCount")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "skillHit": { "hitCount": 1, "damageMultiplier": -0.1 }
          }
        ]
        """, "damageMultiplier")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "effects": [
              {
                "type": "cancel_hit"
              }
            ]
          }
        ]
        """, "hook-only effect")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "actor": { "type": "character", "characterIds": [ "missing_character" ] },
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "missing character")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "skillHit": { "skillId": "missing_skill", "hitCount": 1, "damageMultiplier": 1.0 }
          }
        ]
        """, "missing skill")]
    [InlineData("""
        [
          {
            "id": "double_strike",
            "skillHit": { "hitCount": 1, "damageMultiplier": 1.0 },
            "conditions": [
              { "type": "skill_id", "skillIds": [ "missing_skill" ] }
            ]
          }
        ]
        """, "missing skill")]
    public void JsonLoader_RejectsInvalidBattleChains(string chainsJson, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_chain_battle",
                    "name": "Bad Chain Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": [],
                    "chains": {{chainsJson}}
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "triggers": [
            {
              "id": "",
              "effects": [
                { "type": "add_rage", "target": { "type": "self" }, "value": 1 }
              ]
            }
          ]
        }
        """, "empty id")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "triggers": [
            {
              "id": "bad",
              "timing": "on_leave",
              "effects": [
                { "type": "add_rage", "target": { "type": "self" }, "value": 1 }
              ]
            }
          ]
        }
        """, "unsupported")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "triggers": [
            {
              "id": "bad",
              "position": { "x": 9, "y": 0 },
              "effects": [
                { "type": "add_rage", "target": { "type": "self" }, "value": 1 }
              ]
            }
          ]
        }
        """, "exceeds battle grid")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "triggers": [
            {
              "id": "bad",
              "effects": []
            }
          ]
        }
        """, "at least one effect")]
    [InlineData("""
        {
          "width": 4,
          "height": 4,
          "triggers": [
            {
              "id": "bad",
              "effects": [
                { "type": "cancel_hit" }
              ]
            }
          ]
        }
        """, "hook-only effect")]
    public void JsonLoader_RejectsInvalidBattleFieldTriggers(string fieldJson, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_trigger_battle",
                    "name": "Bad Trigger Battle",
                    "mapId": "sample_map",
                    "field": {{fieldJson}},
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("triangle", "unsupported")]
    public void JsonLoader_RejectsUnsupportedBattleFieldTopology(string topology, string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_topology_battle",
                    "name": "Bad Topology Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 7,
                      "height": 6,
                      "topology": "{{topology}}",
                      "blocked": []
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_AcceptsImplementedSquare8BattleFieldTopology()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "square8_battle",
                    "name": "Square8 Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 7,
                      "height": 6,
                      "topology": "square8",
                      "blocked": []
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var field = repository.GetBattle("square8_battle").Field;
            Assert.Equal(BattleGridTopologyIds.Square8, field.Topology);
            Assert.Same(
                Square8BattleGridTopology.Instance,
                BattleGridTopologyCatalog.Resolve(field.Topology));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Theory]
    [InlineData("""
        "completion": {
          "winConditions": [
            { "kind": "unit_defeated", "unitId": "missing_unit" }
          ],
          "loseConditions": []
        }
        """, "missing explicit unitId 'missing_unit'")]
    [InlineData("""
        "completion": {
          "winConditions": [
            { "kind": "character_defeated", "characterId": "missing_character" }
          ],
          "loseConditions": []
        }
        """, "missing character 'missing_character'")]
    public void JsonLoader_RejectsBattleCompletionConditionsWithMissingTargets(
        string completionJson,
        string expectedMessage)
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                $$"""
                [
                  {
                    "id": "bad_completion_battle",
                    "name": "Bad Completion Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 4,
                      "height": 4,
                      "blocked": []
                    },
                    "participants": [
                      {
                        "unitId": "hero_unit",
                        "team": 1,
                        "partyIndex": 0,
                        "position": { "x": 0, "y": 0 }
                      },
                      {
                        "unitId": "enemy_unit",
                        "team": 2,
                        "characterId": "enemy",
                        "position": { "x": 3, "y": 0 }
                      }
                    ],
                    {{completionJson}},
                    "randomParticipants": []
                  }
                ]
                """,
            ["characters.json"] =
                """
                [
                  {
                    "id": "enemy",
                    "name": "Enemy",
                    "level": 1,
                    "stats": { "max_hp": 100, "max_mp": 10 },
                    "externalSkills": [],
                    "internalSkills": [],
                    "talentIds": [],
                    "equipmentIds": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains(expectedMessage, error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingLifeOriginTalentExclusiveReference()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["life-origin-talents.json"] =
                """
                [
                  {
                    "id": "seed",
                    "name": "Seed",
                    "grade": 1,
                    "weight": 1,
                    "exclusiveTalentIds": [ "missing" ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains("references missing exclusive talent", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsInvalidLifeOriginTalentWeight()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["life-origin-talents.json"] =
                """
                [
                  {
                    "id": "seed",
                    "name": "Seed",
                    "grade": 1,
                    "weight": 0
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Contains("weight must be positive", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsBattleAndEncounterFragments()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles/hex-demo.json"] =
                """
                [
                  {
                    "id": "fragment_hex_battle",
                    "name": "Fragment Hex Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 7,
                      "height": 6,
                      "topology": "hex_pointy",
                      "blocked": [
                        { "x": 3, "y": 2 }
                      ]
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters/hex-demo.json"] =
                """
                [
                  {
                    "id": "fragment_hex_encounter",
                    "battleId": "fragment_hex_battle",
                    "deployment": {
                      "allowSelection": true,
                      "requiredCharacterIds": []
                    },
                    "resultProjections": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var battle = repository.GetBattle("fragment_hex_battle");
            var encounter = repository.GetBattleEncounter("fragment_hex_encounter");
            Assert.Equal(BattleGridTopologyIds.HexPointy, battle.Field.Topology);
            Assert.Equal(new GridPosition(3, 2), Assert.Single(battle.Field.Blocked));
            Assert.Equal("fragment_hex_battle", encounter.BattleId);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_ResolvesGrantTalentAffix()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [],
              "internalSkills": [],
              "legendSkills": [],
              "items": [
                {
                  "category": "equipment",
                  "id": "iron_blade",
                  "name": "Iron Blade",
                  "type": "equipment",
                  "slotType": "weapon",
                  "level": 1,
                  "price": 0,
                  "cooldown": 0,
                  "canDrop": true,
                  "requirements": [],
                  "useEffects": [],
                  "affixes": [
                    {
                      "type": "grant_talent",
                      "talentId": "bloodlust"
                    }
                  ]
                }
              ],
              "buffs": [],
              "talents": [
                {
                  "id": "bloodlust",
                  "name": "Bloodlust",
                  "affixes": []
                }
              ]
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var equipment = repository.GetEquipment("iron_blade");
        var affix = Assert.IsType<GrantTalentAffix>(Assert.Single(equipment.Affixes));

        Assert.Same(repository.GetTalent("bloodlust"), affix.Talent);
    }

    [Fact]
    public void JsonLoader_LoadsEquippedInternalSkillEntry()
    {
        const string json = """
            {
              "characters": [
                {
                  "id": "hero_knight",
                  "name": "Hero Knight",
                  "stats": {},
                  "externalSkills": [],
                  "internalSkills": [
                    {
                      "id": "basic_internal",
                      "level": 3,
                      "equipped": true
                    }
                  ],
                  "talentIds": [],
                  "equipmentIds": [],
                  "specialSkillIds": []
                }
              ],
              "externalSkills": [],
              "internalSkills": [
                {
                  "id": "basic_internal",
                  "name": "Basic Internal",
                  "formSkills": [],
                  "affixes": []
                }
              ],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var character = repository.GetCharacter("hero_knight");
        var entry = Assert.Single(character.InternalSkills);

        Assert.True(entry.Equipped);
    }

    [Fact]
    public void JsonLoader_NormalizesUnlimitedWuxueSentinel()
    {
        const string json = """
            {
              "characters": [
                {
                  "id": "aqing",
                  "name": "Aqing",
                  "stats": {
                    "wuxue": -1,
                    "bili": 12
                  },
                  "externalSkills": [],
                  "internalSkills": [],
                  "talentIds": [],
                  "equipmentIds": [],
                  "specialSkillIds": []
                }
              ],
              "externalSkills": [],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var character = repository.GetCharacter("aqing");

        Assert.Equal(9999, character.Stats[StatType.Wuxue]);
        Assert.Equal(12, character.Stats[StatType.Bili]);
    }

    [Fact]
    public void JsonLoader_ResolvesWrappedSkillAffix()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "focus_strike",
                  "name": "Focus Strike",
                  "affixes": [
                    {
                      "minimumLevel": 3,
                      "effect": {
                        "type": "grant_talent",
                        "talentId": "battle_focus"
                      }
                    }
                  ]
                }
              ],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [
                {
                  "id": "battle_focus",
                  "name": "Battle Focus",
                  "affixes": []
                }
              ],
              "equipments": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var skill = repository.GetExternalSkill("focus_strike");
        var skillAffix = Assert.Single(skill.Affixes);
        var affix = Assert.IsType<GrantTalentAffix>(skillAffix.Effect);

        Assert.Equal(3, skillAffix.MinimumLevel);
        Assert.Same(repository.GetTalent("battle_focus"), affix.Talent);
    }

    [Fact]
    public void JsonLoader_ResolvesWrappedInternalSkillGrantTalentAffix()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [],
              "internalSkills": [
                {
                  "id": "inner_focus",
                  "name": "Inner Focus",
                  "affixes": [
                    {
                      "minimumLevel": 4,
                      "requiresEquippedInternalSkill": true,
                      "effect": {
                        "type": "grant_talent",
                        "talentId": "battle_focus"
                      }
                    }
                  ]
                }
              ],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [
                {
                  "id": "battle_focus",
                  "name": "Battle Focus",
                  "affixes": []
                }
              ],
              "equipments": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var skill = repository.GetInternalSkill("inner_focus");
        var skillAffix = Assert.Single(skill.Affixes);
        var affix = Assert.IsType<GrantTalentAffix>(skillAffix.Effect);

        Assert.Equal(4, skillAffix.MinimumLevel);
        Assert.True(skillAffix.RequiresEquippedInternalSkill);
        Assert.Same(repository.GetTalent("battle_focus"), affix.Talent);
    }

    [Fact]
    public void JsonLoader_LoadsBattleHookHpRatioEffectiveTalentAndSkillWeaponTypeConditions()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [
                {
                  "id": "caotou",
                  "name": "草头百姓",
                  "affixes": []
                },
                {
                  "id": "yishiren",
                  "name": "异世人",
                  "affixes": [
                    {
                      "type": "hook",
                      "timing": "BeforeDamageCalculation",
                      "conditions": [
                        {
                          "type": "context_unit_role",
                          "role": "source"
                        },
                        {
                          "type": "context_unit_hp_ratio",
                          "minExclusive": 0.2,
                          "maxInclusive": 0.5
                        },
                        {
                          "type": "context_unit_effective_talent",
                          "talentIds": [
                            "caotou"
                          ]
                        },
                        {
                          "type": "context_skill_weapon_type",
                          "weaponTypes": [
                            "jianfa"
                          ]
                        }
                      ],
                      "speech": {
                        "speaker": "source",
                        "lines": [
                          "无招胜有招!"
                        ],
                        "chance": 0.1
                      }
                    }
                  ]
                }
              ]
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var talent = repository.GetTalent("yishiren");
        var hook = Assert.IsType<HookAffix>(Assert.Single(talent.Affixes));

        Assert.Collection(
            hook.Conditions,
            condition => Assert.IsType<ContextUnitRoleBattleHookConditionDefinition>(condition),
            condition =>
            {
                var hpRatio = Assert.IsType<ContextUnitHpRatioBattleHookConditionDefinition>(condition);
                Assert.Equal(0.2d, hpRatio.MinExclusive);
                Assert.Equal(0.5d, hpRatio.MaxInclusive);
            },
            condition =>
            {
                var effectiveTalent = Assert.IsType<ContextUnitEffectiveTalentBattleHookConditionDefinition>(condition);
                Assert.Equal(["caotou"], effectiveTalent.TalentIds);
            },
            condition =>
            {
                var skillWeaponType = Assert.IsType<ContextSkillWeaponTypeBattleHookConditionDefinition>(condition);
                Assert.Equal([WeaponType.Jianfa], skillWeaponType.WeaponTypes);
            });
    }

    [Fact]
    public void JsonLoader_RejectsInvalidSkillAffixConditions()
    {
        const string externalRequiresEquipped = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "focus_strike",
                  "name": "Focus Strike",
                  "affixes": [
                    {
                      "requiresEquippedInternalSkill": true,
                      "effect": {
                        "type": "trait",
                        "traitId": "swift"
                      }
                    }
                  ]
                }
              ],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;
        const string invalidMinimumLevel = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "focus_strike",
                  "name": "Focus Strike",
                  "affixes": [
                    {
                      "minimumLevel": 0,
                      "effect": {
                        "type": "trait",
                        "traitId": "swift"
                      }
                    }
                  ]
                }
              ],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;
        const string missingEffect = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "focus_strike",
                  "name": "Focus Strike",
                  "affixes": [
                    {
                      "minimumLevel": 1
                    }
                  ]
                }
              ],
              "internalSkills": [],
              "legendSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;

        Assert.Throws<ContentLoadException>(() => LoadRepositoryFromJson(externalRequiresEquipped));
        Assert.Throws<ContentLoadException>(() => LoadRepositoryFromJson(invalidMinimumLevel));
        Assert.Throws<ContentLoadException>(() => LoadRepositoryFromJson(missingEffect));
    }

    [Fact]
    public void JsonLoader_LoadsItemTypes()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [],
              "internalSkills": [],
              "legendSkills": [],
              "items": [
                { "category": "normal", "id": "healing_potion", "name": "Healing Potion", "type": "consumable", "level": 1, "price": 25 },
                { "category": "equipment", "id": "iron_sword", "name": "Iron Sword", "type": "equipment", "slotType": "weapon", "level": 1, "price": 100, "affixes": [] },
                { "category": "equipment", "id": "cloth_armor", "name": "Cloth Armor", "type": "equipment", "slotType": "armor", "level": 1, "price": 80, "affixes": [] },
                { "category": "equipment", "id": "jade_ring", "name": "Jade Ring", "type": "equipment", "slotType": "accessory", "level": 1, "price": 120, "affixes": [] },
                { "category": "normal", "id": "sword_manual", "name": "Sword Manual", "type": "skill_book", "level": 1, "price": 200 },
                { "category": "normal", "id": "sealed_letter", "name": "Sealed Letter", "type": "quest_item", "level": 1, "price": 0 },
                { "category": "normal", "id": "healer_scroll", "name": "Healer Scroll", "type": "special_skill_book", "level": 1, "price": 300 },
                { "category": "normal", "id": "talent_notes", "name": "Talent Notes", "type": "talent_book", "level": 1, "price": 250 },
                { "category": "normal", "id": "strength_pill", "name": "Strength Pill", "type": "booster", "level": 1, "price": 150 },
                { "category": "normal", "id": "travel_talisman", "name": "Travel Talisman", "type": "utility", "level": 1, "price": 50 }
              ],
              "buffs": [],
              "talents": [],
              "equipments": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);

        Assert.Equal(ItemType.Consumable, repository.GetItem("healing_potion").Type);
        Assert.Equal(ItemType.Equipment, repository.GetItem("iron_sword").Type);
        Assert.Equal(ItemType.Equipment, repository.GetItem("cloth_armor").Type);
        Assert.Equal(ItemType.Equipment, repository.GetItem("jade_ring").Type);
        Assert.Equal(ItemType.SkillBook, repository.GetItem("sword_manual").Type);
        Assert.Equal(ItemType.QuestItem, repository.GetItem("sealed_letter").Type);
        Assert.Equal(ItemType.SpecialSkillBook, repository.GetItem("healer_scroll").Type);
        Assert.Equal(ItemType.TalentBook, repository.GetItem("talent_notes").Type);
        Assert.Equal(ItemType.Booster, repository.GetItem("strength_pill").Type);
        Assert.Equal(ItemType.Utility, repository.GetItem("travel_talisman").Type);
        Assert.Equal(EquipmentSlotType.Weapon, repository.GetEquipment("iron_sword").SlotType);
        Assert.Equal(EquipmentSlotType.Armor, repository.GetEquipment("cloth_armor").SlotType);
        Assert.Equal(EquipmentSlotType.Accessory, repository.GetEquipment("jade_ring").SlotType);
    }

    [Fact]
    public void JsonLoader_LoadsTypedItemRequirementsAndUseEffects()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "songfeng",
                  "name": "松风剑法",
                  "affixes": []
                }
              ],
              "internalSkills": [],
              "legendSkills": [],
              "specialSkills": [],
              "items": [
                {
                  "category": "normal",
                  "id": "talent_scroll",
                  "name": "Talent Scroll",
                  "type": "talent_book",
                  "level": 1,
                  "price": 250,
                  "requirements": [
                    {
                      "type": "talent",
                      "talentId": "battle_focus"
                    },
                    {
                      "type": "stat",
                      "statId": "wuxue",
                      "value": 60
                    }
                  ],
                  "useEffects": [
                    {
                      "type": "grant_talent",
                      "talentId": "bloodlust"
                    },
                    {
                      "type": "external_skill",
                      "skillId": "songfeng",
                      "level": 1
                    }
                  ]
                }
              ],
              "buffs": [],
              "talents": [
                {
                  "id": "battle_focus",
                  "name": "Battle Focus",
                  "affixes": []
                },
                {
                  "id": "bloodlust",
                  "name": "Bloodlust",
                  "affixes": []
                }
              ]
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var item = Assert.IsType<NormalItemDefinition>(repository.GetItem("talent_scroll"));

        var talentRequirement = Assert.IsType<TalentItemRequirementDefinition>(item.Requirements[0]);
        var statRequirement = Assert.IsType<StatItemRequirementDefinition>(item.Requirements[1]);
        var grantTalent = Assert.IsType<GrantTalentItemUseEffectDefinition>(item.UseEffects[0]);
        var grantSkill = Assert.IsType<GrantExternalSkillItemUseEffectDefinition>(item.UseEffects[1]);

        Assert.Equal("battle_focus", talentRequirement.TalentId);
        Assert.Equal(StatType.Wuxue, statRequirement.StatId);
        Assert.Equal(60, statRequirement.Value);
        Assert.Equal("bloodlust", grantTalent.TalentId);
        Assert.Equal("songfeng", grantSkill.SkillId);
        Assert.Equal(1, grantSkill.Level);
    }

    [Fact]
    public void JsonLoader_LoadsCharacterModelAndGrantModelAffixText()
    {
        const string json = """
            {
              "characters": [
                {
                  "id": "hero_knight",
                  "name": "Hero Knight",
                  "stats": {},
                  "externalSkills": [],
                  "internalSkills": [],
                  "talentIds": [],
                  "equipmentIds": [],
                  "portrait": "portrait.hero_knight",
                  "model": "hero_knight_model"
                }
              ],
              "externalSkills": [],
              "internalSkills": [
                {
                  "id": "shape_shift",
                  "name": "Shape Shift",
                  "affixes": [
                    {
                      "effect": {
                        "type": "grant_model",
                        "modelId": "guoxiang",
                        "priority": 0,
                        "description": "化身为天星姥姥"
                      }
                    }
                  ]
                }
              ],
              "legendSkills": [],
              "specialSkills": [],
              "items": [],
              "buffs": [],
              "talents": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var character = repository.GetCharacter("hero_knight");
        var skill = repository.GetInternalSkill("shape_shift");
        var affix = Assert.IsType<GrantModelAffix>(Assert.Single(skill.Affixes).Effect);

        Assert.Equal("hero_knight_model", character.Model);
        Assert.Equal("guoxiang", affix.ModelId);
        Assert.Equal("化身为天星姥姥", affix.Description);
    }

    [Fact]
    public void JsonLoader_LoadsInternalSkillAndFormLegacyFields()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [],
              "internalSkills": [
                {
                  "id": "huagong",
                  "name": "化功大法",
                  "description": "星宿老仙丁春秋为武林所不齿的内功绝技",
                  "icon": "icon_neigong_011",
                  "yin": 50,
                  "yang": 0,
                  "attackScale": 0.2,
                  "criticalScale": 0.2,
                  "defenceScale": 0.2,
                  "hard": 4,
                  "formSkills": [
                    {
                      "id": "huagong_fushi_du",
                      "name": "化功大法.腐尸毒",
                      "description": "用自身带毒的内力散去敌方内功",
                      "icon": "icon-huagongdafa",
                      "unlockLevel": 5,
                      "cooldown": 4,
                      "cost": {
                        "mp": 0,
                        "rage": 2
                      },
                      "targeting": {
                        "castType": null,
                        "castSize": 1,
                        "impactType": "fan",
                        "impactSize": 3
                      },
                      "powerExtra": 4,
                      "animation": "ball_purple",
                      "audio": "音效.暗器2",
                      "buffs": []
                    }
                  ],
                  "affixes": []
                }
              ],
              "legendSkills": [],
              "items": [],
              "buffs": [
                {
                  "id": "poison",
                  "name": "Poison",
                  "isDebuff": true,
                  "defaultDuration": 2,
                  "canStack": true,
                  "maxStacks": 3,
                  "affixes": []
                }
              ],
              "talents": [],
              "equipment": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var internalSkill = repository.GetInternalSkill("huagong");

        Assert.Equal("星宿老仙丁春秋为武林所不齿的内功绝技", internalSkill.Description);
        Assert.Equal("icon_neigong_011", internalSkill.Icon);
        Assert.Equal(50, internalSkill.Yin);
        Assert.Equal(0, internalSkill.Yang);
        Assert.Equal(0.2d, internalSkill.AttackScale, 6);
        Assert.Equal(0.2d, internalSkill.CriticalScale, 6);
        Assert.Equal(0.2d, internalSkill.DefenceScale, 6);
        Assert.Equal(4d, internalSkill.Hard, 6);
        Assert.Single(internalSkill.FormSkills);

        var form = internalSkill.FormSkills[0];
        Assert.Equal("用自身带毒的内力散去敌方内功", form.Description);
        Assert.Equal("icon-huagongdafa", form.Icon);
        Assert.Equal(SkillImpactType.Fan, form.Targeting!.ImpactType);
        Assert.Equal(3, form.Targeting.ImpactSize);
        Assert.Equal(1, form.Targeting.CastSize);
        Assert.Equal(4d, form.PowerExtra, 6);
        Assert.Equal("ball_purple", form.Animation);
        Assert.Equal("音效.暗器2", form.Audio);
        Assert.Equal(2, form.Cost.Rage);
        Assert.Equal(5, form.UnlockLevel);
    }

    [Fact]
    public void JsonLoader_LoadsExternalLegendAndSpecialLegacyFields()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "songfeng",
                  "name": "松风剑法",
                  "description": "入门剑法",
                  "icon": "icon_waigong_003",
                  "type": "jianfa",
                  "isHarmony": false,
                  "affinity": 0,
                  "hard": 1,
                  "cooldown": 0,
                  "cost": {
                    "mp": 0,
                    "rage": 0
                  },
                  "targeting": {
                    "castType": null,
                    "castSize": 1,
                    "impactType": "star",
                    "impactSize": 3
                  },
                  "powerBase": 3,
                  "powerStep": 0.55,
                  "audio": "音效.剑",
                  "animation": "baozha_cheng",
                  "buffs": [],
                  "levelOverrides": [
                    {
                      "level": 10,
                      "powerOverride": 12,
                      "animation": "storm_burst",
                      "cooldown": 2
                    }
                  ],
                  "formSkills": [],
                  "affixes": []
                }
              ],
              "internalSkills": [],
              "legendSkills": [
                {
                  "id": "songfeng_legend",
                  "name": "松风奥义",
                  "startSkill": "songfeng",
                  "probability": 0.3,
                  "conditions": [
                    {
                      "type": "special_skill",
                      "targetId": "huatuo"
                    }
                  ],
                  "buffs": [],
                  "powerExtra": 6,
                  "requiredLevel": 8,
                  "animation": "aoyi_jian"
                }
              ],
              "specialSkills": [
                {
                  "id": "huatuo",
                  "name": "华佗再世",
                  "description": "治疗一个角色",
                  "icon": "icon_teji_001",
                  "cooldown": 1,
                  "cost": {
                    "mp": 200,
                    "rage": 0
                  },
                  "targeting": {
                    "canTargetSelf": true,
                    "castType": null,
                    "castSize": 10,
                    "impactType": "single",
                    "impactSize": 1
                  },
                  "animation": "guanghuan_yellow3",
                  "audio": "音效.恢复类物品",
                  "buffs": [
                    { "id": "regeneration", "level": 2, "duration": 3, "chance": 100 }
                  ]
                }
              ],
              "items": [],
              "buffs": [
                {
                  "id": "regeneration",
                  "name": "Regeneration",
                  "isDebuff": false,
                  "defaultDuration": 2,
                  "canStack": true,
                  "maxStacks": 3,
                  "affixes": []
                }
              ],
              "talents": [],
              "equipment": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var externalSkill = repository.GetExternalSkill("songfeng");
        var legendSkill = Assert.Single(repository.GetLegendSkills());
        var specialSkill = repository.GetSpecialSkill("huatuo");

        Assert.Equal("入门剑法", externalSkill.Description);
        Assert.Equal(3d, externalSkill.PowerBase, 6);
        Assert.Equal(0.55d, externalSkill.PowerStep, 6);
        Assert.Equal("icon_waigong_003", externalSkill.Icon);
        Assert.Equal(WeaponType.Jianfa, externalSkill.Type);
        Assert.False(externalSkill.IsHarmony);
        Assert.Equal(1d, externalSkill.Hard, 6);
        Assert.Equal(SkillImpactType.Star, externalSkill.Targeting!.ImpactType);
        Assert.Equal(3, externalSkill.Targeting.ImpactSize);
        Assert.Equal(1, externalSkill.Targeting.CastSize);
        Assert.Equal("音效.剑", externalSkill.Audio);
        Assert.Equal("baozha_cheng", externalSkill.Animation);
        Assert.NotNull(externalSkill.LevelOverrides);
        Assert.True(externalSkill.LevelOverrides!.TryGetValue(10, out var level));
        Assert.Equal(12d, level.PowerOverride!.Value, 6);
        Assert.Equal("storm_burst", level.Animation);
        Assert.Equal(2, level.Cooldown);

        Assert.Equal("songfeng", legendSkill.StartSkill);
        Assert.Equal(6d, legendSkill.PowerExtra, 6);
        Assert.Equal(8, legendSkill.RequiredLevel);
        Assert.Equal("aoyi_jian", legendSkill.Animation);
        var specialSkillCondition = Assert.IsType<RequiredSpecialSkillLegendConditionDefinition>(Assert.Single(legendSkill.Conditions));
        Assert.Equal("huatuo", specialSkillCondition.TargetId);

        Assert.Equal("治疗一个角色", specialSkill.Description);
        Assert.Equal("icon_teji_001", specialSkill.Icon);
        Assert.Equal(10, specialSkill.Targeting!.CastSize);
        Assert.Equal(1, specialSkill.Targeting.ImpactSize);
        Assert.Equal("音效.恢复类物品", specialSkill.Audio);
        Assert.Equal(SkillImpactType.Single, specialSkill.Targeting.ImpactType);
        Assert.Equal("guanghuan_yellow3", specialSkill.Animation);
        Assert.Equal(1, specialSkill.Cooldown);
        Assert.Equal(200, specialSkill.Cost.Mp);
        Assert.Equal(0, specialSkill.Cost.Rage);
        Assert.True(specialSkill.Targeting.CanTargetSelf);
        Assert.Single(specialSkill.Buffs);
        Assert.Equal("regeneration", specialSkill.Buffs[0].Buff.Id);
    }

    [Fact]
    public void JsonLoader_ParsesSkillTaxonomyFields()
    {
        const string json = """
            {
              "characters": [],
              "externalSkills": [
                {
                  "id": "basic_quan",
                  "name": "基本拳掌"
                },
                {
                  "id": "huoyan_jian",
                  "name": "火焰剑",
                  "dimension": "weapon",
                  "delivery": "ranged",
                  "weaponCategory": "slash",
                  "pathId": "xuan"
                }
              ],
              "internalSkills": [],
              "specialSkills": [
                {
                  "id": "lingbo",
                  "name": "踏雪无痕",
                  "description": "身法",
                  "icon": "",
                  "cooldown": 10,
                  "cost": { "mp": 250, "rage": 3 },
                  "targeting": null,
                  "animation": "guanghuan_blue2",
                  "audio": "音效.恢复类物品",
                  "buffs": [],
                  "dimension": "movement",
                  "delivery": "self"
                }
              ],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipment": [],
              "cultivationPaths": [
                { "id": "xuan", "name": "玄修", "order": 1 }
              ],
              "cultivationRealms": [
                { "id": "xuan_1", "name": "感气", "pathId": "xuan", "order": 1, "breakthroughBaseChance": 1.0, "baseMultiplier": 1.0, "perRankIncrement": 0.05 }
              ]
            }
            """;

        var repository = LoadRepositoryFromJson(json);
        var basic = repository.GetExternalSkill("basic_quan");
        var flame = repository.GetExternalSkill("huoyan_jian");
        var lingbo = repository.GetSpecialSkill("lingbo");

        Assert.Equal(SkillDimension.Technique, basic.Dimension);
        Assert.Equal(SkillDelivery.Melee, basic.Delivery);
        Assert.Equal(WeaponCategory.None, basic.WeaponCategory);
        Assert.Null(basic.PathId);

        Assert.Equal(SkillDimension.Weapon, flame.Dimension);
        Assert.Equal(SkillDelivery.Ranged, flame.Delivery);
        Assert.Equal(WeaponCategory.Slash, flame.WeaponCategory);
        Assert.Equal("xuan", flame.PathId);

        Assert.Equal(SkillDimension.Movement, lingbo.Dimension);
        Assert.Equal(SkillDelivery.Self, lingbo.Delivery);
    }

    [Fact]
    public void JsonLoader_RejectsUnknownSkillPathId()
    {
        const string valid = """
            {
              "characters": [],
              "externalSkills": [
                { "id": "flame", "name": "火焰剑", "pathId": "xuan" }
              ],
              "internalSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipment": [],
              "cultivationPaths": [
                { "id": "xuan", "name": "玄修", "order": 1 }
              ],
              "cultivationRealms": [
                { "id": "xuan_1", "name": "感气", "pathId": "xuan", "order": 1, "breakthroughBaseChance": 1.0, "baseMultiplier": 1.0, "perRankIncrement": 0.05 }
              ]
            }
            """;

        const string invalid = """
            {
              "characters": [],
              "externalSkills": [
                { "id": "flame", "name": "火焰剑", "pathId": "bogus_path" }
              ],
              "internalSkills": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "equipment": [],
              "cultivationPaths": [
                { "id": "xuan", "name": "玄修", "order": 1 }
              ],
              "cultivationRealms": [
                { "id": "xuan_1", "name": "感气", "pathId": "xuan", "order": 1, "breakthroughBaseChance": 1.0, "baseMultiplier": 1.0, "perRankIncrement": 0.05 }
              ]
            }
            """;

        LoadRepositoryFromJson(valid);
        Assert.Throws<ContentLoadException>(() => LoadRepositoryFromJson(invalid));
    }

    [Fact]
    public void JsonLoader_AllowsLegendStartSkillToReferenceFormSkill()
    {
        const string json = """
            {
              "battles": [],
              "characters": [],
              "externalSkills": [
                {
                  "id": "basic_skill",
                  "name": "基础外功"
                }
              ],
              "internalSkills": [
                {
                  "id": "longxiang",
                  "name": "龙象般若功",
                  "formSkills": [
                    {
                      "id": "longxiang.form",
                      "name": "龙象秘境",
                      "description": "",
                      "icon": "",
                      "unlockLevel": 5,
                      "cooldown": 2,
                      "cost": {},
                      "targeting": null,
                      "powerExtra": 1.0,
                      "animation": "",
                      "audio": "",
                      "buffs": []
                    }
                  ]
                }
              ],
              "legendSkills": [
                {
                  "id": "longxiang.legend",
                  "name": "龙象奥义",
                  "startSkill": "longxiang.form",
                  "probability": 0.3,
                  "requiredLevel": 1,
              "conditions": [
                {
                  "type": "skill",
                  "targetId": "basic_skill"
                },
                {
                  "type": "internal_skill",
                  "targetId": "longxiang"
                }
              ],
                  "buffs": []
                }
              ],
              "specialSkills": [],
              "gameTips": [],
              "growTemplates": [],
              "items": [],
              "buffs": [],
              "talents": [],
              "maps": [],
              "resources": [],
              "sects": [],
              "shops": [],
              "towers": []
            }
            """;

        var repository = LoadRepositoryFromJson(json);

        Assert.Equal("longxiang.form", Assert.Single(repository.GetLegendSkills()).StartSkill);
    }

    [Fact]
    public void JsonLoader_LoadsStoryScriptsFromStoryDirectory()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_intro",
                      "steps": [
                        { "kind": "dialogue", "speaker": "旁白", "text": "开始。" },
                        { "kind": "jump", "target": "story_end" }
                      ]
                    },
                    {
                      "name": "story_end",
                      "steps": [
                        { "kind": "dialogue", "speaker": "旁白", "text": "结束。" }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var script = repository.GetStoryProgram("main");
            var segment = repository.GetStorySegment("story_intro");

            Assert.Equal(2, script.Segments.Count);
            Assert.Equal("main", segment.ScriptId);
            Assert.NotSame(script, segment.Program);
            Assert.True(segment.Program.Segments.Count >= script.Segments.Count);
            Assert.Contains(segment.Program.Segments.Values, entry => string.Equals(entry.Name, "story_intro", StringComparison.Ordinal));
            Assert.Contains(segment.Program.Segments.Values, entry => string.Equals(entry.Name, "story_end", StringComparison.Ordinal));
            Assert.Equal("story_intro", segment.Segment.Name);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingStoryJumpTarget()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_intro",
                      "steps": [
                        { "kind": "jump", "target": "story_missing" }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingStoryReferencedByMap()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "keeper",
                        "name": "Keeper",
                        "events": [
                          {
                            "type": "story",
                            "targetId": "story_missing",
                            "probability": 100
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_intro",
                      "steps": [
                        { "kind": "dialogue", "speaker": "旁白", "text": "开始。" }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingStoryReferencedByWorldTrigger()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "world_map",
                    "name": "World Map",
                    "kind": "large",
                    "locations": []
                  }
                ]
                """,
            ["world-triggers.json"] =
                """
                [
                  {
                    "id": "story_missing",
                    "type": "story",
                    "targetId": "story_missing",
                    "probability": 100
                  }
                ]
                """,
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_intro",
                      "steps": [
                        { "kind": "dialogue", "speaker": "旁白", "text": "开始。" }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingKnownInteractionFlowTarget()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "vendor",
                        "name": "Vendor",
                        "events": [
                          {
                            "type": "shop",
                            "targetId": "missing_shop",
                            "probability": 100
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("missing shop 'missing_shop'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_AllowsUnknownInteractionFlowAsPlaceholder()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "stone",
                        "name": "Stone",
                        "events": [
                          {
                            "type": "inspect",
                            "targetId": "stone_001",
                            "probability": 100
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var mapEvent = repository.GetMap("sample_map").Locations.Single().Events.Single();
            Assert.Equal("inspect", mapEvent.Type);
            Assert.Equal("stone_001", mapEvent.TargetId);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsMapEventExecutionPolicy()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "stone",
                        "name": "Stone",
                        "events": [
                          {
                            "type": "inspect",
                            "targetId": "stone_001",
                            "probability": 100,
                            "execution": {
                              "maxExecutions": 1,
                              "cooldownTimeSlots": 2,
                              "cooldownDays": 1,
                              "exhaustedBehavior": "hide",
                              "cooldownBehavior": "disable",
                              "exhaustedMessage": "Already inspected.",
                              "cooldownMessage": "Come back later."
                            }
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var execution = repository.GetMap("sample_map").Locations.Single().Events.Single().Execution;
            Assert.Equal(1, execution.MaxExecutions);
            Assert.Equal(2, execution.CooldownTimeSlots);
            Assert.Equal(1, execution.CooldownDays);
            Assert.Equal(InteractionExecutionBehaviors.Hide, execution.ExhaustedBehavior);
            Assert.Equal(InteractionExecutionBehaviors.Disable, execution.CooldownBehavior);
            Assert.Equal("Already inspected.", execution.ExhaustedMessage);
            Assert.Equal("Come back later.", execution.CooldownMessage);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMapEventExecutionPolicyWithUnsupportedBehavior()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "stone",
                        "name": "Stone",
                        "events": [
                          {
                            "type": "inspect",
                            "targetId": "stone_001",
                            "probability": 100,
                            "execution": {
                              "cooldownBehavior": "vanish"
                            }
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("unsupported behavior 'vanish'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_GeneratesDefaultBattleEncounterForEachBattle()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var encounter = repository.GetBattleEncounter("sample_battle");
            Assert.Equal("sample_battle", encounter.Id);
            Assert.Equal("sample_battle", encounter.BattleId);
            Assert.Equal("Sample Battle", encounter.Name);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_AllowsBattleFlowToReferenceEncounterId()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "name": "Gate Encounter",
                    "battleId": "sample_battle"
                  }
                ]
                """,
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "gate",
                        "name": "Gate",
                        "events": [
                          {
                            "type": "battle",
                            "targetId": "encounter_gate",
                            "probability": 100
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            Assert.Equal("sample_battle", repository.GetBattleEncounter("encounter_gate").BattleId);
            var mapEvent = repository.GetMap("sample_map").Locations.Single().Events.Single();
            Assert.Equal("battle", mapEvent.Type);
            Assert.Equal("encounter_gate", mapEvent.TargetId);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsBattleEncounterDeploymentRules()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["characters.json"] =
                """
                [
                  {
                    "id": "hero",
                    "name": "Hero",
                    "stats": {},
                    "externalSkills": [],
                    "internalSkills": [],
                    "talentIds": [],
                    "equipmentIds": [],
                    "specialSkillIds": []
                  },
                  {
                    "id": "companion",
                    "name": "Companion",
                    "stats": {},
                    "externalSkills": [],
                    "internalSkills": [],
                    "talentIds": [],
                    "equipmentIds": [],
                    "specialSkillIds": []
                  }
                ]
                """,
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "requiredCharacterIds": ["hero"],
                    "participants": [
                      { "position": { "x": 0, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 0 },
                      { "position": { "x": 1, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 1 }
                    ],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "deployment": {
                      "allowSelection": false,
                      "requiredCharacterIds": ["companion"]
                    }
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var encounter = repository.GetBattleEncounter("encounter_gate");
            Assert.False(encounter.Deployment.AllowSelection);
            Assert.Equal(["companion"], encounter.Deployment.RequiredCharacterIds);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleRequiredCharacterWithoutDefinition()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "requiredCharacterIds": ["missing_hero"],
                    "participants": [
                      { "position": { "x": 0, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 0 }
                    ],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("references missing required character 'missing_hero'", error.Message, StringComparison.Ordinal);
            // 稳定诊断码（封口清单）：引用完整性失败必须是 content_missing_reference。
            Assert.Equal(ContentDiagnosticCodes.MissingReference, error.Code);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_UnsupportedBattleFieldTopologyCarriesValidationFailedCode()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "bad_topology_battle",
                    "name": "Bad Topology Battle",
                    "mapId": "sample_map",
                    "field": {
                      "width": 7,
                      "height": 6,
                      "topology": "hex6",
                      "blocked": []
                    },
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Equal(ContentDiagnosticCodes.ValidationFailed, error.Code);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_MissingRequiredContentFileCarriesDeserializeFailedCode()
    {
        var directoryPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directoryPath);

        try
        {
            // 空目录：第一个必需内容文件缺失 → 结构化反序列化/装载失败码。
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));

            Assert.Equal(ContentDiagnosticCodes.DeserializeFailed, error.Code);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleEncounterRequiredCharactersExceedingDeploySlots()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["characters.json"] =
                """
                [
                  {
                    "id": "hero",
                    "name": "Hero",
                    "stats": {},
                    "externalSkills": [],
                    "internalSkills": [],
                    "talentIds": [],
                    "equipmentIds": [],
                    "specialSkillIds": []
                  },
                  {
                    "id": "companion",
                    "name": "Companion",
                    "stats": {},
                    "externalSkills": [],
                    "internalSkills": [],
                    "talentIds": [],
                    "equipmentIds": [],
                    "specialSkillIds": []
                  }
                ]
                """,
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "requiredCharacterIds": ["hero"],
                    "participants": [
                      { "position": { "x": 0, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 0 }
                    ],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "deployment": {
                      "requiredCharacterIds": ["companion"]
                    }
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("requires 2 characters", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsNonContiguousBattlePlayerDeploymentSlots()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [
                      { "position": { "x": 0, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 0 },
                      { "position": { "x": 1, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 2 }
                    ],
                    "randomParticipants": []
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("partyIndex must be contiguous from 0", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_AllowsStoryBattleStepToReferenceEncounterId()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "name": "Gate Encounter",
                    "battleId": "sample_battle"
                  }
                ]
                """,
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_battle",
                      "steps": [
                        {
                          "kind": "interaction",
                          "interaction": "battle",
                          "properties": {
                            "encounterId": "encounter_gate"
                          },
                          "outcomes": {
                            "win": [
                              { "kind": "dialogue", "speaker": "Narrator", "text": "Victory" }
                            ],
                            "lose": [
                              { "kind": "dialogue", "speaker": "Narrator", "text": "Defeat" }
                            ]
                          }
                        }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var step = Assert.IsType<StoryDsl.InteractionStep>(repository.GetStorySegment("story_battle").Segment.Steps.Single());
            Assert.Equal("encounter_gate", step.Properties["encounterId"].Text);
            Assert.DoesNotContain("applyResultProjection", step.Properties.Keys);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsStoryBattleResultProjectionOptIn()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "name": "Gate Encounter",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "win",
                        "journalLog": "Gate cleared."
                      }
                    ]
                  }
                ]
                """,
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_battle",
                      "steps": [
                        {
                          "kind": "interaction",
                          "interaction": "battle",
                          "properties": {
                            "encounterId": "encounter_gate",
                            "applyResultProjection": true
                          },
                          "outcomes": {
                            "win": [],
                            "lose": []
                          }
                        }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var step = Assert.IsType<StoryDsl.InteractionStep>(repository.GetStorySegment("story_battle").Segment.Steps.Single());
            Assert.Equal("encounter_gate", step.Properties["encounterId"].Text);
            Assert.True(step.Properties["applyResultProjection"].Boolean);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsStoryBattleStepWithLegacyBattleId()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_battle",
                      "steps": [
                        {
                          "kind": "interaction",
                          "interaction": "battle",
                          "properties": {
                            "battleId": "sample_battle"
                          },
                          "outcomes": {
                            "win": [],
                            "lose": []
                          }
                        }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            var error = Assert.Throws<StoryDsl.StoryCompilationException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains(error.Diagnostics, diagnostic =>
                diagnostic.Code == StoryDsl.StoryDiagnosticCodes.UnknownProperty &&
                diagnostic.Location.JsonPointer.EndsWith("/battleId", StringComparison.Ordinal));
            Assert.Contains(error.Diagnostics, diagnostic =>
                diagnostic.Code == StoryDsl.StoryDiagnosticCodes.RequiredProperty &&
                diagnostic.Message.Contains("encounterId", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsStoryBattleStepWithMissingEncounter()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["story/main.story.json"] =
                """
                {
                  "version": 1,
                  "segments": [
                    {
                      "name": "story_battle",
                      "steps": [
                        {
                          "kind": "interaction",
                          "interaction": "battle",
                          "properties": {
                            "encounterId": "missing_encounter"
                          },
                          "outcomes": {
                            "win": [],
                            "lose": []
                          }
                        }
                      ]
                    }
                  ]
                }
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("references missing battle encounter 'missing_encounter'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleEncounterWithMissingBattle()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "missing_battle"
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("references missing battle 'missing_battle'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingBattleFlowEncounterTarget()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["maps.json"] =
                """
                [
                  {
                    "id": "sample_map",
                    "name": "Sample Map",
                    "kind": "small",
                    "locations": [
                      {
                        "id": "gate",
                        "name": "Gate",
                        "events": [
                          {
                            "type": "battle",
                            "targetId": "missing_encounter",
                            "probability": 100
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("missing battle encounter or battle 'missing_encounter'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleEncounterProjectionWithInvalidOutcome()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "draw"
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("unsupported outcome 'draw'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsBattleEncounterProjectionEffects()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["items.json"] =
                """
                [
                  {
                    "category": "normal",
                    "id": "healing_potion",
                    "name": "Healing Potion",
                    "type": "consumable",
                    "level": 1,
                    "price": 10,
                    "cooldown": 0,
                    "canDrop": true,
                    "requirements": [],
                    "useEffects": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "win",
                        "effects": [
                          {
                            "type": "currency",
                            "currency": "silver",
                            "amount": 100
                          },
                          {
                            "type": "item",
                            "itemId": "healing_potion",
                            "quantity": 2
                          },
                          {
                            "type": "set_flag",
                            "flag": "encounter_gate_cleared"
                          },
                          {
                            "type": "clear_flag",
                            "flag": "encounter_gate_pending"
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var projection = repository.GetBattleEncounter("encounter_gate").ResultProjections.Single();
            Assert.Equal(4, projection.Effects.Count);
            var currency = Assert.IsType<BattleResultCurrencyEffectDefinition>(projection.Effects[0]);
            Assert.Equal(BattleResultProjectionCurrencies.Silver, currency.Currency);
            Assert.Equal(100, currency.Amount);
            var item = Assert.IsType<BattleResultItemEffectDefinition>(projection.Effects[1]);
            Assert.Equal("healing_potion", item.ItemId);
            Assert.Equal(2, item.Quantity);
            Assert.IsType<BattleResultSetStoryFlagEffectDefinition>(projection.Effects[2]);
            Assert.IsType<BattleResultClearStoryFlagEffectDefinition>(projection.Effects[3]);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleEncounterProjectionEffectWithInvalidCurrency()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "win",
                        "effects": [
                          {
                            "type": "currency",
                            "currency": "spirit_stone",
                            "amount": 10
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("unsupported currency 'spirit_stone'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsBattleEncounterProjectionEffectWithMissingItem()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "win",
                        "effects": [
                          {
                            "type": "item",
                            "itemId": "missing_potion",
                            "quantity": 1
                          }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("references missing item 'missing_potion'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_ValidatesBattleEncounterProjectionFlowTarget()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] =
                """
                [
                  {
                    "id": "sample_battle",
                    "name": "Sample Battle",
                    "mapId": "sample_map",
                    "participants": [],
                    "randomParticipants": []
                  }
                ]
                """,
            ["battle-encounters.json"] =
                """
                [
                  {
                    "id": "encounter_gate",
                    "battleId": "sample_battle",
                    "resultProjections": [
                      {
                        "outcome": "win",
                        "flow": {
                          "type": "story",
                          "targetId": "missing_story"
                        }
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("missing story segment 'missing_story'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMissingKnownMudInteractionFlowTarget()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "market",
                    "name": "Market",
                    "interactables": [
                      {
                        "id": "vendor",
                        "name": "Vendor",
                        "command": "talk",
                        "flow": {
                          "type": "shop",
                          "targetId": "missing_shop"
                        }
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("missing shop 'missing_shop'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_AllowsUnknownMudInteractionFlowAsPlaceholder()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "market",
                    "name": "Market",
                    "interactables": [
                      {
                        "id": "stone",
                        "name": "Stone Tablet",
                        "command": "inspect",
                        "flow": {
                          "type": "read_lore",
                          "targetId": "stone_001"
                        }
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var flow = repository.GetMudRoom("market").Interactables.Single().Flow;
            Assert.NotNull(flow);
            Assert.Equal("read_lore", flow!.Type);
            Assert.Equal("stone_001", flow.TargetId);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsMudActionConditionsAndEffects()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["items.json"] =
                """
                [
                  {
                    "category": "normal",
                    "id": "training_token",
                    "name": "Training Token",
                    "type": "quest_item",
                    "level": 1,
                    "price": 0
                  },
                  {
                    "category": "normal",
                    "id": "practice_note",
                    "name": "Practice Note",
                    "type": "quest_item",
                    "level": 1,
                    "price": 0
                  }
                ]
                """,
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "dojo",
                    "name": "Dojo",
                    "interactables": [
                      {
                        "id": "master",
                        "name": "Training Master",
                        "command": "train",
                        "conditions": [
                          { "type": "has_silver", "amount": 20, "message": "Need tuition." },
                          { "type": "has_item", "targetId": "training_token", "quantity": 2 },
                          { "type": "missing_story_flag", "targetId": "dojo_trained" },
                          { "type": "time_slot", "timeSlots": ["chen"] }
                        ],
                        "effects": [
                          { "type": "spend_silver", "amount": 20 },
                          { "type": "remove_item", "targetId": "training_token", "quantity": 2 },
                          { "type": "add_item", "targetId": "practice_note", "quantity": 1 },
                          { "type": "advance_time", "timeSlots": 2 },
                          { "type": "set_story_flag", "targetId": "dojo_trained" },
                          { "type": "journal", "text": "Completed training." }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var interactable = repository.GetMudRoom("dojo").Interactables.Single();
            Assert.Null(interactable.Flow);
            Assert.Equal(4, interactable.Conditions.Count);
            Assert.Equal(6, interactable.Effects.Count);
            Assert.Equal(MudActionConditionTypes.HasSilver, interactable.Conditions[0].Type);
            Assert.Equal("Need tuition.", interactable.Conditions[0].Message);
            Assert.Equal(TimeSlot.Chen, Assert.Single(interactable.Conditions[3].TimeSlots));
            Assert.Equal(MudActionEffectTypes.AdvanceTime, interactable.Effects[3].Type);
            Assert.Equal(2, interactable.Effects[3].TimeSlots);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_LoadsMudActionExecutionPolicy()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "dojo",
                    "name": "Dojo",
                    "interactables": [
                      {
                        "id": "reward",
                        "name": "Reward Chest",
                        "command": "claim",
                        "execution": {
                          "maxExecutions": 1,
                          "cooldownTimeSlots": 2,
                          "cooldownDays": 1,
                          "exhaustedBehavior": "hide",
                          "cooldownBehavior": "disable",
                          "exhaustedMessage": "Already claimed.",
                          "cooldownMessage": "Come back later."
                        },
                        "effects": [
                          { "type": "add_silver", "amount": 10 }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var repository = new JsonContentLoader().LoadFromDirectory(directoryPath);

            var execution = repository.GetMudRoom("dojo").Interactables.Single().Execution;
            Assert.Equal(1, execution.MaxExecutions);
            Assert.Equal(2, execution.CooldownTimeSlots);
            Assert.Equal(1, execution.CooldownDays);
            Assert.Equal(InteractionExecutionBehaviors.Hide, execution.ExhaustedBehavior);
            Assert.Equal(InteractionExecutionBehaviors.Disable, execution.CooldownBehavior);
            Assert.Equal("Already claimed.", execution.ExhaustedMessage);
            Assert.Equal("Come back later.", execution.CooldownMessage);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMudActionExecutionPolicyWithUnsupportedBehavior()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "dojo",
                    "name": "Dojo",
                    "interactables": [
                      {
                        "id": "reward",
                        "name": "Reward Chest",
                        "command": "claim",
                        "execution": {
                          "maxExecutions": 1,
                          "exhaustedBehavior": "vanish"
                        },
                        "effects": [
                          { "type": "add_silver", "amount": 10 }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("unsupported behavior 'vanish'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsMudActionRuleMissingItemReference()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["mud-rooms.json"] =
                """
                [
                  {
                    "id": "dojo",
                    "name": "Dojo",
                    "interactables": [
                      {
                        "id": "master",
                        "name": "Training Master",
                        "command": "train",
                        "effects": [
                          { "type": "add_item", "targetId": "missing_item", "quantity": 1 }
                        ]
                      }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("references missing item 'missing_item'", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsWorldNpcBattleWithMissingBattle()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["world-npc-battles.json"] =
                """
                [
                  {
                    "npcId": "npc_guard",
                    "battleId": "missing_battle"
                  }
                ]
                """,
        });

        try
        {
            Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsInvalidWorldNpcEncounterRule()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["world-npc-encounter-rules.json"] =
                """
                [
                  {
                    "id": "bad_rule",
                    "minNpcLevel": 10,
                    "maxNpcLevel": 5,
                    "mapId": "sample_map",
                    "enemies": [
                      { "position": { "x": 8, "y": 1 }, "team": 2, "facing": 0, "tier": 0 }
                    ]
                  }
                ]
                """,
        });

        try
        {
            Assert.Throws<ContentLoadException>(() => new JsonContentLoader().LoadFromDirectory(directoryPath));
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    [Fact]
    public void JsonLoader_RejectsNonContiguousWorldNpcEncounterPlayerDeploymentSlots()
    {
        var directoryPath = CreateContentDirectory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["world-npc-encounter-rules.json"] =
                """
                [
                  {
                    "id": "bad_deployment_rule",
                    "minNpcLevel": 1,
                    "maxNpcLevel": 10,
                    "mapId": "sample_map",
                    "playerParticipants": [
                      { "position": { "x": 0, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 0 },
                      { "position": { "x": 1, "y": 0 }, "team": 1, "facing": 1, "partyIndex": 2 }
                    ],
                    "enemies": [
                      { "position": { "x": 8, "y": 1 }, "team": 2, "facing": 0, "tier": 0 }
                    ]
                  }
                ]
                """,
        });

        try
        {
            var error = Assert.Throws<ContentLoadException>(() =>
                new JsonContentLoader().LoadFromDirectory(directoryPath));
            Assert.Contains("partyIndex must be contiguous from 0", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directoryPath, recursive: true);
        }
    }

    private static InMemoryContentRepository LoadRepositoryFromJson(string json) =>
        new JsonContentLoader().LoadFromJson(json);

    private static string CreateContentDirectory(IReadOnlyDictionary<string, string> overrides)
    {
        var directoryPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directoryPath);

        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["battles.json"] = "[]",
            ["characters.json"] = "[]",
            ["external-skills.json"] = "[]",
            ["game-tips.json"] = "[]",
            ["grow-templates.json"] = "[]",
            ["internal-skills.json"] = "[]",
            ["legend-skills.json"] = "[]",
            ["maps.json"] = "[]",
            ["mud-rooms.json"] = "[]",
            ["world-npc-battles.json"] = "[]",
            ["world-npc-encounter-rules.json"] = "[]",
            ["world-triggers.json"] = "[]",
            ["resources.json"] = "[]",
            ["sects.json"] = "[]",
            ["shops.json"] = "[]",
            ["special-skills.json"] = "[]",
            ["items.json"] = "[]",
            ["equipment-random-affixes.json"] = "[]",
            ["buffs.json"] = "[]",
            ["talents.json"] = "[]",
            ["towers.json"] = "[]",
            ["cultivation-paths.json"] =
                """
                [
                  {
                    "id": "sample_path",
                    "name": "Sample Path",
                    "order": 1,
                    "speedModifier": 1.0
                  }
                ]
                """,
            ["cultivation-realms.json"] =
                """
                [
                  {
                    "id": "sample_realm",
                    "name": "Sample Realm",
                    "pathId": "sample_path",
                    "order": 1,
                    "breakthroughBaseChance": 1.0,
                    "baseMultiplier": 1.0,
                    "perRankIncrement": 0.1
                  }
                ]
                """,
            ["worldview.json"] =
                """
                {
                  "activeWorldview": "sample",
                  "worldviews": {
                    "sample": {
                      "id": "sample",
                      "name": "Sample Worldview",
                      "genre": "Test",
                      "features": ["jyx_core"]
                    }
                  }
                }
                """,
        };

        foreach (var (relativePath, content) in overrides)
        {
            files[relativePath] = content;
        }

        foreach (var (relativePath, content) in files)
        {
            var fullPath = Path.Combine(directoryPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
            var parentDirectory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(parentDirectory))
            {
                Directory.CreateDirectory(parentDirectory);
            }

            File.WriteAllText(fullPath, content);
        }

        return directoryPath;
    }
}
