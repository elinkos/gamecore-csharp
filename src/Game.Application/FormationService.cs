using Game.Core.Formation;

namespace Game.Application;

public sealed class FormationService
{
    private readonly GameSession _session;

    public FormationService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private FormationState State => _session.State.Formations;

    public IReadOnlyCollection<FormationDefinition> GetFormations() =>
        _session.ContentRepository.GetFormations()
            .OrderBy(formation => formation.RequiredLevel)
            .ThenBy(formation => formation.Grade)
            .ThenBy(formation => formation.Id, StringComparer.Ordinal)
            .ToArray();

    public FormationDefinition? GetFormation(string formationId) =>
        _session.ContentRepository.TryGetFormation(formationId, out var formation)
            ? formation
            : null;

    public bool LearnFormation(string formationId)
    {
        var definition = GetFormation(formationId);
        if (definition is null ||
            State.KnownFormations.Contains(formationId) ||
            State.SkillLevel < definition.RequiredLevel)
        {
            return false;
        }

        State.Learn(formationId);
        _session.Events.Publish(new ToastRequestedEvent($"学会阵法：{definition.Name}"));
        return true;
    }

    public FormationInstance? DeployFormation(string formationId, string[] memberIds)
    {
        ArgumentNullException.ThrowIfNull(memberIds);

        var definition = GetFormation(formationId);
        if (definition is null ||
            !State.KnownFormations.Contains(formationId) ||
            memberIds.Length < definition.MinMembers ||
            memberIds.Length > definition.MaxMembers)
        {
            return null;
        }

        var instance = new FormationInstance(definition, memberIds);
        instance.Activate();
        State.AddExp(GetDeploymentExp(definition.Grade));

        _session.Events.Publish(new ToastRequestedEvent($"布置阵法：{definition.Name}"));
        return instance;
    }

    public IReadOnlyDictionary<string, double> GetFormationBonuses(string formationId) =>
        GetFormation(formationId)?.Bonuses ?? new Dictionary<string, double>();

    private static int GetDeploymentExp(FormationGrade grade) => grade switch
    {
        FormationGrade.Mortal => 10,
        FormationGrade.Origin => 20,
        FormationGrade.Spirit => 30,
        FormationGrade.Mystic => 40,
        FormationGrade.Heaven => 50,
        FormationGrade.Immortal => 60,
        FormationGrade.Divine => 70,
        _ => 10,
    };
}
