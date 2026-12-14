namespace Game.Core.Definitions;

public enum InteractionFlowKind
{
    Map,
    Story,
    Shop,
    Chest,
    Battle,
    Placeholder,
}

public sealed record InteractionFlowDefinition
{
    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public string? Message { get; set; }
}

public static class InteractionFlowTypes
{
    public const string Map = "map";
    public const string Story = "story";
    public const string Shop = "shop";
    public const string Chest = "chest";
    public const string Battle = "battle";

    public static InteractionFlowKind ResolveKind(string? type) =>
        Normalize(type) switch
        {
            Map => InteractionFlowKind.Map,
            Story => InteractionFlowKind.Story,
            Shop => InteractionFlowKind.Shop,
            Chest => InteractionFlowKind.Chest,
            Battle => InteractionFlowKind.Battle,
            _ => InteractionFlowKind.Placeholder,
        };

    public static bool RequiresTarget(InteractionFlowKind kind) =>
        kind is InteractionFlowKind.Map
            or InteractionFlowKind.Story
            or InteractionFlowKind.Shop
            or InteractionFlowKind.Battle;

    public static string Normalize(string? type) =>
        string.IsNullOrWhiteSpace(type)
            ? ""
            : type.Trim().ToLowerInvariant();
}
