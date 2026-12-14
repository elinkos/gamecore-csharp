using Game.Application;
using Game.Core.Affix;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;

namespace Game.Tests;

public sealed class BattleItemUseServiceTests
{
    [Fact]
    public void Use_ConsumesExactlyOneInventoryItemAfterSuccessfulBattleAction()
    {
        var item = CreateMpItem();
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var entry = state.Inventory.AddItem(item, 2);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], items: [item]));
        var battleUnit = new BattleUnit("hero", hero, team: 1, new GridPosition(0, 0), maxMp: 20, mp: 5);
        battleUnit.ActionGauge = 100;
        var battle = new BattleState(new BattleGrid(4, 4), [battleUnit]);
        var engine = new BattleEngine();
        engine.BeginAction(battle, battleUnit.Id);

        var result = session.BattleItemUseService.Use(engine, battle, battleUnit.Id, entry, battleUnit.Id);

        Assert.True(result.Success);
        Assert.Equal(15, battleUnit.Mp);
        Assert.Equal(1, entry.Quantity);
    }

    [Fact]
    public void Use_DoesNotConsumeOrMutateWhenTargetHasNoApplicableEffect()
    {
        var item = CreateMpItem();
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var entry = state.Inventory.AddItem(item, 2);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], items: [item]));
        var battleUnit = new BattleUnit("hero", hero, team: 1, new GridPosition(0, 0), maxMp: 20, mp: 20);
        battleUnit.ActionGauge = 100;
        var battle = new BattleState(new BattleGrid(4, 4), [battleUnit]);
        var engine = new BattleEngine();
        engine.BeginAction(battle, battleUnit.Id);

        var result = session.BattleItemUseService.Use(engine, battle, battleUnit.Id, entry, battleUnit.Id);

        Assert.False(result.Success);
        Assert.Equal(2, entry.Quantity);
        Assert.NotNull(battle.CurrentAction);
    }

    [Fact]
    public void Use_RejectsEntryThatIsNotOwnedBySessionInventory()
    {
        var item = CreateMpItem();
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var foreignInventory = new Inventory();
        var foreignEntry = foreignInventory.AddItem(item);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], items: [item]));
        var battleUnit = new BattleUnit("hero", hero, team: 1, new GridPosition(0, 0), maxMp: 20, mp: 5);
        battleUnit.ActionGauge = 100;
        var battle = new BattleState(new BattleGrid(4, 4), [battleUnit]);
        var engine = new BattleEngine();
        engine.BeginAction(battle, battleUnit.Id);

        var result = session.BattleItemUseService.Use(engine, battle, battleUnit.Id, foreignEntry, battleUnit.Id);

        Assert.False(result.Success);
        Assert.Equal("物品已不在背包中。", result.Message);
        Assert.Equal(5, battleUnit.Mp);
        Assert.NotNull(battle.CurrentAction);
    }

    // ---- 本批新增回归（审查后续收口①）：行动前钩子致死时物品不被扣除 ----

    [Fact]
    public void Use_PreservesItem_WhenActorDefeatedDuringBeforeItemUse()
    {
        var lethalTalent = new TalentDefinition
        {
            Id = "item_backlash",
            Name = "item_backlash",
            Affixes =
            [
                new HookAffix
                {
                    Timing = HookTiming.BeforeItemUse,
                    Effects =
                    [
                        new DamageBattleEffectDefinition(new SelfBattleTargetSelectorDefinition(), 500),
                    ],
                },
            ],
        };
        var item = new NormalItemDefinition
        {
            Id = "hp_pill",
            Name = "hp_pill",
            Type = ItemType.Consumable,
            UseEffects = [new AddHpItemUseEffectDefinition(50)],
        };
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "hero",
            stats: new Dictionary<StatType, int> { [StatType.MaxHp] = 100 },
            talents: [lethalTalent]);
        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        var entry = state.Inventory.AddItem(item, 2);
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], items: [item], talents: [lethalTalent]));
        var battleUnit = new BattleUnit("hero", hero, team: 1, new GridPosition(0, 0), maxHp: 100, hp: 60, maxMp: 20, mp: 10);
        battleUnit.ActionGauge = 100;
        var battle = new BattleState(new BattleGrid(4, 4), [battleUnit]);
        var engine = new BattleEngine();
        engine.BeginAction(battle, battleUnit.Id);

        var result = session.BattleItemUseService.Use(engine, battle, battleUnit.Id, entry, battleUnit.Id);

        // 行动前钩子致死：物品未使用（无 ItemUsed 事件）→ 背包不扣除；行动已收束。
        Assert.True(result.Success);
        Assert.False(battleUnit.IsAlive);
        Assert.Equal(2, entry.Quantity);
        Assert.DoesNotContain(result.Events, battleEvent => battleEvent.Kind == BattleEventKind.ItemUsed);
        Assert.Null(battle.CurrentAction);
    }

    private static NormalItemDefinition CreateMpItem() => new()
    {
        Id = "mp_pill",
        Name = "mp_pill",
        Type = ItemType.Consumable,
        UseEffects = [new AddMpItemUseEffectDefinition(10)],
    };
}
