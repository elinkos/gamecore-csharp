using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;

namespace Game.Application;

public sealed record BattleReport(
    string RunId,
    string BattleId,
    string Source,
    string Outcome,
    ClockRecord StartedAt,
    ClockRecord CompletedAt,
    IReadOnlyList<string> SelectedCharacterIds,
    string? EncounterId,
    BattleHistorySettlement? Settlement,
    BattleHistoryProjection? Projection,
    BattleHistorySessionSummary? Session,
    IReadOnlyList<BattleHistoryEntry> Entries)
{
    public bool IsWin => string.Equals(Outcome, BattleResultProjectionOutcomes.Win, StringComparison.Ordinal);

    public bool HasProjection => Projection?.HasProjection == true;
}

public sealed record BattleReportCollectionView(
    string Summary,
    IReadOnlyList<BattleReportListItemView> Items);

public sealed record BattleReportListItemView(
    string RunId,
    string Title,
    string Subtitle,
    string OutcomeText,
    string OutcomeKind,
    string TimeText);

public sealed record BattleReportDetailView(
    string RunId,
    string Title,
    string Summary,
    string OutcomeText,
    string OutcomeKind,
    string TimeText,
    string SourceText,
    string BattleText,
    string? EncounterText,
    string SelectedCharactersText,
    IReadOnlyList<string> SettlementLines,
    IReadOnlyList<string> ProjectionLines,
    IReadOnlyList<string> ReplayDiagnosticLines,
    IReadOnlyList<string> SessionLines,
    IReadOnlyList<string> EntryLines);

public sealed class BattleReportService
{
    private readonly GameSession _session;

    public BattleReportService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    public IReadOnlyList<BattleReport> GetReports() =>
        _session.State.BattleHistory.Entries
            .GroupBy(static entry => entry.RunId, StringComparer.Ordinal)
            .Select(BuildReport)
            .OrderByDescending(static report => report.CompletedAt.Year)
            .ThenByDescending(static report => report.CompletedAt.Month)
            .ThenByDescending(static report => report.CompletedAt.Day)
            .ThenByDescending(static report => report.CompletedAt.TimeSlot)
            .ThenByDescending(static report => report.Entries.Max(static entry => entry.EntryNumber))
            .ToArray();

    public BattleReport GetReport(string runId) =>
        TryGetReport(runId)
        ?? throw new InvalidOperationException($"Battle report '{runId}' was not found.");

    public BattleReportCollectionView GetReportCollectionView()
    {
        var reports = GetReports();
        var wins = reports.Count(static report => report.IsWin);
        var losses = reports.Count(static report =>
            string.Equals(report.Outcome, BattleResultProjectionOutcomes.Lose, StringComparison.Ordinal));
        var summary = reports.Count == 0
            ? "当前没有战斗记录。"
            : $"共 {reports.Count} 场战斗，胜 {wins}，败 {losses}。";

        return new BattleReportCollectionView(
            summary,
            reports.Select(ToListItemView).ToArray());
    }

    public BattleReportDetailView GetReportDetailView(string runId) =>
        ToDetailView(GetReport(runId));

    public BattleReport? TryGetReport(string runId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        var normalizedRunId = runId.Trim();
        var entries = _session.State.BattleHistory.Entries
            .Where(entry => string.Equals(entry.RunId, normalizedRunId, StringComparison.Ordinal))
            .ToArray();
        return entries.Length == 0
            ? null
            : BuildReport(entries);
    }

    private BattleReportListItemView ToListItemView(BattleReport report)
    {
        var battleText = ResolveBattleName(report.BattleId);
        var encounterText = ResolveEncounterName(report.EncounterId);
        var title = string.IsNullOrWhiteSpace(encounterText) ||
            string.Equals(encounterText, battleText, StringComparison.Ordinal)
                ? battleText
                : $"{encounterText} / {battleText}";
        var selectedText = report.SelectedCharacterIds.Count == 0
            ? "未记录出战"
            : $"{report.SelectedCharacterIds.Count} 人出战";
        var rewardText = report.Settlement is null
            ? "无普通结算"
            : FormatSettlementSummary(report.Settlement);

        return new BattleReportListItemView(
            report.RunId,
            title,
            $"{FormatSource(report.Source)} · {selectedText} · {rewardText}",
            FormatOutcome(report.Outcome),
            BattleResultProjectionOutcomes.Normalize(report.Outcome),
            FormatClock(report.CompletedAt));
    }

    private BattleReportDetailView ToDetailView(BattleReport report)
    {
        var battleText = $"{ResolveBattleName(report.BattleId)} ({report.BattleId})";
        var encounterName = ResolveEncounterName(report.EncounterId);
        var encounterText = string.IsNullOrWhiteSpace(report.EncounterId)
            ? null
            : $"{(string.IsNullOrWhiteSpace(encounterName) ? report.EncounterId : encounterName)} ({report.EncounterId})";
        var title = string.IsNullOrWhiteSpace(encounterName) ||
            string.Equals(encounterName, ResolveBattleName(report.BattleId), StringComparison.Ordinal)
                ? ResolveBattleName(report.BattleId)
                : $"{encounterName} / {ResolveBattleName(report.BattleId)}";
        var summary = report.Entries.Count == 1
            ? "记录了 1 条战斗事件。"
            : $"记录了 {report.Entries.Count} 条战斗事件。";

        return new BattleReportDetailView(
            report.RunId,
            title,
            summary,
            FormatOutcome(report.Outcome),
            BattleResultProjectionOutcomes.Normalize(report.Outcome),
            FormatClock(report.CompletedAt),
            FormatSource(report.Source),
            battleText,
            encounterText,
            FormatSelectedCharacters(report.SelectedCharacterIds),
            FormatSettlementLines(report.Settlement),
            FormatProjectionLines(report.Projection),
            FormatReplayDiagnosticLines(_session.BattleReplayDiagnosticService.Inspect(report)),
            FormatSessionLines(report.Session),
            report.Entries.Select(FormatEntryLine).ToArray());
    }

    private static BattleReport BuildReport(IGrouping<string, BattleHistoryEntry> group) =>
        BuildReport(group.ToArray());

    private static BattleReport BuildReport(IReadOnlyList<BattleHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count == 0)
        {
            throw new InvalidOperationException("Cannot build a battle report from an empty entry set.");
        }

        var orderedEntries = entries
            .OrderBy(static entry => entry.EntryNumber)
            .ToArray();
        var primaryEntry = orderedEntries.FirstOrDefault(static entry => entry.Kind == BattleHistoryEntryKinds.Completion)
            ?? orderedEntries[0];
        var projectionEntry = orderedEntries.LastOrDefault(static entry => entry.Projection is not null);
        var sessionEntry = orderedEntries.LastOrDefault(static entry => entry.Session is not null);
        var selectedCharacterIds = orderedEntries
            .SelectMany(static entry => entry.SelectedCharacterIds)
            .Where(static id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new BattleReport(
            primaryEntry.RunId,
            primaryEntry.BattleId,
            primaryEntry.Source,
            ResolveOutcome(orderedEntries),
            orderedEntries[0].Timestamp,
            orderedEntries[^1].Timestamp,
            selectedCharacterIds,
            orderedEntries.LastOrDefault(static entry => !string.IsNullOrWhiteSpace(entry.EncounterId))?.EncounterId,
            orderedEntries.LastOrDefault(static entry => entry.Settlement is not null)?.Settlement,
            projectionEntry?.Projection,
            sessionEntry?.Session,
            orderedEntries);
    }

    private static string ResolveOutcome(IReadOnlyList<BattleHistoryEntry> entries) =>
        entries.FirstOrDefault(static entry => entry.Kind == BattleHistoryEntryKinds.Completion)?.Outcome
        ?? entries[0].Outcome;

    private string ResolveBattleName(string battleId) =>
        _session.ContentRepository.TryGetBattle(battleId, out var battle) &&
        !string.IsNullOrWhiteSpace(battle.Name)
            ? battle.Name
            : battleId;

    private string? ResolveEncounterName(string? encounterId)
    {
        if (string.IsNullOrWhiteSpace(encounterId))
        {
            return null;
        }

        return _session.ContentRepository.TryGetBattleEncounter(encounterId, out var encounter) &&
            !string.IsNullOrWhiteSpace(encounter.Name)
                ? encounter.Name
                : encounterId;
    }

    private string FormatSelectedCharacters(IReadOnlyList<string> characterIds)
    {
        if (characterIds.Count == 0)
        {
            return "未记录出战角色。";
        }

        return string.Join("、", characterIds.Select(ResolveCharacterName));
    }

    private string ResolveCharacterName(string characterId)
    {
        if (_session.State.Party.TryGetCharacter(characterId, out var character))
        {
            return character.Name;
        }

        return _session.ContentRepository.TryGetCharacter(characterId, out var definition)
            ? definition.Name
            : characterId;
    }

    private IReadOnlyList<string> FormatSettlementLines(BattleHistorySettlement? settlement)
    {
        if (settlement is null)
        {
            return ["未记录普通胜利结算。"];
        }

        var lines = new List<string>();
        if (settlement.ExperiencePerMember > 0)
        {
            lines.Add($"经验：每名出战角色 +{settlement.ExperiencePerMember}");
        }

        if (settlement.Silver > 0)
        {
            lines.Add($"银两：+{settlement.Silver}");
        }

        if (settlement.Gold > 0)
        {
            lines.Add($"元宝：+{settlement.Gold}");
        }

        foreach (var drop in settlement.Drops)
        {
            lines.Add($"掉落：{FormatRewardDrop(drop)}");
        }

        if (lines.Count == 0)
        {
            lines.Add("本场没有额外结算奖励。");
        }

        return lines;
    }

    private IReadOnlyList<string> FormatProjectionLines(BattleHistoryProjection? projection)
    {
        if (projection is null)
        {
            return ["未记录世界回写。"];
        }

        if (!projection.HasProjection)
        {
            return ["没有匹配的结果投影。"];
        }

        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(projection.JournalLog))
        {
            lines.Add($"日志：{projection.JournalLog}");
        }

        if (!string.IsNullOrWhiteSpace(projection.FlowType))
        {
            var target = string.IsNullOrWhiteSpace(projection.FlowTargetId)
                ? string.Empty
                : $" -> {projection.FlowTargetId}";
            lines.Add($"后续：{FormatFlowType(projection.FlowType)}{target}");
        }

        if (projection.EffectCount > 0)
        {
            lines.Add($"世界效果：{projection.EffectCount} 项");
        }

        if (lines.Count == 0)
        {
            lines.Add("已匹配结果投影，但没有额外说明。");
        }

        return lines;
    }

    private static IReadOnlyList<string> FormatReplayDiagnosticLines(
        BattleReplayDiagnosticReport diagnostics)
    {
        var lines = new List<string>(diagnostics.SummaryLines);
        foreach (var issue in diagnostics.Issues.Take(8))
        {
            var commandText = issue.CommandIndex is null
                ? string.Empty
                : $" #{issue.CommandIndex}:{issue.CommandKind}";
            lines.Add($"[{issue.Severity}] {issue.Code}{commandText} - {issue.Message}");
        }

        if (diagnostics.Issues.Count > 8)
        {
            lines.Add($"... {diagnostics.Issues.Count - 8} more replay diagnostic issues.");
        }

        return lines;
    }

    private string FormatEntryLine(BattleHistoryEntry entry) =>
        $"#{entry.EntryNumber} {FormatEntryKind(entry.Kind)} · {FormatSource(entry.Source)} · {FormatOutcome(entry.Outcome)} · {FormatClock(entry.Timestamp)}";

    private static IReadOnlyList<string> FormatSessionLines(BattleHistorySessionSummary? session)
    {
        if (session is null)
        {
            return ["未记录战斗会话摘要。"];
        }

        var lines = new List<string>
        {
            $"战场：{session.GridWidth}x{session.GridHeight}，拓扑 {session.Topology}",
            $"进度：tick {session.Tick}，行动 {session.ActionCount}，事件 {session.EventCount}",
        };

        var defeatedCount = session.FinalUnits.Count(static unit => !unit.IsAlive);
        lines.Add($"单位：{session.FinalUnits.Count} 个，倒下 {defeatedCount} 个");

        var teamParts = session.FinalUnits
            .GroupBy(static unit => unit.Team)
            .OrderBy(static group => group.Key)
            .Select(static group => $"队伍 {group.Key} {group.Count(static unit => unit.IsAlive)}/{group.Count()} 存活")
            .ToArray();
        if (teamParts.Length > 0)
        {
            lines.Add($"队伍：{string.Join("；", teamParts)}");
        }

        lines.Add(session.EventCounts.Count == 0
            ? "事件统计：无"
            : "事件统计：" + string.Join("，", session.EventCounts
                .OrderByDescending(static count => count.Count)
                .ThenBy(static count => count.Kind, StringComparer.Ordinal)
                .Select(static count => $"{count.Kind} x{count.Count}")));

        foreach (var unit in session.FinalUnits
            .OrderBy(static unit => unit.Team)
            .ThenBy(static unit => unit.UnitId, StringComparer.Ordinal)
            .Take(6))
        {
            var stateText = unit.IsAlive ? "存活" : "倒下";
            var buffText = unit.BuffIds.Count == 0 ? string.Empty : $"，Buff {unit.BuffIds.Count}";
            lines.Add($"终态：{unit.Name} HP {unit.Hp}/{unit.MaxHp} MP {unit.Mp}/{unit.MaxMp} 怒 {unit.Rage}，{stateText}{buffText}");
        }

        foreach (var trace in session.EventTrace.Take(8))
        {
            lines.Add($"事件流：#{trace.Index} {FormatSessionEventTrace(trace)}");
        }

        if (session.EventTrace.Count < session.EventCount)
        {
            lines.Add($"事件流仅保存前 {session.EventTrace.Count} 条，完整事件数 {session.EventCount}。");
        }

        return lines;
    }

    private static string FormatSessionEventTrace(BattleHistoryEventTrace trace)
    {
        var parts = new List<string> { trace.Kind, trace.UnitId };
        if (!string.IsNullOrWhiteSpace(trace.SkillName))
        {
            parts.Add(trace.SkillName!);
        }
        else if (!string.IsNullOrWhiteSpace(trace.SkillId))
        {
            parts.Add(trace.SkillId!);
        }

        if (trace.Damage is { } damage)
        {
            parts.Add(trace.IsCritical ? $"暴击伤害 {damage}" : $"伤害 {damage}");
        }

        var restoredHp = trace.RestoredHp;
        var restoredMp = trace.RestoredMp;
        if (restoredHp is not null || restoredMp is not null)
        {
            parts.Add($"恢复 HP {restoredHp ?? 0} MP {restoredMp ?? 0}");
        }

        if (!string.IsNullOrWhiteSpace(trace.Detail))
        {
            parts.Add(trace.Detail!);
        }

        if (!string.IsNullOrWhiteSpace(trace.Timing))
        {
            parts.Add(trace.Timing!);
        }

        return string.Join(" / ", parts);
    }

    private string FormatRewardDrop(BattleHistoryRewardDrop drop)
    {
        var contentName = ResolveContentName(drop.ContentId);
        var quantityText = drop.Quantity > 1 ? $" x{drop.Quantity}" : string.Empty;
        var rollText = drop.Rolls.Count == 0
            ? string.Empty
            : $"，词条 {drop.Rolls.Count} 项";
        return $"{contentName}{quantityText}{rollText}";
    }

    private string ResolveContentName(string contentId)
    {
        if (_session.ContentRepository.TryGetItem(contentId, out var item))
        {
            return item.Name;
        }

        if (_session.ContentRepository.TryGetEquipment(contentId, out var equipment))
        {
            return equipment.Name;
        }

        return contentId;
    }

    private static string FormatSettlementSummary(BattleHistorySettlement settlement)
    {
        var parts = new List<string>();
        if (settlement.ExperiencePerMember > 0)
        {
            parts.Add($"经验 +{settlement.ExperiencePerMember}/人");
        }

        if (settlement.Silver > 0)
        {
            parts.Add($"银两 +{settlement.Silver}");
        }

        if (settlement.Gold > 0)
        {
            parts.Add($"元宝 +{settlement.Gold}");
        }

        if (settlement.Drops.Count > 0)
        {
            parts.Add($"掉落 {settlement.Drops.Count}");
        }

        return parts.Count == 0 ? "无额外奖励" : string.Join("，", parts);
    }

    private static string FormatClock(ClockRecord record) =>
        ClockFormatter.FormatLogPrefixCn(ClockState.Restore(record));

    private static string FormatOutcome(string outcome) =>
        BattleResultProjectionOutcomes.Normalize(outcome) switch
        {
            BattleResultProjectionOutcomes.Win => "胜利",
            BattleResultProjectionOutcomes.Lose => "失败",
            BattleResultProjectionOutcomes.Timeout => "超时",
            _ => outcome,
        };

    private static string FormatSource(string source) =>
        source switch
        {
            BattleHistorySources.Ordinary => "普通战斗",
            BattleHistorySources.Generated => "随机战斗",
            BattleHistorySources.Arena => "擂台",
            BattleHistorySources.Zhenlongqiju => "珍珑棋局",
            BattleHistorySources.Encounter => "遭遇",
            BattleHistorySources.Story => "剧情",
            _ => source,
        };

    private static string FormatEntryKind(string kind) =>
        kind switch
        {
            BattleHistoryEntryKinds.Completion => "战斗完成",
            BattleHistoryEntryKinds.EncounterProjection => "结果回写",
            _ => kind,
        };

    private static string FormatFlowType(string type) =>
        InteractionFlowTypes.Normalize(type) switch
        {
            InteractionFlowTypes.Map => "地图",
            InteractionFlowTypes.Story => "剧情",
            InteractionFlowTypes.Shop => "商店",
            InteractionFlowTypes.Chest => "储物箱",
            InteractionFlowTypes.Battle => "战斗",
            _ => type,
        };
}
