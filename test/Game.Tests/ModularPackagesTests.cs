using Game.Foundation.Engine;
using Game.Foundation.Hosting.Persistence;
using Game.Foundation.Hosting.Runtime;
using Game.Foundation.Runtime;
using Game.Modules.Cards;
using Game.Modules.Economy;
using Game.Modules.Quests;
using Game.Modules.TurnQueue;
using Xunit;

namespace Game.Tests;

/// <summary>
/// 验证三个纯净可选业务模块（Economy / Quests / Cards + TurnQueue）及其组合成完整可玩回合制卡牌切片的存读往返。
/// 零 Game.Core、零 StoryDsl.Runtime、零仙侠字段。
/// </summary>
public sealed class ModularPackagesTests
{
    [Fact]
    public void Economy_AtomicTransaction_StackLimits_AndDeterministicLootRoll()
    {
        var rngA = new DeterministicRandomService(seed: 42);
        var rngB = new DeterministicRandomService(seed: 42);
        var table = new LootTableDefinition(
            "chest_common",
            [
                new LootEntry("potion", Weight: 70, MinQuantity: 1, MaxQuantity: 2),
                new LootEntry("relic", Weight: 30, MinQuantity: 1, MaxQuantity: 1),
            ],
            RollCount: 4,
            Guaranteed: [new ItemDelta("coin_pouch", 1)]);

        var rollA = EconomySystem.RollLoot(table, rngA);
        var rollB = EconomySystem.RollLoot(table, rngB);
        Assert.Equal(rollA, rollB);
        Assert.Contains(rollA, static d => d.ItemId == "coin_pouch" && d.Amount == 1);

        var econ = new EconomySystem(
            itemSpecs: [new ItemSpec("potion", MaxStack: 3)],
            initialCurrencies: new Dictionary<string, long> { ["gold"] = 100 },
            initialItems: new Dictionary<string, int> { ["potion"] = 1 },
            maxDistinctItems: 2);

        // 预检失败必须零副作用
        var fail = econ.ExecuteTransaction(new AtomicTransactionPlan(
            Currencies: [new CurrencyDelta("gold", -50)],
            Items: [new ItemDelta("potion", 5)]));
        Assert.False(fail.Success);
        Assert.Equal("stack_limit_exceeded", fail.ErrorCode);
        Assert.Equal(100, econ.GetBalance("gold"));
        Assert.Equal(1, econ.GetItemCount("potion"));

        // 余额不足必须零副作用
        var noGold = econ.ExecuteTransaction(new AtomicTransactionPlan(
            Currencies: [new CurrencyDelta("gold", -120)],
            Items: [new ItemDelta("gem", 1)]));
        Assert.False(noGold.Success);
        Assert.Equal("insufficient_currency", noGold.ErrorCode);
        Assert.Equal(0, econ.GetItemCount("gem"));

        // 成功交易原子提交
        var ok = econ.ExecuteTransaction(new AtomicTransactionPlan(
            Currencies: [new CurrencyDelta("gold", -40)],
            Items: [new ItemDelta("potion", 2), new ItemDelta("gem", 1)]));
        Assert.True(ok.Success);
        Assert.Equal(60, econ.GetBalance("gold"));
        Assert.Equal(3, econ.GetItemCount("potion"));
        Assert.Equal(1, econ.GetItemCount("gem"));

        // 超出 distinct item 上限拒绝
        var full = econ.AddItem("scroll", 1);
        Assert.False(full.Success);
        Assert.Equal("inventory_full", full.ErrorCode);
    }

    [Fact]
    public void Quests_Prerequisites_EventProgress_ClaimUnlock_AndCycleGuard()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new QuestTracker([
                new QuestDefinition("a", "A", [], PrerequisiteQuestIds: ["b"]),
                new QuestDefinition("b", "B", [], PrerequisiteQuestIds: ["a"]),
            ]));

        var tracker = new QuestTracker([
            new QuestDefinition(
                "intro",
                "Play Cards",
                [new QuestObjectiveDefinition("play_2", "card_played", TargetCount: 2)]),
            new QuestDefinition(
                "win_run",
                "Follow Up",
                [new QuestObjectiveDefinition("win_1", "battle_won", TargetCount: 1)],
                PrerequisiteQuestIds: ["intro"]),
        ]);

        Assert.Equal(QuestStatus.Active, tracker.GetStatus("intro"));
        Assert.Equal(QuestStatus.Locked, tracker.GetStatus("win_run"));

        Assert.Equal(1, tracker.RecordEvent("card_played", 1));
        Assert.Equal(1, tracker.GetObjectiveProgress("intro", "play_2"));
        Assert.Equal(QuestStatus.Active, tracker.GetStatus("intro"));

        Assert.Equal(1, tracker.RecordEvent("card_played", 3));
        Assert.Equal(2, tracker.GetObjectiveProgress("intro", "play_2"));
        Assert.Equal(QuestStatus.ReadyToClaim, tracker.GetStatus("intro"));

        Assert.True(tracker.TryClaim("intro"));
        Assert.Equal(QuestStatus.Completed, tracker.GetStatus("intro"));
        Assert.Equal(QuestStatus.Active, tracker.GetStatus("win_run"));
    }

    [Fact]
    public void CardsAndTurnQueue_ComposeWithEconomyAndQuests_EndToEndSaveRestore()
    {
        var storage = new InMemoryPersistenceStorage();
        var rng = new DeterministicRandomService(seed: 7);

        ModularGameRuntime CreateGame() =>
            new ModularRuntimeBuilder("card-roguelite-demo")
                .WithRandom(rng)
                .AddCapability(new EconomyCapability(
                    initialCurrencies: new Dictionary<string, long> { ["gold"] = 50 }))
                .AddCapability(new QuestsCapability([
                    new QuestDefinition(
                        "q_play_two",
                        "打出两张牌",
                        [new QuestObjectiveDefinition("c", "card.played", TargetCount: 2)]),
                ]))
                .AddCapability(new CardsCapability(
                    initialDeck: ["strike", "strike", "defend", "spark"],
                    maxHandSize: 3,
                    autoReshuffle: true))
                .AddCapability(new TurnQueueCapability(
                    phases: ["draw", "main", "end"],
                    defaultMaxAp: 3))
                .Build();

        using var host = new ModularRuntimeHost(storage, CreateGame);
        var rt = host.StartNew();

        var econ = rt.GetService<EconomySystem>();
        var quests = rt.GetService<QuestTracker>();
        var deck = rt.GetService<DeckController>();
        var turns = rt.GetService<TurnQueueController>();

        turns.AddActor("enemy", initiative: 5, maxActionPoints: 2);
        turns.AddActor("hero", initiative: 10, maxActionPoints: 3);
        turns.Start();
        Assert.Equal("hero", turns.CurrentActorId);
        Assert.Equal("draw", turns.CurrentPhase);

        deck.Shuffle(rt.Context.Random);
        var drawn = deck.Draw(3, rt.Context.Random);
        Assert.Equal(3, drawn.Count);
        Assert.Equal(3, deck.HandCount);
        Assert.False(turns.AdvancePhase()); // draw -> main
        Assert.Equal("main", turns.CurrentPhase);

        Assert.True(turns.TrySpendActionPoints(1));
        Assert.True(deck.Play(drawn[0].Id, CardZone.Discard));
        quests.RecordEvent("card.played", 1);
        Assert.True(turns.TrySpendActionPoints(1));
        Assert.True(deck.Play(drawn[1].Id, CardZone.Exhaust));
        quests.RecordEvent("card.played", 1);
        Assert.Equal(QuestStatus.ReadyToClaim, quests.GetStatus("q_play_two"));
        Assert.True(quests.TryClaim("q_play_two"));
        Assert.True(econ.GrantCurrency("gold", 25).Success);

        // 存档并重启宿主恢复
        host.SaveSlot(1);
        using var restoredHost = new ModularRuntimeHost(storage, CreateGame);
        var r2 = restoredHost.LoadSlot(1);

        Assert.Equal(75, r2.GetService<EconomySystem>().GetBalance("gold"));
        Assert.Equal(QuestStatus.Completed, r2.GetService<QuestTracker>().GetStatus("q_play_two"));
        Assert.Equal(1, r2.GetService<DeckController>().HandCount);
        Assert.Equal(1, r2.GetService<DeckController>().DiscardCount);
        Assert.Equal(1, r2.GetService<DeckController>().ExhaustCount);
        Assert.Equal("hero", r2.GetService<TurnQueueController>().CurrentActorId);
        Assert.Equal(1, r2.GetService<TurnQueueController>().GetActionPoints());

        // 验证抽空牌库后自动重洗弃牌堆（手牌上限 3，当前手牌 1，抽 2 时从抽牌堆拿 1 张并重洗弃牌堆拿 1 张）
        Assert.Equal(2, r2.GetService<DeckController>().Draw(2, new DeterministicRandomService(9)).Count);
        Assert.Equal(3, r2.GetService<DeckController>().HandCount);
        Assert.Equal(0, r2.GetService<DeckController>().DiscardCount);

        // 推进至敌方回合与第 2 轮
        Assert.False(r2.GetService<TurnQueueController>().AdvancePhase()); // main -> end
        Assert.True(r2.GetService<TurnQueueController>().AdvancePhase());  // end -> enemy
        Assert.Equal("enemy", r2.GetService<TurnQueueController>().CurrentActorId);
        r2.GetService<TurnQueueController>().EndTurn();
        Assert.Equal(2, r2.GetService<TurnQueueController>().Round);
        Assert.Equal("hero", r2.GetService<TurnQueueController>().CurrentActorId);
        Assert.Equal(3, r2.GetService<TurnQueueController>().GetActionPoints());
    }

    [Fact]
    public void PostAuditRegressions_ModulesAndHostEdgeCases()
    {
        // 1. Economy: 净额预检与顺序无关（背包上限 1 时 [+new, -old] 同样成功）
        var econ = new EconomySystem(
            initialItems: new Dictionary<string, int> { ["old_item"] = 1 },
            maxDistinctItems: 1);
        var swap = econ.ExecuteTransaction(new AtomicTransactionPlan(
            Items: [new ItemDelta("new_item", 1), new ItemDelta("old_item", -1)]));
        Assert.True(swap.Success);
        Assert.Equal(0, econ.GetItemCount("old_item"));
        Assert.Equal(1, econ.GetItemCount("new_item"));

        // 2. Economy: RollLoot 支持 MaxQuantity == int.MaxValue 不溢出
        var loot = EconomySystem.RollLoot(
            new LootTableDefinition("huge", [new LootEntry("dust", Weight: 1, MinQuantity: int.MaxValue - 1, MaxQuantity: int.MaxValue)], RollCount: 1),
            new DeterministicRandomService(seed: 123));
        Assert.Single(loot);
        Assert.InRange(loot[0].Amount, int.MaxValue - 1, int.MaxValue);

        // 3. Economy: Restore 拒绝 Trim 后重复键
        Assert.Throws<InvalidDataException>(() =>
            econ.Restore(new EconomySnapshot(
                new Dictionary<string, long> { ["gold"] = 10, [" gold "] = 20 },
                new Dictionary<string, int>())));

        // 4. Quests: RecordEvent 回调重入 TryFail 后不被覆盖回 ReadyToClaim；Restore 不广播事件且拦空白目标键
        using (var rt = new ModularRuntimeBuilder("quest-reentry")
                   .AddCapability(new QuestsCapability([
                       new QuestDefinition("q1", "Q1", [new QuestObjectiveDefinition("o1", "hit", TargetCount: 1)]),
                       new QuestDefinition("q2", "Q2", [new QuestObjectiveDefinition("o2", "go", TargetCount: 1)], PrerequisiteQuestIds: ["q1"]),
                   ]))
                   .Build())
        {
            var q = rt.GetService<QuestTracker>();
            var statusEvents = 0;
            rt.Context.Events.Subscribe<QuestProgressChangedEvent>(
                QuestTracker.ProgressChangedTopic,
                _ => q.TryFail("q1"));
            rt.Context.Events.Subscribe<QuestStatusChangedEvent>(
                QuestTracker.StatusChangedTopic,
                _ => statusEvents++);

            q.RecordEvent("hit", 1);
            Assert.Equal(QuestStatus.Failed, q.GetStatus("q1"));

            statusEvents = 0;
            q.Restore(new QuestsSnapshot([new QuestProgressRecord("q1", QuestStatus.Completed, new Dictionary<string, int>())]));
            Assert.Equal(QuestStatus.Active, q.GetStatus("q2"));
            Assert.Equal(0, statusEvents);

            Assert.Throws<InvalidDataException>(() =>
                q.Restore(new QuestsSnapshot([
                    new QuestProgressRecord("q1", QuestStatus.Active, new Dictionary<string, int> { ["  "] = 1 }),
                ])));
        }

        // 5. TurnQueue: RemoveActor 移除当前行动者（索引 0 与 >0）不崩溃且推进到下一角色/下一轮；Restore 校验严格
        var tq = new TurnQueueController(["main"], defaultMaxAp: 2);
        tq.AddActor("a", initiative: 30);
        tq.AddActor("b", initiative: 20);
        tq.AddActor("c", initiative: 10);
        tq.Start();
        Assert.Equal("a", tq.CurrentActorId);
        Assert.True(tq.RemoveActor("a")); // index 0
        Assert.Equal("b", tq.CurrentActorId);
        Assert.True(tq.AdvancePhase()); // b ends turn -> c
        Assert.Equal("c", tq.CurrentActorId);
        Assert.True(tq.RemoveActor("c")); // index > 0 at tail -> round 2, b
        Assert.Equal(2, tq.Round);
        Assert.Equal("b", tq.CurrentActorId);
        Assert.True(tq.SetActorAlive("b", false));
        Assert.Throws<InvalidDataException>(() =>
            tq.Restore(new TurnQueueSnapshot(true, 1, 0, 0, [], [new TurnActorState("b", 1, 1, 1)])));
        Assert.Throws<InvalidDataException>(() =>
            tq.Restore(new TurnQueueSnapshot(true, 1, 0, 0, ["b", "b"], [new TurnActorState("b", 1, 1, 1)])));

        // 6. PortableDefault 枚举字符串线格式验证（CardZone / QuestStatus）
        var deckJson = System.Text.Json.JsonSerializer.Serialize(
            new DeckSnapshot(2, [new CardInstance(1, "strike")], [], [], []),
            CardsJsonContext.PortableDefault.DeckSnapshot);
        Assert.Contains("\"Draw\"", deckJson, StringComparison.Ordinal);
        var questJson = System.Text.Json.JsonSerializer.Serialize(
            new QuestsSnapshot([new QuestProgressRecord("q1", QuestStatus.ReadyToClaim, new Dictionary<string, int>())]),
            QuestsJsonContext.PortableDefault.QuestsSnapshot);
        Assert.Contains("\"ReadyToClaim\"", questJson, StringComparison.Ordinal);

        // 7. ModularRuntimeHost: FormatInvalid 分类、捕获 InvalidOperationException、拒绝 "."/".."、Dispose 后抛异常
        var storage = new InMemoryPersistenceStorage();
        using (var host = new ModularRuntimeHost(
                   storage,
                   () => new ModularRuntimeBuilder("host-audit")
                       .AddCapability(new CardsCapability())
                       .Build()))
        {
            Assert.Throws<ArgumentException>(() => host.SaveNamed(".."));
            Assert.Throws<ArgumentException>(() => host.SaveNamed("."));

            storage.WriteAllText("saves/slot-1.json", """{"format":"wrong.v0","version":1,"gameId":"host-audit","savedAtUtc":"2026-12-15T00:00:00Z","sections":{}}""");
            Assert.False(host.TryLoadSlot(1, out _, out var badFormatReason, out _));
            Assert.Equal(ModularLoadFailureReason.InvalidFormat, badFormatReason);

            storage.WriteAllText("saves/slot-2.json", """{"format":"modular-game.v1","version":1,"gameId":"host-audit","savedAtUtc":"2026-12-15T00:00:00Z","sections":{"core.extensions":{"version":1,"data":{"entries":{"":"oops"}}}}}""");
            Assert.False(host.TryLoadSlot(2, out _, out var badOpReason, out _));
            Assert.Equal(ModularLoadFailureReason.InvalidFormat, badOpReason);
        }

        using var disposedHost = new ModularRuntimeHost(storage, () => new ModularRuntimeBuilder("host-disp").Build());
        disposedHost.Dispose();
        Assert.Throws<ObjectDisposedException>(() => disposedHost.HasSlot(1));
        Assert.Throws<ObjectDisposedException>(() => disposedHost.DeleteSlot(1));
    }
}
