using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Foundation.Engine;
using Game.Core.Model;
using Game.Core.Story;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 出身天赋服务。依赖成长模块上下文（状态 + 成长内容端口 + 事件）、
/// 跨模块属性点授予 contract 与注入随机源，不持有完整 GameSession。
/// </summary>
public sealed class LifeOriginService
{
    private const string StoryVariablePrefix = "life_origin_talent";
    private readonly ProgressionModuleContext _context;
    private readonly Action<string, int> _grantStatPoints;
    private readonly IRandomService _random;

    public LifeOriginService(
        ProgressionModuleContext context,
        Action<string, int> grantStatPoints,
        IRandomService? random = null)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _grantStatPoints = grantStatPoints ?? throw new ArgumentNullException(nameof(grantStatPoints));
        _random = random ?? SystemRandomService.Instance;
    }

    private GameState State => _context.State;

    public IReadOnlyList<LifeOriginTalentOptionView> RollTalentOptions(int count = 3)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return [];
        }

        var pool = _context.Content.GetLifeOriginTalents()
            .Where(static definition => definition.Weight > 0)
            .ToList();
        var selected = new List<LifeOriginTalentDefinition>();

        while (selected.Count < count && pool.Count > 0)
        {
            var next = PickWeighted(pool);
            selected.Add(next);
            RemoveSelectedAndExclusive(pool, next);
        }

        return selected.Select(ToOptionView).ToArray();
    }

    public LifeOriginTalentSelectionResult SelectTalent(string characterId, string talentId)
    {
        characterId = NormalizeRequiredId(characterId, nameof(characterId));
        talentId = NormalizeRequiredId(talentId, nameof(talentId));

        var talent = _context.Content.GetLifeOriginTalent(talentId);
        var previousTalentId = State.LifeOrigin.GetSelectedTalent(characterId);

        State.LifeOrigin.SetSelectedTalent(characterId, talent.Id);
        State.LifeOrigin.AddTrait(talent.Id);
        foreach (var (attributeId, delta) in talent.AttributeChanges)
        {
            State.LifeOrigin.ChangeAttribute(attributeId, delta);
        }

        if (talent.BonusStatPoints > 0 && State.Party.TryGetMember(characterId, out _))
        {
            // 跨模块 contract：属性点授予由装配方注入（CharacterService）。
            _grantStatPoints(characterId, talent.BonusStatPoints);
        }

        ProjectStoryVariables(characterId, talent, previousTalentId);

        _context.Events.Publish(new LifeOriginChangedEvent());
        _context.Events.Publish(new StoryStateChangedEvent());
        if (State.Party.TryGetCharacter(characterId, out _))
        {
            _context.Events.Publish(new CharacterChangedEvent(characterId));
        }

        return new LifeOriginTalentSelectionResult(characterId, ToOptionView(talent));
    }

    public string? GetSelectedTalent(string characterId)
    {
        characterId = NormalizeRequiredId(characterId, nameof(characterId));
        return State.LifeOrigin.GetSelectedTalent(characterId);
    }

    private void ProjectStoryVariables(
        string characterId,
        LifeOriginTalentDefinition talent,
        string? previousTalentId)
    {
        State.Story.SetVariable($"{StoryVariablePrefix}_{characterId}", ExprValue.FromString(talent.Id));
        State.Story.SetVariable($"{StoryVariablePrefix}_{talent.Id}", ExprValue.FromBoolean(true));
        State.Story.SetVariable($"{StoryVariablePrefix}_{characterId}_{talent.Id}", ExprValue.FromBoolean(true));

        if (!string.IsNullOrWhiteSpace(previousTalentId) &&
            !string.Equals(previousTalentId, talent.Id, StringComparison.Ordinal))
        {
            State.Story.RemoveVariable($"{StoryVariablePrefix}_{previousTalentId}");
            State.Story.RemoveVariable($"{StoryVariablePrefix}_{characterId}_{previousTalentId}");
        }

        foreach (var flag in talent.StoryFlags)
        {
            State.Story.SetVariable(flag, ExprValue.FromBoolean(true));
        }
    }

    private LifeOriginTalentDefinition PickWeighted(IReadOnlyList<LifeOriginTalentDefinition> pool)
    {
        var totalWeight = pool.Sum(static definition => definition.Weight);
        var roll = _random.Next(0, totalWeight);
        var accumulated = 0;
        foreach (var definition in pool)
        {
            accumulated += definition.Weight;
            if (roll < accumulated)
            {
                return definition;
            }
        }

        return pool[^1];
    }

    private static void RemoveSelectedAndExclusive(
        List<LifeOriginTalentDefinition> pool,
        LifeOriginTalentDefinition selected)
    {
        var excludedIds = selected.ExclusiveTalentIds.ToHashSet(StringComparer.Ordinal);
        excludedIds.Add(selected.Id);
        pool.RemoveAll(candidate =>
            excludedIds.Contains(candidate.Id) ||
            candidate.ExclusiveTalentIds.Contains(selected.Id, StringComparer.Ordinal));
    }

    private static LifeOriginTalentOptionView ToOptionView(LifeOriginTalentDefinition definition) =>
        new(
            definition.Id,
            definition.Name,
            definition.Description,
            definition.Grade,
            definition.AttributeChanges,
            definition.BonusStatPoints,
            definition.Tags);

    private static string NormalizeRequiredId(string value, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, parameterName);
        return value.Trim();
    }
}

public sealed record LifeOriginTalentOptionView(
    string Id,
    string Name,
    string Description,
    int Grade,
    IReadOnlyDictionary<string, int> AttributeChanges,
    int BonusStatPoints,
    IReadOnlyList<string> Tags);

public sealed record LifeOriginTalentSelectionResult(
    string CharacterId,
    LifeOriginTalentOptionView Talent);
