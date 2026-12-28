using System.Text.Json;
using Game.Application;
using Game.Content.Games;
using Game.Content.Loading;
using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Duel;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Xunit;

using Game.Foundation.Persistence;
using Game.Foundation.Serialization;

namespace Game.Tests;

/// <summary>
/// 第二个独立游戏包验收（roadmap Step 11）：
/// cardduel 包拥有自己的身份、内容清单、牌组内容与 presentation contract，
/// 复用共享内核（装载引擎/生命周期/存档 GameId 防护）而不修改第一游戏（xianwu）的规则分支。
/// </summary>
public sealed class SecondGamePackageTests : IDisposable
{
    private readonly string _root;

    public SecondGamePackageTests()
    {
        _root = Directory.CreateTempSubdirectory("iml-cardduel-package-").FullName;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private void WritePackage(IEnumerable<int>? cards = null)
    {
        WriteFile("content-package.json", JsonSerializer.Serialize(CardDuelGamePackage.Identity, GameJson.Default));
        WriteFile("cards.json", JsonSerializer.Serialize(
            new CardDuelDeckDefinition((cards ?? [2, 3, 5, 8, 13]).ToArray()),
            GameJson.Default));
    }

    private void WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private ContentLoadException LoadContentError() =>
        Assert.Throws<ContentLoadException>(
            () => CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root)));

    [Fact]
    public void Identity_IsDistinctFromFirstGame()
    {
        Assert.Equal("cardduel", CardDuelGamePackage.Identity.GameId);
        Assert.NotEqual(ContentPackageIdentity.Current.GameId, CardDuelGamePackage.Identity.GameId);
    }

    [Fact]
    public void LoadContent_UsesOwnManifestAndOwnPackageContainer()
    {
        WritePackage();
        var package = CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root));

        Assert.IsType<CardDuelContentPackage>(package);
        Assert.Equal("cardduel", package.Identity!.GameId);
        var deck = package.Deck;
        Assert.NotNull(deck);
        // 内容驱动的牌组构成来自第二包自己的 cards.json（与第一包 52 张标准牌不同）。
        Assert.Equal([2, 3, 5, 8, 13], deck!.Cards);
        Assert.Contains(package.LoadedSources, source => source.RelativePath == "cards.json");
    }

    [Fact]
    public void LoadContent_MissingOwnContent_IsRejected()
    {
        Directory.CreateDirectory(_root);
        WriteFile("content-package.json", JsonSerializer.Serialize(CardDuelGamePackage.Identity, GameJson.Default));

        // 第二包内容不完整（缺 cards.json）→ 装载被拒（独立内容是包的组成，不是可选项）。
        Assert.Throws<FileNotFoundException>(() => CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root)));
    }

    [Fact]
    public void LoadContent_WrongGameId_IsRejected()
    {
        WritePackage();
        WriteFile(
            "content-package.json",
            JsonSerializer.Serialize(
                CardDuelGamePackage.Identity with { GameId = "some_other_game" },
                GameJson.Default));

        var error = LoadContentError();

        Assert.Equal(ContentDiagnosticCodes.PackageIdentityMismatch, error.Code);
        Assert.Contains("some_other_game", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadContent_MissingIdentity_IsRejected()
    {
        WriteFile("cards.json", "{\"cards\": [2, 3, 5, 8, 13]}");

        var error = LoadContentError();

        Assert.Equal(ContentDiagnosticCodes.PackageIdentityMismatch, error.Code);
        Assert.Contains("content-package.json", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void LoadContent_NewerSchemaVersion_IsRejected()
    {
        WritePackage();
        WriteFile(
            "content-package.json",
            JsonSerializer.Serialize(
                CardDuelGamePackage.Identity with { ContentSchemaVersion = 2 },
                GameJson.Default));

        var error = LoadContentError();

        Assert.Equal(ContentDiagnosticCodes.PackageSchemaUnsupported, error.Code);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[1, 2, 3]")]
    public void LoadContent_DeckWithFewerThanFourCards_IsRejected(string cardsJson)
    {
        WriteFile("content-package.json", JsonSerializer.Serialize(CardDuelGamePackage.Identity, GameJson.Default));
        WriteFile("cards.json", $"{{ \"cards\": {cardsJson} }}");

        var error = LoadContentError();

        Assert.Equal(ContentDiagnosticCodes.ValidationFailed, error.Code);
        Assert.Contains("at least 4", error.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[0, 1, 2, 3]")]
    [InlineData("[1, 2, 3, 14]")]
    public void LoadContent_CardOutsideOneToThirteen_IsRejected(string cardsJson)
    {
        WriteFile("content-package.json", JsonSerializer.Serialize(CardDuelGamePackage.Identity, GameJson.Default));
        WriteFile("cards.json", $"{{ \"cards\": {cardsJson} }}");

        var error = LoadContentError();

        Assert.Equal(ContentDiagnosticCodes.ValidationFailed, error.Code);
        Assert.Contains("expected 1..13", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateActivity_MissingDeck_IsRejected()
    {
        Assert.Throws<ContentLoadException>(
            () => CardDuelGamePackage.CreateActivity(new ContentPackage()));
    }

    [Fact]
    public void CreateActivity_DoesNotBypassIdentityValidation()
    {
        var package = new CardDuelContentPackage
        {
            Identity = CardDuelGamePackage.Identity with { GameId = "some_other_game" },
            Deck = new CardDuelDeckDefinition([2, 3, 5, 8]),
        };

        var error = Assert.Throws<ContentLoadException>(
            () => CardDuelGamePackage.CreateActivity(package));

        Assert.Equal(ContentDiagnosticCodes.PackageIdentityMismatch, error.Code);
    }

    [Fact]
    public void CreateActivity_DoesNotBypassDeckValidation()
    {
        var package = new CardDuelContentPackage
        {
            Identity = CardDuelGamePackage.Identity,
            Deck = new CardDuelDeckDefinition([]),
        };

        var error = Assert.Throws<ContentLoadException>(
            () => CardDuelGamePackage.CreateActivity(package));

        Assert.Equal(ContentDiagnosticCodes.ValidationFailed, error.Code);
        Assert.Contains("at least 4", error.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Gameplay_RunsOnSecondPackageContent_ThroughLifecycleContract()
    {
        WritePackage(cards: Enumerable.Repeat(2, 20));
        var package = CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root));

        // 第二包玩法入口 + presentation contract（投影）。
        var activity = CardDuelGamePackage.CreateActivity(
            package,
            new DeterministicRandomService(31),
            activityId: "cardduel_run_1");
        Assert.IsAssignableFrom<IGameplayResultProjection<CardDuelResult?>>(activity);

        activity.Start();
        var state = activity.State!;
        // 牌组由第二包内容驱动：剩余牌库 + 双方手牌 = cards.json 声明的全部卡面。
        var allCards = state.Deck.Concat(state.PlayerHand).Concat(state.DealerHand).OrderBy(card => card).ToArray();
        Assert.Equal(
            package.Deck!.Cards.OrderBy(card => card).ToArray(),
            allCards);

        activity.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));

        Assert.Equal(GameplayActivityPhase.Completed, activity.Phase);
        var projection = activity.ProjectResult();
        Assert.NotNull(projection);
        Assert.Contains(projection!.Events, @event => @event.Kind == CardDuelEvent.Resolved);
    }

    [Fact]
    public void FourCardPackage_StandIsRejectedWithoutPartialState()
    {
        WritePackage(cards: [2, 2, 2, 2]);
        var package = CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root));
        var activity = CardDuelGamePackage.CreateActivity(
            package,
            new DeterministicRandomService(3),
            activityId: "cardduel_four_card_run");
        activity.Start();

        var state = activity.State!;
        var dealerHandBefore = state.DealerHand.ToArray();
        var eventsBefore = state.Events.ToArray();

        var result = activity.Dispatch(new CardDuelCommand(CardDuelCommand.Stand));

        Assert.False(result.Accepted);
        Assert.Equal(CardDuelActivity.RejectionDeckExhausted, result.RejectionCode);
        Assert.Equal(dealerHandBefore, state.DealerHand);
        Assert.Equal(eventsBefore, state.Events);
        Assert.Equal(CardDuelPhase.PlayerTurn, state.Phase);
        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
    }

    [Fact]
    public void SaveNamespaces_AreMutuallyExclusiveThroughRealSessions()
    {
        WritePackage(cards: Enumerable.Repeat(2, 20));
        var package = CardDuelGamePackage.LoadContent(new FileSystemContentSource(_root));
        var repository = TestContentFactory.CreateRepository();

        var cardDuelSession = new GameSession(
            new GameState(),
            repository,
            contentPackageIdentity: CardDuelGamePackage.Identity,
            randomService: new DeterministicRandomService(23));
        cardDuelSession.CardDuelService.StartDuelWithActivity(
            CardDuelGamePackage.CreateActivity(package, new DeterministicRandomService(23), "cardduel_save_run"));
        var cardDuelSave = cardDuelSession.SaveGameService.CreateSave();
        Assert.Equal(CardDuelGamePackage.Identity.GameId, cardDuelSave.GameId);

        var xianwuSession = new GameSession(
            new GameState(),
            repository,
            randomService: new DeterministicRandomService(23));
        var xianwuSave = xianwuSession.SaveGameService.CreateSave();
        Assert.Equal(ContentPackageIdentity.Current.GameId, xianwuSave.GameId);

        // 第二包（cardduel）的存档不能装入第一游戏（xianwu）。
        var secondIntoFirst = Assert.Throws<SaveMigrationException>(
            () => xianwuSession.SaveGameService.LoadSave(cardDuelSave));
        Assert.Equal(SaveDiagnosticCodes.GameIdMismatch, secondIntoFirst.Code);
        Assert.Contains("cardduel", secondIntoFirst.Message, StringComparison.Ordinal);

        // 第一游戏（xianwu）的存档不能装入第二包。
        var firstIntoSecond = Assert.Throws<SaveMigrationException>(
            () => cardDuelSession.SaveGameService.LoadSave(xianwuSave));
        Assert.Equal(SaveDiagnosticCodes.GameIdMismatch, firstIntoSecond.Code);
        Assert.Contains("xianwu", firstIntoSecond.Message, StringComparison.Ordinal);

        // 各自的存档在自己包的命名空间内校验通过。
        var reloadedCardDuel = new GameSession(
            new GameState(),
            repository,
            contentPackageIdentity: CardDuelGamePackage.Identity,
            randomService: new DeterministicRandomService(23));
        reloadedCardDuel.SaveGameService.LoadSave(cardDuelSave);
        Assert.Equal(CardDuelGamePackage.Identity.GameId, reloadedCardDuel.GameId);
        Assert.NotNull(reloadedCardDuel.State.CardDuel);
    }

    [Fact]
    public void FirstGameRules_AreUnaffectedBySecondPackage()
    {
        // 第二包不触碰第一游戏的规则分支：第一游戏回归由既有全量套件保证；
        // 此处锚定第一游戏的核心分支行为未随第二包引入而改变。
        var session = CreateXianwuBattleSession();
        var activity = new Game.Application.BattleGameplayActivity(
            session.BattleService,
            new BattleEngine(),
            new OrdinaryBattleRequest("battle_outbox", ["hero"]),
            activityId: "xianwu_battle_run");
        activity.Start();

        Assert.Equal(GameplayActivityPhase.Running, activity.Phase);
        Assert.Equal(GameplayActivitySavePolicy.CannotSave, activity.Query().SavePolicy);
        Assert.Equal("xianwu", ContentPackageIdentity.Current.GameId);
        Assert.Equal(ContentPackageIdentity.Current.GameId, session.GameId);
    }

    private static Game.Application.GameSession CreateXianwuBattleSession()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero");
        var enemyDefinition = TestContentFactory.CreateCharacterDefinition("enemy", level: 3);
        var battle = new Game.Core.Definitions.BattleDefinition
        {
            Id = "battle_outbox",
            Name = "Outbox Battle",
            MapId = "test_map",
            Participants =
            [
                new Game.Core.Definitions.BattleParticipantDefinition
                {
                    Team = 1,
                    PartyIndex = 0,
                    UnitId = "hero",
                    Position = new Game.Core.Model.GridPosition(0, 0),
                },
            ],
        };
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition, enemyDefinition],
            battles: [battle]);
        var state = new Game.Core.Model.GameState();
        state.Adventure.SetWorldviewId("xianwu");
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        state.Adventure.SetRound(2);
        return new Game.Application.GameSession(
            state,
            repository,
            config: new Game.Core.Model.GameConfig
            {
                BattleGoldDropChance = 0d,
                OrdinaryBattleDropChance = 0d,
            });
    }
}
