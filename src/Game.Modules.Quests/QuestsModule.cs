using System.Text.Json;
using System.Text.Json.Serialization;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;

namespace Game.Modules.Quests;

public enum QuestStatus
{
    Locked = 0,
    Active = 1,
    ReadyToClaim = 2,
    Completed = 3,
    Failed = 4,
}

public sealed record QuestObjectiveDefinition(
    string Id,
    string EventKey,
    int TargetCount = 1,
    string? Description = null);

public sealed record QuestDefinition(
    string Id,
    string Title,
    IReadOnlyList<QuestObjectiveDefinition> Objectives,
    IReadOnlyList<string>? PrerequisiteQuestIds = null,
    bool AutoActivateWhenUnlocked = true);

public sealed record QuestProgressChangedEvent(string QuestId, string ObjectiveId, int Current, int Target);
public sealed record QuestStatusChangedEvent(string QuestId, QuestStatus Status);

public sealed record QuestProgressRecord(
    string QuestId,
    QuestStatus Status,
    IReadOnlyDictionary<string, int> ObjectiveCounts);

public sealed record QuestsSnapshot(IReadOnlyList<QuestProgressRecord> Quests);

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(QuestsSnapshot))]
public partial class QuestsJsonContext : JsonSerializerContext
{
    public static QuestsJsonContext PortableDefault { get; } = new(GameJson.CreateOptionsWithoutResolver());
}

/// <summary>
/// 跨品类通用任务/成就状态机：支持前置任务、多目标事件计数、主动接取/领取/失败与确定性快照（零题材耦合）。
/// </summary>
public sealed class QuestTracker
{
    public const string DefaultCapabilityId = "module.quests";
    public const string ProgressChangedTopic = "quests.progress.changed";
    public const string StatusChangedTopic = "quests.status.changed";

    private sealed class QuestEntry(
        QuestDefinition definition,
        Dictionary<string, QuestObjectiveDefinition> objectivesById,
        string[] prerequisites)
    {
        public QuestDefinition Definition { get; } = definition;
        public Dictionary<string, QuestObjectiveDefinition> ObjectivesById { get; } = objectivesById;
        public string[] Prerequisites { get; } = prerequisites;
    }

    private sealed class QuestState(QuestStatus status, Dictionary<string, int> counts)
    {
        public QuestStatus Status { get; set; } = status;
        public Dictionary<string, int> Counts { get; } = counts;
    }

    private readonly Dictionary<string, QuestEntry> _catalog = new(StringComparer.Ordinal);
    private readonly string[] _orderedQuestIds;
    private readonly Dictionary<string, QuestState> _states = new(StringComparer.Ordinal);
    private ModularRuntimeContext? _context;

    public QuestTracker(IEnumerable<QuestDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        foreach (var def in definitions)
        {
            ArgumentNullException.ThrowIfNull(def);
            ArgumentException.ThrowIfNullOrWhiteSpace(def.Id);
            ArgumentNullException.ThrowIfNull(def.Objectives);
            var qid = def.Id.Trim();
            if (_catalog.ContainsKey(qid))
            {
                throw new ArgumentException($"Duplicate quest ID '{qid}'.", nameof(definitions));
            }

            var objMap = new Dictionary<string, QuestObjectiveDefinition>(StringComparer.Ordinal);
            foreach (var obj in def.Objectives)
            {
                ArgumentNullException.ThrowIfNull(obj);
                ArgumentException.ThrowIfNullOrWhiteSpace(obj.Id);
                ArgumentException.ThrowIfNullOrWhiteSpace(obj.EventKey);
                if (obj.TargetCount < 1)
                {
                    throw new ArgumentOutOfRangeException(nameof(definitions), $"Objective '{obj.Id}' TargetCount must be >= 1.");
                }

                var oid = obj.Id.Trim();
                if (!objMap.TryAdd(oid, obj with { Id = oid, EventKey = obj.EventKey.Trim() }))
                {
                    throw new ArgumentException($"Duplicate objective '{oid}' in quest '{qid}'.", nameof(definitions));
                }
            }

            var prereqs = def.PrerequisiteQuestIds is null
                ? []
                : def.PrerequisiteQuestIds
                    .Where(static p => !string.IsNullOrWhiteSpace(p))
                    .Select(static p => p.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

            _catalog[qid] = new QuestEntry(def with { Id = qid }, objMap, prereqs);
        }

        _orderedQuestIds = [.. _catalog.Keys.OrderBy(static k => k, StringComparer.Ordinal)];
        ValidatePrerequisitesAndCycles();
        ResetStates();
    }

    internal void BindContext(ModularRuntimeContext? context) => _context = context;

    public QuestStatus GetStatus(string questId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        return _states.TryGetValue(questId.Trim(), out var st)
            ? st.Status
            : throw new KeyNotFoundException($"Unknown quest '{questId}'.");
    }

    public int GetObjectiveProgress(string questId, string objectiveId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectiveId);
        var qid = questId.Trim();
        var oid = objectiveId.Trim();
        if (!_catalog.TryGetValue(qid, out var entry) || !entry.ObjectivesById.ContainsKey(oid))
        {
            throw new KeyNotFoundException($"Unknown quest/objective '{qid}/{oid}'.");
        }

        return _states[qid].Counts.GetValueOrDefault(oid);
    }

    public bool TryActivate(string questId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        var qid = questId.Trim();
        if (!_catalog.TryGetValue(qid, out var entry))
        {
            throw new KeyNotFoundException($"Unknown quest '{qid}'.");
        }

        var st = _states[qid];
        if (st.Status != QuestStatus.Locked || !ArePrerequisitesCompleted(entry))
        {
            return false;
        }

        st.Status = entry.ObjectivesById.Count == 0 ? QuestStatus.ReadyToClaim : QuestStatus.Active;
        PublishStatus(qid, st.Status);
        return true;
    }

    /// <summary>向所有活跃任务广播事件键并累加命中目标进度，达标时自动切为 ReadyToClaim。</summary>
    public int RecordEvent(string eventKey, int amount = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventKey);
        if (amount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be >= 1.");
        }

        var needle = eventKey.Trim();
        var updated = 0;
        for (var q = 0; q < _orderedQuestIds.Length; q++)
        {
            var qid = _orderedQuestIds[q];
            var st = _states[qid];
            if (st.Status != QuestStatus.Active)
            {
                continue;
            }

            var entry = _catalog[qid];
            var questTouched = false;
            foreach (var obj in entry.Definition.Objectives)
            {
                if (st.Status != QuestStatus.Active)
                {
                    break;
                }

                if (!string.Equals(obj.EventKey, needle, StringComparison.Ordinal))
                {
                    continue;
                }

                var oid = obj.Id.Trim();
                var before = st.Counts.GetValueOrDefault(oid);
                if (before >= obj.TargetCount)
                {
                    continue;
                }

                var next = (int)Math.Min(obj.TargetCount, (long)before + amount);
                st.Counts[oid] = next;
                questTouched = true;
                updated++;
                _context?.Events.Publish(ProgressChangedTopic, new QuestProgressChangedEvent(qid, oid, next, obj.TargetCount));
            }

            if (questTouched && st.Status == QuestStatus.Active && AreAllObjectivesComplete(entry, st))
            {
                st.Status = QuestStatus.ReadyToClaim;
                PublishStatus(qid, QuestStatus.ReadyToClaim);
            }
        }

        return updated;
    }

    public bool TryClaim(string questId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        var qid = questId.Trim();
        if (!_catalog.ContainsKey(qid))
        {
            throw new KeyNotFoundException($"Unknown quest '{qid}'.");
        }

        var st = _states[qid];
        if (st.Status != QuestStatus.ReadyToClaim)
        {
            return false;
        }

        st.Status = QuestStatus.Completed;
        PublishStatus(qid, QuestStatus.Completed);
        UnlockDependents(suppressEvents: false);
        return true;
    }

    public bool TryFail(string questId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questId);
        var qid = questId.Trim();
        if (!_catalog.ContainsKey(qid))
        {
            throw new KeyNotFoundException($"Unknown quest '{qid}'.");
        }

        var st = _states[qid];
        if (st.Status is not (QuestStatus.Active or QuestStatus.ReadyToClaim))
        {
            return false;
        }

        st.Status = QuestStatus.Failed;
        PublishStatus(qid, QuestStatus.Failed);
        return true;
    }

    public QuestsSnapshot ToSnapshot()
    {
        var list = new List<QuestProgressRecord>(_states.Count);
        for (var i = 0; i < _orderedQuestIds.Length; i++)
        {
            var qid = _orderedQuestIds[i];
            var st = _states[qid];
            list.Add(new QuestProgressRecord(
                qid,
                st.Status,
                new SortedDictionary<string, int>(st.Counts, StringComparer.Ordinal)));
        }

        return new QuestsSnapshot(list);
    }

    public void Restore(QuestsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(snapshot.Quests);

        var staged = new Dictionary<string, QuestState>(StringComparer.Ordinal);
        var seenQuestIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rec in snapshot.Quests)
        {
            if (rec is null || string.IsNullOrWhiteSpace(rec.QuestId) || !Enum.IsDefined(rec.Status))
            {
                throw new InvalidDataException("QuestsSnapshot contains an invalid quest record.");
            }

            var qid = rec.QuestId.Trim();
            if (!seenQuestIds.Add(qid))
            {
                throw new InvalidDataException($"QuestsSnapshot contains duplicate quest ID '{qid}'.");
            }

            if (!_catalog.TryGetValue(qid, out var entry))
            {
                continue;
            }

            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var seenObjectiveIds = new HashSet<string>(StringComparer.Ordinal);
            if (rec.ObjectiveCounts is not null)
            {
                foreach (var (oid, val) in rec.ObjectiveCounts)
                {
                    if (string.IsNullOrWhiteSpace(oid) || val < 0)
                    {
                        throw new InvalidDataException($"QuestsSnapshot objective '{qid}/{oid}' is invalid (value={val}).");
                    }

                    var key = oid.Trim();
                    if (!seenObjectiveIds.Add(key))
                    {
                        throw new InvalidDataException($"QuestsSnapshot contains duplicate objective '{qid}/{key}'.");
                    }

                    if (entry.ObjectivesById.TryGetValue(key, out var obj))
                    {
                        counts[key] = Math.Min(val, obj.TargetCount);
                    }
                }
            }

            staged[qid] = new QuestState(rec.Status, counts);
        }

        foreach (var qid in _orderedQuestIds)
        {
            if (!staged.ContainsKey(qid))
            {
                staged[qid] = new QuestState(
                    QuestStatus.Locked,
                    new Dictionary<string, int>(StringComparer.Ordinal));
            }
        }

        _states.Clear();
        foreach (var (qid, st) in staged) _states[qid] = st;
        UnlockDependents(suppressEvents: true);
    }

    private void ResetStates()
    {
        _states.Clear();
        for (var i = 0; i < _orderedQuestIds.Length; i++)
        {
            _states[_orderedQuestIds[i]] = new QuestState(QuestStatus.Locked, new Dictionary<string, int>(StringComparer.Ordinal));
        }

        UnlockDependents(suppressEvents: true);
    }

    private void UnlockDependents(bool suppressEvents)
    {
        var progressed = true;
        while (progressed)
        {
            progressed = false;
            for (var i = 0; i < _orderedQuestIds.Length; i++)
            {
                var qid = _orderedQuestIds[i];
                var entry = _catalog[qid];
                var st = _states[qid];
                if (st.Status == QuestStatus.Locked && entry.Definition.AutoActivateWhenUnlocked && ArePrerequisitesCompleted(entry))
                {
                    st.Status = entry.ObjectivesById.Count == 0 ? QuestStatus.ReadyToClaim : QuestStatus.Active;
                    if (!suppressEvents)
                    {
                        PublishStatus(qid, st.Status);
                    }

                    progressed = true;
                }
            }
        }
    }

    private bool ArePrerequisitesCompleted(QuestEntry entry)
    {
        for (var i = 0; i < entry.Prerequisites.Length; i++)
        {
            if (_states[entry.Prerequisites[i]].Status != QuestStatus.Completed)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreAllObjectivesComplete(QuestEntry entry, QuestState st)
    {
        foreach (var obj in entry.Definition.Objectives)
        {
            if (st.Counts.GetValueOrDefault(obj.Id.Trim()) < obj.TargetCount)
            {
                return false;
            }
        }

        return true;
    }

    private void PublishStatus(string questId, QuestStatus status) =>
        _context?.Events.Publish(StatusChangedTopic, new QuestStatusChangedEvent(questId, status));

    private void ValidatePrerequisitesAndCycles()
    {
        for (var i = 0; i < _orderedQuestIds.Length; i++)
        {
            var qid = _orderedQuestIds[i];
            var entry = _catalog[qid];
            foreach (var prereq in entry.Prerequisites)
            {
                if (!_catalog.ContainsKey(prereq))
                {
                    throw new ArgumentException($"Quest '{qid}' references unknown prerequisite '{prereq}'.");
                }
            }
        }

        var visit = new Dictionary<string, int>(StringComparer.Ordinal);
        void Dfs(string id)
        {
            if (visit.TryGetValue(id, out var s))
            {
                if (s == 1)
                {
                    throw new InvalidOperationException($"Cyclic quest prerequisite detected involving '{id}'.");
                }

                return;
            }

            visit[id] = 1;
            foreach (var prereq in _catalog[id].Prerequisites)
            {
                Dfs(prereq);
            }

            visit[id] = 2;
        }

        for (var i = 0; i < _orderedQuestIds.Length; i++)
        {
            Dfs(_orderedQuestIds[i]);
        }
    }
}

public sealed class QuestsCapability : IGameCapability
{
    public QuestsCapability(IEnumerable<QuestDefinition> definitions)
    {
        System = new QuestTracker(definitions);
    }

    public string Id => QuestTracker.DefaultCapabilityId;
    public int SchemaVersion => 1;
    public QuestTracker System { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        System.BindContext(context);
        context.RegisterService(System);
        context.RegisterService(this);
    }

    public void Teardown(ModularRuntimeContext context)
    {
        System.BindContext(null);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            System.ToSnapshot(),
            QuestsJsonContext.PortableDefault.QuestsSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(QuestsJsonContext.PortableDefault.QuestsSnapshot);
        System.Restore(snapshot);
    }
}
