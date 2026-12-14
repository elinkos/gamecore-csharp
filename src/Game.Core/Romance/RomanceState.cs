using Game.Core.Persistence;

namespace Game.Core.Romance;

public enum RomanceStage
{
    Broken = -1,
    None = 0,
    Acquainted = 1,
    Bond = 2,
    Intimate = 3,
    Confession = 4,
    Locked = 5,
    EndingCandidate = 6,
}

public static class RomanceStageIds
{
    public const string None = "none";
    public const string Acquainted = "acquainted";
    public const string Bond = "bond";
    public const string Intimate = "intimate";
    public const string Confession = "confession";
    public const string Locked = "locked";
    public const string Broken = "broken";
    public const string EndingCandidate = "ending_candidate";

    public static RomanceStage Parse(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        return value.Trim().ToLowerInvariant() switch
        {
            None or "无" => RomanceStage.None,
            Acquainted or "初识" => RomanceStage.Acquainted,
            Bond or "羁绊" or "bonded" => RomanceStage.Bond,
            Intimate or "亲密" => RomanceStage.Intimate,
            Confession or "告白" or "confessed" => RomanceStage.Confession,
            Locked or "锁线" or "lock" => RomanceStage.Locked,
            Broken or "决裂" or "break" => RomanceStage.Broken,
            EndingCandidate or "candidate" or "结局候选" => RomanceStage.EndingCandidate,
            var unknown => throw new InvalidOperationException($"Unsupported romance stage '{unknown}'."),
        };
    }

    public static string ToId(RomanceStage stage) =>
        stage switch
        {
            RomanceStage.None => None,
            RomanceStage.Acquainted => Acquainted,
            RomanceStage.Bond => Bond,
            RomanceStage.Intimate => Intimate,
            RomanceStage.Confession => Confession,
            RomanceStage.Locked => Locked,
            RomanceStage.Broken => Broken,
            RomanceStage.EndingCandidate => EndingCandidate,
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null),
        };
}

public sealed class RomanceState
{
    private readonly Dictionary<string, RomanceTargetState> _targets = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, RomanceTargetState> Targets => _targets;

    public static RomanceState Restore(RomanceStateRecord? record)
    {
        var state = new RomanceState();
        foreach (var (targetId, targetRecord) in record?.Targets ?? new Dictionary<string, RomanceTargetRecord>())
        {
            var target = RomanceTargetState.Restore(targetId, targetRecord);
            state._targets[target.TargetId] = target;
        }

        return state;
    }

    public RomanceTargetState GetOrCreateTarget(string targetId)
    {
        targetId = NormalizeId(targetId);
        if (_targets.TryGetValue(targetId, out var target))
        {
            return target;
        }

        target = new RomanceTargetState(targetId);
        _targets.Add(targetId, target);
        return target;
    }

    public bool TryGetTarget(string targetId, out RomanceTargetState? target)
    {
        targetId = NormalizeId(targetId);
        return _targets.TryGetValue(targetId, out target);
    }

    public int GetAffection(string targetId) =>
        TryGetTarget(targetId, out var target) && target is not null ? target.Affection : 0;

    public int GetTrust(string targetId) =>
        TryGetTarget(targetId, out var target) && target is not null ? target.Trust : 0;

    public int GetJealousy(string targetId) =>
        TryGetTarget(targetId, out var target) && target is not null ? target.Jealousy : 0;

    public RomanceStage GetStage(string targetId) =>
        TryGetTarget(targetId, out var target) && target is not null ? target.Stage : RomanceStage.None;

    public bool HasFlag(string targetId, string flag) =>
        TryGetTarget(targetId, out var target) && target is not null && target.HasFlag(flag);

    public void ChangeAffection(string targetId, int delta) =>
        GetOrCreateTarget(targetId).ChangeAffection(delta);

    public void ChangeTrust(string targetId, int delta) =>
        GetOrCreateTarget(targetId).ChangeTrust(delta);

    public void ChangeJealousy(string targetId, int delta) =>
        GetOrCreateTarget(targetId).ChangeJealousy(delta);

    public void SetStage(string targetId, RomanceStage stage) =>
        GetOrCreateTarget(targetId).SetStage(stage);

    public void SetFlag(string targetId, string flag) =>
        GetOrCreateTarget(targetId).SetFlag(flag);

    public void ClearFlag(string targetId, string flag)
    {
        if (TryGetTarget(targetId, out var target) && target is not null)
        {
            target.ClearFlag(flag);
        }
    }

    public IReadOnlyList<RomanceTargetState> GetEndingCandidates(int minAffection = 700) =>
        _targets.Values
            .Where(target => target.Stage is RomanceStage.Locked or RomanceStage.EndingCandidate &&
                target.Affection >= minAffection)
            .OrderByDescending(static target => target.Affection)
            .ThenByDescending(static target => target.Trust)
            .ThenBy(static target => target.Jealousy)
            .ThenBy(static target => target.TargetId, StringComparer.Ordinal)
            .ToArray();

    public bool HasConflict(int minAffection = 650, RomanceStage minStage = RomanceStage.Intimate) =>
        _targets.Values.Count(target =>
            target.Stage != RomanceStage.Broken &&
            target.Stage >= minStage &&
            target.Affection >= minAffection) >= 2;

    public RomanceStateRecord ToRecord() =>
        new(
            _targets
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(
                    static pair => pair.Key,
                    static pair => pair.Value.ToRecord(),
                    StringComparer.Ordinal));

    public static string NormalizeId(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return id.Trim();
    }
}

public sealed class RomanceTargetState
{
    public const int MinValue = 0;
    public const int MaxValue = 1000;

    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

    public RomanceTargetState(string targetId)
    {
        TargetId = RomanceState.NormalizeId(targetId);
    }

    public string TargetId { get; }

    public int Affection { get; private set; }

    public int Trust { get; private set; }

    public int Jealousy { get; private set; }

    public RomanceStage Stage { get; private set; }

    public IReadOnlySet<string> Flags => _flags;

    public static RomanceTargetState Restore(string targetId, RomanceTargetRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        var state = new RomanceTargetState(targetId);
        state.SetAffection(record.Affection);
        state.SetTrust(record.Trust);
        state.SetJealousy(record.Jealousy);
        state.SetStage(record.Stage);
        foreach (var flag in record.Flags ?? [])
        {
            state.SetFlag(flag);
        }

        return state;
    }

    public void ChangeAffection(int delta) => SetAffection(checked(Affection + delta));

    public void ChangeTrust(int delta) => SetTrust(checked(Trust + delta));

    public void ChangeJealousy(int delta) => SetJealousy(checked(Jealousy + delta));

    public void SetAffection(int value) => Affection = Clamp(value);

    public void SetTrust(int value) => Trust = Clamp(value);

    public void SetJealousy(int value) => Jealousy = Clamp(value);

    public void SetStage(RomanceStage stage)
    {
        if (!Enum.IsDefined(stage))
        {
            throw new ArgumentOutOfRangeException(nameof(stage), stage, null);
        }

        Stage = stage;
    }

    public bool HasFlag(string flag)
    {
        flag = NormalizeFlag(flag);
        return _flags.Contains(flag);
    }

    public void SetFlag(string flag) => _flags.Add(NormalizeFlag(flag));

    public void ClearFlag(string flag) => _flags.Remove(NormalizeFlag(flag));

    public RomanceTargetRecord ToRecord() =>
        new(
            Affection,
            Trust,
            Jealousy,
            Stage,
            _flags.OrderBy(static flag => flag, StringComparer.Ordinal).ToArray());

    private static int Clamp(int value) => Math.Clamp(value, MinValue, MaxValue);

    private static string NormalizeFlag(string flag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(flag);
        return flag.Trim();
    }
}
