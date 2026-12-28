using Game.Foundation.Abstractions;
using Game.Core.Definitions;

namespace Game.Application;

/// <summary>
/// 世界 NPC 遭遇规则解析。只读取世界内容端口（遭遇规则表），
/// 不依赖 GameState，也不持有完整 GameSession。
/// </summary>
public sealed class WorldNpcEncounterService
{
    private readonly IWorldContent _content;

    public WorldNpcEncounterService(IWorldContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        _content = content;
    }

    public bool CanCreateBattle(
        WorldNpcDefinition npc,
        out string? failureReason)
    {
        ArgumentNullException.ThrowIfNull(npc);
        if (ResolveRule(npc) is not null)
        {
            failureReason = null;
            return true;
        }

        failureReason = $"NPC '{npc.Id}' level {npc.Level} has no encounter rule.";
        return false;
    }

    public bool TryCreateBattle(
        WorldNpcDefinition npc,
        out BattleDefinition? battle,
        out string? failureReason)
    {
        var rule = ResolveRule(npc);
        if (rule is null)
        {
            battle = null;
            failureReason = $"NPC '{npc.Id}' level {npc.Level} has no encounter rule.";
            return false;
        }

        battle = new BattleDefinition
        {
            Id = $"world_npc_{SanitizeId(npc.Id)}",
            Name = Format(rule.NameFormat, npc),
            MapId = rule.MapId,
            Music = rule.Music,
            RequiredCharacterIds = [],
            Participants = rule.PlayerParticipants,
            RandomParticipants = rule.Enemies
                .Select(enemy => new BattleRandomParticipantDefinition
                {
                    Position = enemy.Position,
                    Team = enemy.Team,
                    Facing = enemy.Facing,
                    Name = Format(enemy.NameFormat, npc),
                    Tier = enemy.Tier,
                    Model = FormatOptional(enemy.Model, npc),
                    Boss = enemy.Boss,
                })
                .ToArray(),
        };
        failureReason = null;
        return true;
    }

    private WorldNpcEncounterRuleDefinition? ResolveRule(WorldNpcDefinition npc) =>
        _content.GetWorldNpcEncounterRules()
            .Where(rule => npc.Level >= rule.MinNpcLevel)
            .Where(rule => rule.MaxNpcLevel is null || npc.Level <= rule.MaxNpcLevel.Value)
            .OrderByDescending(rule => rule.Priority)
            .ThenByDescending(rule => rule.MinNpcLevel)
            .ThenBy(rule => rule.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    private static string Format(string template, WorldNpcDefinition npc)
    {
        template = string.IsNullOrWhiteSpace(template) ? "{npcName}" : template;
        return template
            .Replace("{npcId}", npc.Id, StringComparison.Ordinal)
            .Replace("{npcName}", npc.Name, StringComparison.Ordinal)
            .Replace("{npcZone}", npc.ZoneId, StringComparison.Ordinal)
            .Replace("{npcLevel}", npc.Level.ToString(), StringComparison.Ordinal);
    }

    private static string? FormatOptional(string? template, WorldNpcDefinition npc) =>
        string.IsNullOrWhiteSpace(template) ? null : Format(template, npc);

    private static string SanitizeId(string id)
    {
        var chars = id.Trim()
            .Select(static character =>
                char.IsLetterOrDigit(character) || character is '_' or '-' or '.'
                    ? character
                    : '_')
            .ToArray();
        return new string(chars);
    }
}
