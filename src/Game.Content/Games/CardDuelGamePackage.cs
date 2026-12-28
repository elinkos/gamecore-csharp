using Game.Foundation.Abstractions;
using Game.Core.Duel;
using Game.Core.Persistence;
using Game.Content.Loading;

namespace Game.Content.Games;

/// <summary>
/// 第二游戏包（cardduel）的包容器：只承载第二包自己的内容条目。
/// 共享的 <see cref="ContentPackage"/> 不再为单个游戏包添加字段（roadmap Step 11 后续）。
/// </summary>
public sealed class CardDuelContentPackage : ContentPackage
{
    /// <summary>内容驱动的卡牌对决牌组构成（cards.json）。</summary>
    public CardDuelDeckDefinition? Deck { get; set; }
}

/// <summary>
/// 第二游戏包（roadmap Step 11）：「卡牌对决」作为独立游戏包的最小验证。
/// 与第一游戏包（xianwu）共享装载引擎、生命周期 contract 与存档 GameId 防护，
/// 但拥有自己的身份、内容清单、牌组内容与 presentation contract。
/// </summary>
public static class CardDuelGamePackage
{
    public const string CardsFileName = "cards.json";

    /// <summary>第二包身份：GameId 与第一游戏（xianwu）不同，存档命名空间互不相通。</summary>
    public static ContentPackageIdentity Identity { get; } = new(
        GameId: "cardduel",
        PackageVersion: "1.0.0",
        ContentSchemaVersion: 1,
        Dependencies: []);

    /// <summary>第二包内容清单：只有牌组构成内容（复用 ContentPackageReader 装载引擎）。</summary>
    public static IReadOnlyList<ContentPackageEntry> ContentEntries { get; } =
    [
        new ContentPackageEntryObject<CardDuelDeckDefinition>(
            CardsFileName,
            static (package, value) => AsCardDuelPackage(package).Deck = value),
    ];

    /// <summary>装载第二包内容（同一 ContentPackageReader，独立清单与独立包容器）。</summary>
    public static CardDuelContentPackage LoadContent(IContentSource source)
    {
        var package = ContentPackageReader.Read(source, ContentEntries, new CardDuelContentPackage());
        ValidateIdentity(package);
        ValidateDeck(package.Deck);
        return package;
    }

    /// <summary>
    /// 玩法入口：从第二包内容构建卡牌对决活动（内容驱动牌组）。
    /// presentation contract 由 <see cref="CardDuelActivity"/> 的
    /// <c>IGameplayResultProjection&lt;CardDuelResult?&gt;</c> 承担。
    /// </summary>
    public static CardDuelActivity CreateActivity(
        ContentPackage package,
        IRandomService? random = null,
        string? activityId = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        var cardDuelPackage = package as CardDuelContentPackage
            ?? throw new ContentLoadException(
                ContentDiagnosticCodes.ValidationFailed,
                "Card duel content package is missing its deck definition (cards.json).");

        // CreateActivity 是公开入口，不能绕过 LoadContent 的身份/牌组校验。
        ValidateIdentity(cardDuelPackage);
        ValidateDeck(cardDuelPackage.Deck);
        var cards = cardDuelPackage.Deck!.Cards;

        return new CardDuelActivity(
            random,
            activityId,
            deckCards: cards);
    }

    private static CardDuelContentPackage AsCardDuelPackage(ContentPackage package) =>
        package as CardDuelContentPackage
        ?? throw new ContentLoadException(ContentDiagnosticCodes.ValidationFailed, 
            "Card duel content entries require a CardDuelContentPackage container.");

    private static void ValidateIdentity(CardDuelContentPackage package)
    {
        var identity = package.Identity;
        if (identity is null)
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.PackageIdentityMismatch,
                $"Card duel content package is missing '{ContentPackageLayout.IdentityFileName}'; " +
                $"gameId '{Identity.GameId}' is required.");
        }

        if (!string.Equals(identity.GameId, Identity.GameId, StringComparison.Ordinal))
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.PackageIdentityMismatch,
                $"Content package gameId '{identity.GameId}' does not match card duel game " +
                $"'{Identity.GameId}'.");
        }

        if (identity.ContentSchemaVersion > Identity.ContentSchemaVersion)
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.PackageSchemaUnsupported,
                $"Card duel content package schema version {identity.ContentSchemaVersion} is newer than " +
                $"the supported version {Identity.ContentSchemaVersion}.");
        }
    }

    private static void ValidateDeck(CardDuelDeckDefinition? deck)
    {
        var cards = deck?.Cards;
        if (cards is null || cards.Count < 4)
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.ValidationFailed,
                "Card duel deck must contain at least 4 cards.");
        }

        for (var index = 0; index < cards.Count; index++)
        {
            var card = cards[index];
            if (card < 1 || card > CardDuelRules.MaxCardValue)
            {
                throw new ContentLoadException(
                    ContentDiagnosticCodes.ValidationFailed,
                    $"Card duel deck card at index {index} has value {card}; " +
                    $"expected 1..{CardDuelRules.MaxCardValue}.");
            }
        }
    }
}
