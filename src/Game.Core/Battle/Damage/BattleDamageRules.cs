namespace Game.Core.Battle;

public static class BattleDamageRules
{
    public const double FriendlyFireDamageMultiplier = 0.25d;
    public const double GuardDamageMultiplier = 0.5d;

    public static double GetSkillDamageMultiplier(BattleUnit source, BattleUnit target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        if (string.Equals(source.Id, target.Id, StringComparison.Ordinal))
        {
            return 0d;
        }

        var multiplier = source.Team == target.Team
            ? FriendlyFireDamageMultiplier
            : 1d;
        if (target.IsGuarding)
        {
            multiplier *= GuardDamageMultiplier;
        }

        return multiplier;
    }
}
