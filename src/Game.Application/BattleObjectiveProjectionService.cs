using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;

namespace Game.Application;

public sealed record BattleObjectiveView(IReadOnlyList<string> Lines)
{
    public bool HasContent => Lines.Count > 0;

    public string Summary => string.Join(" | ", Lines);
}

public static class BattleObjectiveProjectionService
{
    public static BattleObjectiveView Create(
        BattleDefinition? battle,
        BattleState state,
        int playerTeam,
        IContentRepository contentRepository)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(contentRepository);

        if (battle is null)
        {
            return new BattleObjectiveView([]);
        }

        var lines = new List<string>();
        AddConditionGroup(lines, "胜利", battle.Completion.WinConditions, playerTeam, contentRepository);
        AddConditionGroup(lines, "失败", battle.Completion.LoseConditions, playerTeam, contentRepository);

        if (battle.Completion.MaxActionCount is { } maxActionCount)
        {
            var remainingActions = Math.Max(maxActionCount - state.ActionSerial, 0);
            lines.Add($"回合限制：{remainingActions}/{maxActionCount}");
        }

        return new BattleObjectiveView(lines);
    }

    private static void AddConditionGroup(
        List<string> lines,
        string prefix,
        IReadOnlyList<BattleCompletionConditionDefinition> conditions,
        int playerTeam,
        IContentRepository contentRepository)
    {
        if (conditions.Count == 0)
        {
            return;
        }

        var items = conditions
            .Select(condition => FormatCondition(condition, playerTeam, contentRepository))
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToArray();
        if (items.Length == 0)
        {
            return;
        }

        lines.Add($"{prefix}：{string.Join("，", items)}");
    }

    public static string FormatCondition(
        BattleCompletionConditionDefinition condition,
        int playerTeam,
        IContentRepository contentRepository)
    {
        var kind = BattleCompletionConditionKinds.Normalize(condition.Kind);
        return kind switch
        {
            BattleCompletionConditionKinds.AllEnemiesDefeated => "击败所有敌人",
            BattleCompletionConditionKinds.PlayerTeamDefeated => "我方全灭",
            BattleCompletionConditionKinds.TeamDefeated when condition.Team is { } team =>
                $"{FormatTeam(team, playerTeam)}全灭",
            BattleCompletionConditionKinds.TeamAlive when condition.Team is { } team =>
                $"{FormatTeam(team, playerTeam)}存活",
            BattleCompletionConditionKinds.CharacterDefeated when !string.IsNullOrWhiteSpace(condition.CharacterId) =>
                $"击败{ResolveCharacterName(contentRepository, condition.CharacterId)}",
            BattleCompletionConditionKinds.CharacterAlive when !string.IsNullOrWhiteSpace(condition.CharacterId) =>
                $"保护{ResolveCharacterName(contentRepository, condition.CharacterId)}",
            BattleCompletionConditionKinds.UnitDefeated when !string.IsNullOrWhiteSpace(condition.UnitId) =>
                $"击败单位{condition.UnitId.Trim()}",
            BattleCompletionConditionKinds.UnitAlive when !string.IsNullOrWhiteSpace(condition.UnitId) =>
                $"保护单位{condition.UnitId.Trim()}",
            BattleCompletionConditionKinds.CharacterReachedPosition
                when !string.IsNullOrWhiteSpace(condition.CharacterId) && condition.Position is { } position =>
                $"让{ResolveCharacterName(contentRepository, condition.CharacterId)}到达({position.X},{position.Y})",
            BattleCompletionConditionKinds.UnitReachedPosition
                when !string.IsNullOrWhiteSpace(condition.UnitId) && condition.Position is { } position =>
                $"让单位{condition.UnitId.Trim()}到达({position.X},{position.Y})",
            BattleCompletionConditionKinds.TeamAnyReachedPosition
                when condition.Team is { } team && condition.Position is { } position =>
                $"{FormatTeam(team, playerTeam)}任意单位到达({position.X},{position.Y})",
            BattleCompletionConditionKinds.TeamAllReachedPosition
                when condition.Team is { } team && condition.Position is { } position =>
                $"{FormatTeam(team, playerTeam)}全部到达({position.X},{position.Y})",
            BattleCompletionConditionKinds.ActionCountReached when condition.ActionCount is { } actionCount =>
                $"行动次数达到{actionCount}",
            _ => string.Empty,
        };
    }

    private static string FormatTeam(int team, int playerTeam) =>
        team == playerTeam ? "我方" : $"第{team}队";

    private static string ResolveCharacterName(IContentRepository contentRepository, string? characterId)
    {
        var normalizedCharacterId = characterId?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedCharacterId))
        {
            return "目标";
        }

        return contentRepository.TryGetCharacter(normalizedCharacterId, out var definition)
            ? definition.Name
            : normalizedCharacterId;
    }
}
