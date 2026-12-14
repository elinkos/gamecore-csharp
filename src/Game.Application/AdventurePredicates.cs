using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

internal sealed class AdventurePredicates
{
    private readonly GameSession _session;

    public AdventurePredicates(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private AdventureState Adventure => _session.State.Adventure;

    [GamePredicate("in_round")]
    private bool InRound(int round) => Adventure.Round == round;

    [GamePredicate("not_in_round")]
    private bool NotInRound(int round) => Adventure.Round != round;

    [GamePredicate("zhoumu_greater_than")]
    private bool RoundAtLeast(int round) => Adventure.Round >= round;

    [GamePredicate("game_mode")]
    private bool GameMode(string modeId) => Adventure.IsDifficulty(modeId);

    [GamePredicate("in_menpai", "in_sect")]
    private bool InSect(string sectId) => Adventure.IsInSect(sectId);

    [GamePredicate("not_in_menpai", "not_in_sect")]
    private bool NotInSect(string sectId) => !Adventure.IsInSect(sectId);

    [GamePredicate("probability")]
    private bool Probability(int percentage)
    {
        if (percentage is < 0 or > 100)
        {
            throw new InvalidOperationException("Predicate 'probability' requires probability between 0 and 100.");
        }

        return _session.RandomService.Next(0, 100) < percentage;
    }

    [GamePredicate("daode_more_than")]
    private bool MoralityMoreThan(double threshold) => Adventure.Morality >= threshold;

    [GamePredicate("daode_less_than")]
    private bool MoralityLessThan(double threshold) => Adventure.Morality < threshold;

    [GamePredicate("haogan_more_than")]
    private bool FavorabilityMoreThan(params ExprValue[] args)
    {
        var (targetId, threshold) = BindFavorabilityPredicateArgs("haogan_more_than", args);
        return Adventure.GetFavorability(targetId) >= threshold;
    }

    [GamePredicate("haogan_less_than")]
    private bool FavorabilityLessThan(params ExprValue[] args)
    {
        var (targetId, threshold) = BindFavorabilityPredicateArgs("haogan_less_than", args);
        return Adventure.GetFavorability(targetId) < threshold;
    }

    [GamePredicate("rank")]
    private bool RankNoGreaterThan(double threshold) => Adventure.Rank != -1 && Adventure.Rank <= threshold;

    private static (string TargetId, int Threshold) BindFavorabilityPredicateArgs(
        string predicateName,
        IReadOnlyList<ExprValue> args)
    {
        return args.Count switch
        {
            1 => (
                AdventureState.DefaultFavorabilityTargetId,
                args[0].AsInt32($"Invocation '{predicateName}' argument 'threshold'")),
            2 => (
                args[0].AsString($"Invocation '{predicateName}' argument 'targetId'"),
                args[1].AsInt32($"Invocation '{predicateName}' argument 'threshold'")),
            _ => throw new InvalidOperationException(
                $"Invocation '{predicateName}' requires either 'threshold' or 'targetId, threshold'."),
        };
    }

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(AdventurePredicates).FullName!;
        binder
            .RegisterInt32Predicate(["in_round"], owner, nameof(InRound), "round", InRound)
            .RegisterInt32Predicate(["not_in_round"], owner, nameof(NotInRound), "round", NotInRound)
            .RegisterInt32Predicate(["zhoumu_greater_than"], owner, nameof(RoundAtLeast), "round", RoundAtLeast)
            .RegisterStringPredicate(["game_mode"], owner, nameof(GameMode), "modeId", GameMode)
            .RegisterStringPredicate(["in_menpai", "in_sect"], owner, nameof(InSect), "sectId", InSect)
            .RegisterStringPredicate(["not_in_menpai", "not_in_sect"], owner, nameof(NotInSect), "sectId", NotInSect)
            .RegisterInt32Predicate(["probability"], owner, nameof(Probability), "percentage", Probability)
            .RegisterNumberPredicate(["daode_more_than"], owner, nameof(MoralityMoreThan), "threshold", MoralityMoreThan)
            .RegisterNumberPredicate(["daode_less_than"], owner, nameof(MoralityLessThan), "threshold", MoralityLessThan)
            .RegisterVariadicAnyPredicate(["haogan_more_than"], owner, nameof(FavorabilityMoreThan), "args", FavorabilityMoreThan)
            .RegisterVariadicAnyPredicate(["haogan_less_than"], owner, nameof(FavorabilityLessThan), "args", FavorabilityLessThan)
            .RegisterNumberPredicate(["rank"], owner, nameof(RankNoGreaterThan), "threshold", RankNoGreaterThan);
    }
}
