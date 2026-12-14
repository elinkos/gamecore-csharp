namespace Game.Core.Definitions;

public sealed record ShopDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public string? Music { get; set; }

    public string? Background { get; set; }

    public IReadOnlyList<ShopProductDefinition> Products { get; set; } = [];
}

public sealed record ShopProductDefinition
{
    public required string ContentId { get; set; }

    public int? PurchaseLimit { get; set; }

    public int? Price { get; set; }

    public int? PremiumPrice { get; set; }
}
