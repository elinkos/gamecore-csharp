using Game.Core.Story;
using Game.Core.Worldview;
using System.Diagnostics.CodeAnalysis;

namespace Game.Application;

public sealed class WorldviewService
{
    private const string CurrentWorldviewVariableName = "当前世界观";
    private const string CurrentWorldviewNameVariableName = "当前世界观名称";
    private const string CurrentWorldviewGenreVariableName = "当前世界观类型";
    private const string CurrentWorldviewPowerTermVariableName = "当前世界观_力量术语";
    private const string CurrentWorldviewCultivationTermVariableName = "当前世界观_修炼术语";
    private const string CurrentWorldviewRealmTermVariableName = "当前世界观_境界术语";
    private readonly GameSession _session;

    public WorldviewService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public string ActiveWorldviewId =>
        !string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId)
            ? _session.State.Adventure.WorldviewId
            : TryGetWorldviewRepository(out var repository) && !string.IsNullOrWhiteSpace(repository.ActiveWorldviewId)
            ? repository.ActiveWorldviewId
            : _session.Config.WorldviewId;

    public WorldviewDefinition? ActiveWorldview =>
        TryGetActiveWorldview(out var worldview) ? worldview : null;

    public void SetActiveWorldview(string worldviewId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        if (TryGetWorldviewRepository(out var repository) &&
            !repository.TryGetWorldview(worldviewId, out _))
        {
            throw new InvalidOperationException($"Worldview '{worldviewId}' does not exist in content repository.");
        }

        _session.State.Adventure.SetWorldviewId(worldviewId);
        ApplyToState();
        _session.EventEngineService.SyncWithWorldview();
        _session.Events.Publish(new AdventureStateChangedEvent());
    }

    public bool IsFeatureEnabled(string featureId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        return TryGetActiveWorldview(out var worldview) &&
            worldview.Features.Contains(featureId, StringComparer.Ordinal);
    }

    public bool TryGetWorldview(string worldviewId, out WorldviewDefinition? worldview)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worldviewId);
        if (!TryGetWorldviewRepository(out var repository))
        {
            worldview = null;
            return false;
        }

        return repository.TryGetWorldview(worldviewId, out worldview);
    }

    public IReadOnlyCollection<WorldviewDefinition> GetWorldviews() =>
        TryGetWorldviewRepository(out var repository)
            ? repository.GetWorldviews()
            : [];

    public void ApplyToState()
    {
        EnsureStateWorldviewId();
        if (!TryGetActiveWorldview(out var worldview))
        {
            return;
        }

        ClearKnownWorldviewVariables();

        _session.State.Story.SetVariable(BuildWorldviewFlag(worldview.Id), ExprValue.FromBoolean(true));
        _session.State.Story.SetVariable(CurrentWorldviewVariableName, ExprValue.FromString(worldview.Id));
        _session.State.Story.SetVariable(CurrentWorldviewNameVariableName, ExprValue.FromString(worldview.Name));
        _session.State.Story.SetVariable(CurrentWorldviewGenreVariableName, ExprValue.FromString(worldview.Genre));
        _session.State.Story.SetVariable(CurrentWorldviewPowerTermVariableName, ExprValue.FromString(worldview.PowerTerm));
        _session.State.Story.SetVariable(CurrentWorldviewCultivationTermVariableName, ExprValue.FromString(worldview.CultivationTerm));
        _session.State.Story.SetVariable(CurrentWorldviewRealmTermVariableName, ExprValue.FromString(worldview.RealmTerm));
        _session.State.Story.SetVariable(BuildWorldviewGenreFlag(worldview.Genre), ExprValue.FromBoolean(true));

        foreach (var featureId in worldview.Features)
        {
            _session.State.Story.SetVariable(BuildFeatureFlag(featureId), ExprValue.FromBoolean(true));
        }

        foreach (var (termId, value) in worldview.Terms)
        {
            _session.State.Story.SetVariable(BuildTermVariableName(termId), ExprValue.FromString(value));
        }

        foreach (var (settingId, value) in worldview.Settings)
        {
            _session.State.Story.SetVariable(BuildSettingVariableName(settingId), ExprValue.FromString(value));
        }
    }

    private bool TryGetActiveWorldview([NotNullWhen(true)] out WorldviewDefinition? worldview)
    {
        worldview = null;
        if (!TryGetWorldviewRepository(out var repository))
        {
            return false;
        }

        var worldviewId = ActiveWorldviewId;
        if (string.IsNullOrWhiteSpace(worldviewId))
        {
            return false;
        }

        if (repository.TryGetWorldview(worldviewId, out worldview))
        {
            return true;
        }

        throw new InvalidOperationException($"Active worldview '{worldviewId}' does not exist in content repository.");
    }

    private void EnsureStateWorldviewId()
    {
        if (!string.IsNullOrWhiteSpace(_session.State.Adventure.WorldviewId))
        {
            return;
        }

        var worldviewId = ResolveDefaultWorldviewId();
        if (!string.IsNullOrWhiteSpace(worldviewId))
        {
            _session.State.Adventure.SetWorldviewId(worldviewId);
        }
    }

    private bool TryGetWorldviewRepository([NotNullWhen(true)] out IWorldviewRepository? repository)
    {
        repository = null;
        return _session.ContentRepository is IHasWorldviewRepository hasRepository &&
            hasRepository.WorldviewRepository is { } worldviewRepository &&
            (repository = worldviewRepository) is not null;
    }

    private void ClearKnownWorldviewVariables()
    {
        _session.State.Story.RemoveVariable(CurrentWorldviewVariableName);
        _session.State.Story.RemoveVariable(CurrentWorldviewNameVariableName);
        _session.State.Story.RemoveVariable(CurrentWorldviewGenreVariableName);
        _session.State.Story.RemoveVariable(CurrentWorldviewPowerTermVariableName);
        _session.State.Story.RemoveVariable(CurrentWorldviewCultivationTermVariableName);
        _session.State.Story.RemoveVariable(CurrentWorldviewRealmTermVariableName);

        if (!TryGetWorldviewRepository(out var repository))
        {
            return;
        }

        foreach (var worldview in repository.GetWorldviews())
        {
            _session.State.Story.RemoveVariable(BuildWorldviewFlag(worldview.Id));
            _session.State.Story.RemoveVariable(BuildWorldviewGenreFlag(worldview.Genre));
            foreach (var featureId in worldview.Features)
            {
                _session.State.Story.RemoveVariable(BuildFeatureFlag(featureId));
            }

            foreach (var termId in worldview.Terms.Keys)
            {
                _session.State.Story.RemoveVariable(BuildTermVariableName(termId));
            }

            foreach (var settingId in worldview.Settings.Keys)
            {
                _session.State.Story.RemoveVariable(BuildSettingVariableName(settingId));
            }
        }
    }

    private static string BuildWorldviewFlag(string worldviewId) => $"世界观_{worldviewId}";

    private static string BuildWorldviewGenreFlag(string genre) => $"世界观类型_{genre}";

    private static string BuildFeatureFlag(string featureId) => $"功能_{featureId}";

    private static string BuildTermVariableName(string termId) => $"世界观术语_{termId}";

    private static string BuildSettingVariableName(string settingId) => $"世界观设定_{settingId}";

    private string ResolveDefaultWorldviewId() =>
        TryGetWorldviewRepository(out var repository) && !string.IsNullOrWhiteSpace(repository.ActiveWorldviewId)
            ? repository.ActiveWorldviewId
            : _session.Config.WorldviewId;
}
