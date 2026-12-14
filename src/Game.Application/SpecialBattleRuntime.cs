using Game.Core.Definitions;

namespace Game.Application;

public sealed record CombatantSelectionRequest(
    string BattleId,
    IReadOnlySet<string> ForbiddenCharacterIds,
    string? Title = null)
{
    public IReadOnlySet<string> RequiredCharacterIds { get; init; } = EmptyRequiredCharacterIds;

    private static IReadOnlySet<string> EmptyRequiredCharacterIds { get; } =
        new HashSet<string>(StringComparer.Ordinal);
}

public abstract record SpecialBattleRequest(
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds)
{
    public string? RunId { get; init; }
}

public sealed record OrdinaryBattleRequest(
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds)
    : SpecialBattleRequest(BattleId, SelectedCharacterIds);

public sealed record GeneratedBattleRequest(
    BattleDefinition Battle,
    IReadOnlyList<string> SelectedCharacterIds)
    : SpecialBattleRequest(Battle.Id, SelectedCharacterIds);

public sealed record ArenaBattleRequest(
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds,
    int HardLevel)
    : SpecialBattleRequest(BattleId, SelectedCharacterIds);

public sealed record ZhenlongqijuBattleRequest(
    string BattleId,
    IReadOnlyList<string> SelectedCharacterIds,
    int Level)
    : SpecialBattleRequest(BattleId, SelectedCharacterIds);

public interface ISpecialBattleRuntimeHost
{
    ValueTask<IReadOnlyList<string>> SelectCombatantsAsync(
        CombatantSelectionRequest request,
        CancellationToken cancellationToken);

    ValueTask<bool> RunBattleAsync(
        SpecialBattleRequest request,
        CancellationToken cancellationToken);

    async ValueTask<string> RunBattleForOutcomeAsync(
        SpecialBattleRequest request,
        CancellationToken cancellationToken)
    {
        var isWin = await RunBattleAsync(request, cancellationToken);
        return isWin
            ? BattleResultProjectionOutcomes.Win
            : BattleResultProjectionOutcomes.Lose;
    }
}
