using System.Text.Json.Serialization;

namespace Game.Core.Definitions;

public sealed record BattleEncounterDefinition
{
    public required string Id { get; set; }

    public string? Name { get; set; }

    public required string BattleId { get; set; }

    public BattleEncounterDeploymentDefinition Deployment { get; set; } = new();

    public IReadOnlyList<BattleResultProjectionDefinition> ResultProjections { get; set; } = [];

    public static BattleEncounterDefinition FromBattle(BattleDefinition battle)
    {
        ArgumentNullException.ThrowIfNull(battle);

        return new BattleEncounterDefinition
        {
            Id = battle.Id,
            Name = battle.Name,
            BattleId = battle.Id,
        };
    }
}

public sealed record BattleEncounterDeploymentDefinition
{
    public bool AllowSelection { get; set; } = true;

    public IReadOnlyList<string> RequiredCharacterIds { get; set; } = [];
}

public sealed record BattleResultProjectionDefinition
{
    public required string Outcome { get; set; }

    public InteractionFlowDefinition? Flow { get; set; }

    public string? JournalLog { get; set; }

    public IReadOnlyList<BattleResultProjectionEffectDefinition> Effects { get; set; } = [];
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(BattleResultCurrencyEffectDefinition), "currency")]
[JsonDerivedType(typeof(BattleResultItemEffectDefinition), "item")]
[JsonDerivedType(typeof(BattleResultSetStoryFlagEffectDefinition), "set_flag")]
[JsonDerivedType(typeof(BattleResultClearStoryFlagEffectDefinition), "clear_flag")]
public abstract record BattleResultProjectionEffectDefinition;

public sealed record BattleResultCurrencyEffectDefinition : BattleResultProjectionEffectDefinition
{
    public string Currency { get; set; } = BattleResultProjectionCurrencies.Silver;

    public int Amount { get; set; }

    public bool ClampSpendToAvailable { get; set; }
}

public sealed record BattleResultItemEffectDefinition : BattleResultProjectionEffectDefinition
{
    public required string ItemId { get; set; }

    public int Quantity { get; set; } = 1;
}

public sealed record BattleResultSetStoryFlagEffectDefinition : BattleResultProjectionEffectDefinition
{
    public required string Flag { get; set; }
}

public sealed record BattleResultClearStoryFlagEffectDefinition : BattleResultProjectionEffectDefinition
{
    public required string Flag { get; set; }
}

public static class BattleResultProjectionOutcomes
{
    public const string Win = "win";
    public const string Lose = "lose";
    public const string Timeout = "timeout";
    public const string Retreat = "retreat";

    public static string Normalize(string? outcome) =>
        string.IsNullOrWhiteSpace(outcome)
            ? ""
            : outcome.Trim().ToLowerInvariant();

    public static bool IsKnown(string? outcome) =>
        Normalize(outcome) is Win or Lose or Timeout or Retreat;
}

public static class BattleResultProjectionCurrencies
{
    public const string Silver = "silver";
    public const string Gold = "gold";

    public static string Normalize(string? currency) =>
        string.IsNullOrWhiteSpace(currency)
            ? ""
            : currency.Trim().ToLowerInvariant();

    public static bool IsKnown(string? currency) =>
        Normalize(currency) is Silver or Gold;
}
