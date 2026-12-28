using Game.Foundation.Abstractions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryCharacterCommands
{
    private const string FemaleLeadCharacterId = "女主";
    private readonly GameSession _session;

    public StoryCharacterCommands(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private IContentRepository ContentRepository => _session.ContentRepository;

    [StoryCommand("upgrade")]
    private ValueTask ExecuteUpgradeAsync(string target, string characterId, params ExprValue[] args)
    {
        if (StatCatalog.TryParse(target, out _))
        {
            var value = checked((int)args[0].AsNumber("Invocation 'upgrade' argument 'value'"));
            _session.CharacterService.AddBaseStat(characterId, target, value);
            return ValueTask.CompletedTask;
        }

        switch (target)
        {
            case "skill":
            {
                var skillId = args[0].AsString("Invocation 'upgrade' argument 'skillId'");
                var levels = checked((int)args[1].AsNumber("Invocation 'upgrade' argument 'levels'"));
                UpgradeSkillLevel(characterId, skillId, levels);
                return ValueTask.CompletedTask;
            }
            case "external":
            {
                var skillId = args[0].AsString("Invocation 'upgrade' argument 'skillId'");
                var levels = checked((int)args[1].AsNumber("Invocation 'upgrade' argument 'levels'"));
                _session.CharacterService.UpgradeExternalSkillLevel(characterId, skillId, levels);
                return ValueTask.CompletedTask;
            }
            case "internal":
            {
                var skillId = args[0].AsString("Invocation 'upgrade' argument 'skillId'");
                var levels = checked((int)args[1].AsNumber("Invocation 'upgrade' argument 'levels'"));
                _session.CharacterService.UpgradeInternalSkillLevel(characterId, skillId, levels);
                return ValueTask.CompletedTask;
            }
            default:
                throw new InvalidOperationException($"Unsupported upgrade target '{target}'.");
        }
    }

    [StoryCommand("minus_maxpoints")]
    private ValueTask ExecuteMinusMaxPointsAsync(string characterId, int tenths)
    {
        _session.CharacterService.ScaleLegacyMinusMaxPoints(characterId, tenths);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("growtemplate")]
    private ValueTask ExecuteGrowTemplateAsync(string characterId, string growTemplateId)
    {
        _session.CharacterService.SetGrowTemplate(characterId, growTemplateId);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("grant_point", "get_point")]
    private ValueTask ExecuteGrantPointAsync(string characterId, int value)
    {
        _session.CharacterService.GrantStatPoints(characterId, value);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("grant_exp", "get_exp")]
    private ValueTask ExecuteGrantExperienceAsync(string characterId, int value)
    {
        _session.CharacterService.GainExperience(characterId, value);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("levelup")]
    private ValueTask ExecuteLevelUpAsync(string characterId, int levels = 1)
    {
        _session.CharacterService.LevelUp(characterId, levels);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("change_female_name")]
    private ValueTask ExecuteChangeFemaleNameAsync(string name, string characterId = FemaleLeadCharacterId)
    {
        _session.PartyService.RenameOrCreateReserve(characterId, name);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("join")]
    private ValueTask ExecuteJoinAsync(string characterId)
    {
        _session.PartyService.Join(characterId);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("follow")]
    private ValueTask ExecuteFollowAsync(string characterId)
    {
        _session.PartyService.Follow(characterId);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("leave")]
    private ValueTask ExecuteLeaveAsync(string characterIdOrName)
    {
        _session.PartyService.Leave(characterIdOrName);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("leave_follow")]
    private ValueTask ExecuteLeaveFollowAsync(string characterIdOrName)
    {
        _session.PartyService.LeaveFollow(characterIdOrName);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("leave_all")]
    private ValueTask ExecuteLeaveAllAsync()
    {
        _session.PartyService.LeaveAll();
        return ValueTask.CompletedTask;
    }

    [StoryCommand("learn")]
    private ValueTask ExecuteLearnAsync(string learnType, string characterId, string targetId, int level = 1)
    {
        _session.CharacterService.Learn(characterId, learnType, targetId, level);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("remove")]
    private ValueTask ExecuteRemoveAsync(string removeType, string characterId, string targetId)
    {
        _session.CharacterService.Remove(characterId, removeType, targetId);
        return ValueTask.CompletedTask;
    }

    [StoryCommand("maxlevel")]
    private ValueTask ExecuteMaxLevelAsync(string skillId, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var skillName = ResolveMaxLevelSkillName(skillId);
        _session.SkillMasteryService.GrantMaxLevelBonus(skillId, level);
        _session.Events.Publish(new ToastRequestedEvent($"道术精通【{skillName}】+ {level}"));
        return ValueTask.CompletedTask;
    }

    private void UpgradeSkillLevel(string characterId, string skillId, int levels)
    {
        if (ContentRepository.TryGetExternalSkill(skillId, out _))
        {
            _session.CharacterService.UpgradeExternalSkillLevel(characterId, skillId, levels);
            return;
        }

        if (ContentRepository.TryGetInternalSkill(skillId, out _))
        {
            _session.CharacterService.UpgradeInternalSkillLevel(characterId, skillId, levels);
            return;
        }

        throw new InvalidOperationException($"Command 'upgrade skill' references unknown external/internal skill '{skillId}'.");
    }

    private string ResolveMaxLevelSkillName(string skillId)
    {
        if (ContentRepository.TryGetExternalSkill(skillId, out var externalSkill))
        {
            return externalSkill.Name;
        }

        if (ContentRepository.TryGetInternalSkill(skillId, out var internalSkill))
        {
            return internalSkill.Name;
        }

        throw new InvalidOperationException($"Command 'maxlevel' references unknown skill '{skillId}'.");
    }

    internal void RegisterCommands(StoryCommandBinder binder)
    {
        var owner = typeof(StoryCharacterCommands).FullName!;
        binder
            .Register(
                "upgrade",
                owner,
                nameof(ExecuteUpgradeAsync),
                [
                    StoryInvocationParameterDescriptor.Required("target", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("characterId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.VariadicValue("args", StoryInvocationParameterType.Any),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var target = reader.NextString("target");
                    var characterId = reader.NextString("characterId");
                    var remaining = reader.RemainingValues();
                    return StoryCommandBinder.FromUnitTask(ExecuteUpgradeAsync(target, characterId, remaining));
                })
            .RegisterStringInt32Command(["minus_maxpoints"], owner, nameof(ExecuteMinusMaxPointsAsync), "characterId", "tenths", ExecuteMinusMaxPointsAsync)
            .RegisterStringStringCommand(["growtemplate"], owner, nameof(ExecuteGrowTemplateAsync), "characterId", "growTemplateId", ExecuteGrowTemplateAsync)
            .RegisterStringInt32Command(["grant_point", "get_point"], owner, nameof(ExecuteGrantPointAsync), "characterId", "value", ExecuteGrantPointAsync)
            .RegisterStringInt32Command(["grant_exp", "get_exp"], owner, nameof(ExecuteGrantExperienceAsync), "characterId", "value", ExecuteGrantExperienceAsync)
            .RegisterStringOptionalInt32Command(["levelup"], owner, nameof(ExecuteLevelUpAsync), "characterId", "levels", 1, ExecuteLevelUpAsync)
            .Register(
                "change_female_name",
                owner,
                nameof(ExecuteChangeFemaleNameAsync),
                [
                    StoryInvocationParameterDescriptor.Required("name", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.OptionalValue("characterId", StoryInvocationParameterType.String),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var newName = reader.NextString("name");
                    var characterId = reader.NextOptionalString("characterId", FemaleLeadCharacterId);
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteChangeFemaleNameAsync(newName, characterId));
                })
            .RegisterStringCommand(["join"], owner, nameof(ExecuteJoinAsync), "characterId", ExecuteJoinAsync)
            .RegisterStringCommand(["follow"], owner, nameof(ExecuteFollowAsync), "characterId", ExecuteFollowAsync)
            .RegisterStringCommand(["leave"], owner, nameof(ExecuteLeaveAsync), "characterIdOrName", ExecuteLeaveAsync)
            .RegisterStringCommand(["leave_follow"], owner, nameof(ExecuteLeaveFollowAsync), "characterIdOrName", ExecuteLeaveFollowAsync)
            .RegisterUnit(["leave_all"], owner, nameof(ExecuteLeaveAllAsync), ExecuteLeaveAllAsync)
            .Register(
                "learn",
                owner,
                nameof(ExecuteLearnAsync),
                [
                    StoryInvocationParameterDescriptor.Required("learnType", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("characterId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("targetId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.OptionalValue("level", StoryInvocationParameterType.Int32),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var learnType = reader.NextString("learnType");
                    var characterId = reader.NextString("characterId");
                    var targetId = reader.NextString("targetId");
                    var level = reader.NextOptionalInt32("level", 1);
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteLearnAsync(learnType, characterId, targetId, level));
                })
            .Register(
                "remove",
                owner,
                nameof(ExecuteRemoveAsync),
                [
                    StoryInvocationParameterDescriptor.Required("removeType", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("characterId", StoryInvocationParameterType.String),
                    StoryInvocationParameterDescriptor.Required("targetId", StoryInvocationParameterType.String),
                ],
                (name, args, _) =>
                {
                    var reader = new StoryInvocationArguments(name, args);
                    var removeType = reader.NextString("removeType");
                    var characterId = reader.NextString("characterId");
                    var targetId = reader.NextString("targetId");
                    reader.EnsureConsumed();
                    return StoryCommandBinder.FromUnitTask(ExecuteRemoveAsync(removeType, characterId, targetId));
                })
            .RegisterStringInt32Command(["maxlevel"], owner, nameof(ExecuteMaxLevelAsync), "skillId", "level", ExecuteMaxLevelAsync);
    }
}
