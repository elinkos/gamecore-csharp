using Game.Foundation.Abstractions;
using Game.Core.Battle;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Model.Character;

namespace Game.Application;

public sealed record BattleObjectivePreview(
    string BattleId,
    string BattleName,
    BattleObjectiveView Objective,
    string Topology,
    int Width,
    int Height,
    int PlayerParticipantCount,
    int EnemyParticipantCount,
    int ObjectCount,
    int TriggerCount,
    IReadOnlyList<BattleObjectivePreviewIssue> Issues)
{
    public bool HasIssues => Issues.Count > 0;
}

public sealed record BattleObjectivePreviewIssue(
    string BattleId,
    string Severity,
    string Code,
    string Message);

public sealed record BattleObjectivePreviewCoverage(
    int BattleCount,
    int IssueCount,
    int ErrorCount,
    int WarningCount,
    IReadOnlyList<BattleObjectivePreviewIssue> Issues)
{
    public bool IsComplete => ErrorCount == 0;
}

public sealed class BattleObjectivePreviewService
{
    public const string SeverityError = "error";
    public const string SeverityWarning = "warning";

    public const string CodeMissingObjectives = "missing_objectives";
    public const string CodeNoPlayerDeployment = "no_player_deployment";
    public const string CodeNoEnemyDeployment = "no_enemy_deployment";
    public const string CodeUnreachableExplicitUnitCondition = "unreachable_explicit_unit_condition";
    public const string CodeUnreachableCharacterCondition = "unreachable_character_condition";
    public const string CodeReachPositionOutsideField = "reach_position_outside_field";
    public const string CodeUnknownCompletionConditionKind = "unknown_completion_condition_kind";
    public const string CodeIncompleteCompletionCondition = "incomplete_completion_condition";
    public const string CodeUnrenderableObjectiveCondition = "unrenderable_objective_condition";

    private readonly GameSession _session;

    public BattleObjectivePreviewService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private IContentRepository ContentRepository => _session.ContentRepository;

    private int PlayerTeam => _session.Config.BattlePlayerTeam;

    public IReadOnlyList<BattleObjectivePreview> GetPreviews() =>
        ContentRepository.GetBattles()
            .OrderBy(static battle => battle.Id, StringComparer.Ordinal)
            .Select(GetPreview)
            .ToArray();

    public BattleObjectivePreviewCoverage GetCoverage()
    {
        var previews = GetPreviews();
        var issues = previews
            .SelectMany(static preview => preview.Issues)
            .ToArray();
        return new BattleObjectivePreviewCoverage(
            previews.Count,
            issues.Length,
            issues.Count(static issue => string.Equals(issue.Severity, SeverityError, StringComparison.Ordinal)),
            issues.Count(static issue => string.Equals(issue.Severity, SeverityWarning, StringComparison.Ordinal)),
            issues);
    }

    public BattleObjectivePreview GetPreview(string battleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(battleId);
        return GetPreview(ContentRepository.GetBattle(battleId));
    }

    public BattleObjectivePreview GetPreview(BattleDefinition battle)
    {
        ArgumentNullException.ThrowIfNull(battle);
        var syntheticState = CreateSyntheticBattleState(battle);
        var objective = BattleObjectiveProjectionService.Create(
            battle,
            syntheticState,
            PlayerTeam,
            ContentRepository);
        var issues = InspectBattleObjectives(battle).ToArray();
        return new BattleObjectivePreview(
            battle.Id,
            string.IsNullOrWhiteSpace(battle.Name) ? battle.Id : battle.Name,
            objective,
            BattleGridTopologyCatalog.GetDescriptor(battle.Field.Topology).Id,
            battle.Field.Width,
            battle.Field.Height,
            battle.Participants.Count(participant => participant.Team == PlayerTeam),
            battle.Participants.Count(participant => participant.Team != PlayerTeam) + battle.RandomParticipants.Count(participant => participant.Team != PlayerTeam),
            battle.Field.Objects.Count,
            battle.Field.Triggers.Count,
            issues);
    }

    private IEnumerable<BattleObjectivePreviewIssue> InspectBattleObjectives(BattleDefinition battle)
    {
        if (battle.Completion.WinConditions.Count == 0 && battle.Completion.LoseConditions.Count == 0)
        {
            yield return Issue(
                battle,
                SeverityError,
                CodeMissingObjectives,
                "Battle completion must declare at least one win or lose condition.");
        }

        if (battle.Participants.All(participant => participant.Team != PlayerTeam))
        {
            yield return Issue(
                battle,
                SeverityError,
                CodeNoPlayerDeployment,
                $"Battle has no participant deployment slot for player team {PlayerTeam}.");
        }

        if (battle.Participants.All(participant => participant.Team == PlayerTeam) &&
            battle.RandomParticipants.All(participant => participant.Team == PlayerTeam))
        {
            yield return Issue(
                battle,
                SeverityWarning,
                CodeNoEnemyDeployment,
                "Battle has no non-player deployment slot.");
        }

        var explicitUnitIds = battle.Participants
            .Select(static participant => participant.UnitId)
            .Concat(battle.RandomParticipants.Select(static participant => participant.UnitId))
            .Where(static unitId => !string.IsNullOrWhiteSpace(unitId))
            .Select(static unitId => unitId!.Trim())
            .ToHashSet(StringComparer.Ordinal);
        var participantCharacterIds = battle.Participants
            .Select(static participant => participant.CharacterId)
            .Where(static characterId => !string.IsNullOrWhiteSpace(characterId))
            .Select(static characterId => characterId!.Trim())
            .ToHashSet(StringComparer.Ordinal);

        foreach (var condition in battle.Completion.WinConditions.Concat(battle.Completion.LoseConditions))
        {
            var kind = BattleCompletionConditionKinds.Normalize(condition.Kind);
            if (!BattleCompletionConditionKinds.IsKnown(kind))
            {
                yield return Issue(
                    battle,
                    SeverityError,
                    CodeUnknownCompletionConditionKind,
                    $"Completion condition has unknown kind '{condition.Kind}'.");
                continue;
            }

            if (!HasRequiredFields(kind, condition))
            {
                yield return Issue(
                    battle,
                    SeverityError,
                    CodeIncompleteCompletionCondition,
                    $"Completion condition '{kind}' is missing required field(s): {DescribeRequiredFields(kind)}.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(BattleObjectiveProjectionService.FormatCondition(
                    condition,
                    PlayerTeam,
                    ContentRepository)))
            {
                yield return Issue(
                    battle,
                    SeverityWarning,
                    CodeUnrenderableObjectiveCondition,
                    $"Completion condition '{kind}' could not be rendered into objective text.");
            }

            if (kind is BattleCompletionConditionKinds.UnitDefeated or
                BattleCompletionConditionKinds.UnitAlive or
                BattleCompletionConditionKinds.UnitReachedPosition)
            {
                var unitId = condition.UnitId?.Trim();
                if (!string.IsNullOrWhiteSpace(unitId) && !explicitUnitIds.Contains(unitId))
                {
                    yield return Issue(
                        battle,
                        SeverityError,
                        CodeUnreachableExplicitUnitCondition,
                        $"Completion condition references unitId '{unitId}', but no participant declares that explicit unit id.");
                }
            }

            if (kind is BattleCompletionConditionKinds.CharacterDefeated or
                BattleCompletionConditionKinds.CharacterAlive or
                BattleCompletionConditionKinds.CharacterReachedPosition)
            {
                var characterId = condition.CharacterId?.Trim();
                if (!string.IsNullOrWhiteSpace(characterId) &&
                    !ContentRepository.TryGetCharacter(characterId, out _) &&
                    !participantCharacterIds.Contains(characterId))
                {
                    yield return Issue(
                        battle,
                        SeverityError,
                        CodeUnreachableCharacterCondition,
                        $"Completion condition references characterId '{characterId}', but it is not in content or explicit participants.");
                }
            }

            if (kind is BattleCompletionConditionKinds.CharacterReachedPosition or
                BattleCompletionConditionKinds.UnitReachedPosition or
                BattleCompletionConditionKinds.TeamAnyReachedPosition or
                BattleCompletionConditionKinds.TeamAllReachedPosition)
            {
                if (condition.Position is { } position && !IsInsideField(position, battle.Field))
                {
                    yield return Issue(
                        battle,
                        SeverityError,
                        CodeReachPositionOutsideField,
                        $"Completion condition target position ({position.X},{position.Y}) is outside battle field {battle.Field.Width}x{battle.Field.Height}.");
                }
            }
        }
    }

    private static bool HasRequiredFields(
        string kind,
        BattleCompletionConditionDefinition condition) =>
        kind switch
        {
            BattleCompletionConditionKinds.AllEnemiesDefeated or
            BattleCompletionConditionKinds.PlayerTeamDefeated => true,
            BattleCompletionConditionKinds.TeamDefeated or
            BattleCompletionConditionKinds.TeamAlive =>
                condition.Team is not null,
            BattleCompletionConditionKinds.CharacterDefeated or
            BattleCompletionConditionKinds.CharacterAlive =>
                !string.IsNullOrWhiteSpace(condition.CharacterId),
            BattleCompletionConditionKinds.UnitDefeated or
            BattleCompletionConditionKinds.UnitAlive =>
                !string.IsNullOrWhiteSpace(condition.UnitId),
            BattleCompletionConditionKinds.CharacterReachedPosition =>
                !string.IsNullOrWhiteSpace(condition.CharacterId) &&
                condition.Position is not null,
            BattleCompletionConditionKinds.UnitReachedPosition =>
                !string.IsNullOrWhiteSpace(condition.UnitId) &&
                condition.Position is not null,
            BattleCompletionConditionKinds.TeamAnyReachedPosition or
            BattleCompletionConditionKinds.TeamAllReachedPosition =>
                condition.Team is not null &&
                condition.Position is not null,
            BattleCompletionConditionKinds.ActionCountReached =>
                condition.ActionCount is not null,
            _ => false,
        };

    private static string DescribeRequiredFields(string kind) =>
        kind switch
        {
            BattleCompletionConditionKinds.AllEnemiesDefeated or
            BattleCompletionConditionKinds.PlayerTeamDefeated => "none",
            BattleCompletionConditionKinds.TeamDefeated or
            BattleCompletionConditionKinds.TeamAlive => "team",
            BattleCompletionConditionKinds.CharacterDefeated or
            BattleCompletionConditionKinds.CharacterAlive => "characterId",
            BattleCompletionConditionKinds.UnitDefeated or
            BattleCompletionConditionKinds.UnitAlive => "unitId",
            BattleCompletionConditionKinds.CharacterReachedPosition => "characterId, position",
            BattleCompletionConditionKinds.UnitReachedPosition => "unitId, position",
            BattleCompletionConditionKinds.TeamAnyReachedPosition or
            BattleCompletionConditionKinds.TeamAllReachedPosition => "team, position",
            BattleCompletionConditionKinds.ActionCountReached => "actionCount",
            _ => "known completion condition fields",
        };

    private static bool IsInsideField(GridPosition position, BattleFieldDefinition field) =>
        position.X >= 0 &&
        position.Y >= 0 &&
        position.X < field.Width &&
        position.Y < field.Height;

    private static BattleObjectivePreviewIssue Issue(
        BattleDefinition battle,
        string severity,
        string code,
        string message) =>
        new(
            battle.Id,
            severity,
            code,
            message);

    private static BattleState CreateSyntheticBattleState(BattleDefinition battle)
    {
        var definition = new CharacterDefinition(
            "battle_objective_preview_unit",
            "Battle Objective Preview Unit",
            new Dictionary<StatType, int>
            {
                [StatType.MaxHp] = 1,
                [StatType.MaxMp] = 0,
            },
            ExternalSkills: [],
            InternalSkills: [],
            TalentIds: [],
            EquipmentIds: []);
        var unit = new BattleUnit(
            "battle_objective_preview_unit",
            CharacterMapper.CreateInitial(
                "battle_objective_preview_unit",
                definition,
                new EquipmentInstanceFactory()),
            team: 1,
            new GridPosition(0, 0));
        return new BattleState(new BattleGrid(1, 1), [unit]);
    }
}
