using System.Text.RegularExpressions;

namespace Game.Tests.Architecture;

/// <summary>宿主越权写状态的违规分类。</summary>
public enum HostStateViolationKind
{
    /// <summary>调用 GameState 聚合根的整块替换方法（State.SetXxx）。</summary>
    AggregateStateReplacement,

    /// <summary>直接或经局部变量调用 GameState 子状态的禁区 mutation 方法。</summary>
    ForbiddenSubstateMutation,

    /// <summary>对 State 链上的属性赋值。</summary>
    StateChainAssignment,
}

public sealed record HostStateViolation(
    HostStateViolationKind Kind,
    string FilePath,
    int LineNumber,
    string LineText,
    string Detail)
{
    public override string ToString() =>
        $"{Kind}: {FilePath}:{LineNumber}: {Detail} :: {LineText.Trim()}";
}

/// <summary>
/// 宿主（src/Game.Godot）越权写状态扫描器。
///
/// 能力边界（写入架构文档的口径）：
/// - 覆盖：Game/Game.Session/_session/Session 前缀的 <c>State.*</c> 访问链、
///   同文件内 <c>var x = ...State.&lt;Sub&gt;[.Prop]</c> 的单级局部变量中转、State 链赋值。
/// - 拦截的写操作是<strong>显式禁区</strong>（见 <see cref="ForbiddenMutationMethods"/>）：
///   每项对应一条已确认的状态所有权规则；新确认一条就增加一项（只收紧，不放宽）。
///   禁区之外的调用不在本守卫覆盖范围内，不得把禁区当作"白名单"解释。
/// - 不覆盖：跨方法/跨类型传递状态对象后再调用（无数据流跟踪）、反射调用。
///   需要更强分析时另行立项，不在本守卫静默放行。
/// </summary>
internal static class HostStateMutationScanner
{
    /// <summary>
    /// 宿主禁区：GameState 子状态上已确认的 mutation 方法。
    /// 依据 architecture-boundaries-and-migration.md §2：宿主不得直接修改
    /// GameState 子对象绕过 Application service。
    /// </summary>
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> ForbiddenMutationMethods =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            // 活动周期重置会改写活动事实（LastDailyReset/LastWeeklyReset、Records、积分），
            // 必须经 ActivityService.EnsurePeriodReset 触发。
            ["Activities"] = ["TryDailyReset", "TryWeeklyReset"],
        };

    /// <summary>状态访问前缀：静态入口与已见的会话字段。仅用于宿主层扫描。</summary>
    private const string StateAccessPrefix = @"(?:Game\.Session|Game|_session|Session)\.State\.";

    /// <summary>B1：GameState 聚合根整块替换调用。</summary>
    private static readonly Regex AggregateSetCall = new(
        StateAccessPrefix + @"Set[A-Z]\w*\s*\(",
        RegexOptions.Compiled);

    /// <summary>B2：State 链上的方法调用，取第一段（子状态）与最后一段（方法）。</summary>
    private static readonly Regex SubstateCall = new(
        StateAccessPrefix + @"(\w+)(?:\.\w+)*\.(\w+)\s*\(",
        RegexOptions.Compiled);

    /// <summary>B3：State 链赋值（含 X.Y = 形式；排除 == / != / =>）。</summary>
    private static readonly Regex StateChainAssignment = new(
        StateAccessPrefix + @"[\w.]*\s*=(?![=>])",
        RegexOptions.Compiled);

    /// <summary>局部变量绑定：var x = ...State.&lt;Sub&gt;[.Prop][;.]（行首声明形式）。</summary>
    private static readonly Regex LocalStateBinding = new(
        @"^\s*(?:var\s+|[\w.]+(?:<[^>]+>)?(?:\[\])?\s+)(\w+)\s*=\s*" +
        StateAccessPrefix + @"(\w+)",
        RegexOptions.Compiled);

    public static IReadOnlyList<HostStateViolation> Scan(string gameGodotRoot)
    {
        if (!Directory.Exists(gameGodotRoot))
        {
            throw new DirectoryNotFoundException($"Game.Godot source root not found: {gameGodotRoot}");
        }

        var violations = new List<HostStateViolation>();
        foreach (var file in Directory.EnumerateFiles(gameGodotRoot, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal) ||
                normalized.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            ScanFile(file, File.ReadAllLines(file), violations);
        }

        return violations;
    }

    private static void ScanFile(string filePath, string[] lines, List<HostStateViolation> violations)
    {
        // Pass 1: 本文件内的 State 子状态局部变量绑定（单文件近似作用域）。
        var bindings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            foreach (Match match in LocalStateBinding.Matches(line))
            {
                var variable = match.Groups[1].Value;
                var substate = match.Groups[2].Value;
                if (!substate.StartsWith("Set", StringComparison.Ordinal))
                {
                    bindings[variable] = substate;
                }
            }
        }

        // Pass 2: 逐行检查三类越权写。
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];

            if (AggregateSetCall.IsMatch(line))
            {
                violations.Add(new HostStateViolation(
                    HostStateViolationKind.AggregateStateReplacement,
                    filePath,
                    index + 1,
                    line,
                    "host code must not call GameState.SetXxx; route through the owning Application service"));
                continue;
            }

            if (StateChainAssignment.IsMatch(line))
            {
                violations.Add(new HostStateViolation(
                    HostStateViolationKind.StateChainAssignment,
                    filePath,
                    index + 1,
                    line,
                    "host code must not assign through the GameState chain"));
                continue;
            }

            foreach (Match match in SubstateCall.Matches(line))
            {
                TryAddMutationViolation(
                    violations,
                    filePath,
                    index + 1,
                    line,
                    substate: match.Groups[1].Value,
                    method: match.Groups[2].Value);
            }

            foreach (var binding in bindings)
            {
                var relayCall = new Regex(
                    $@"\b{Regex.Escape(binding.Key)}\.(\w+)\s*\(",
                    RegexOptions.Compiled);
                foreach (Match match in relayCall.Matches(line))
                {
                    TryAddMutationViolation(
                        violations,
                        filePath,
                        index + 1,
                        line,
                        substate: binding.Value,
                        method: match.Groups[1].Value);
                }
            }
        }
    }

    private static void TryAddMutationViolation(
        List<HostStateViolation> violations,
        string filePath,
        int lineNumber,
        string line,
        string substate,
        string method)
    {
        if (ForbiddenMutationMethods.TryGetValue(substate, out var forbidden) &&
            forbidden.Contains(method, StringComparer.Ordinal))
        {
            violations.Add(new HostStateViolation(
                HostStateViolationKind.ForbiddenSubstateMutation,
                filePath,
                lineNumber,
                line,
                $"{substate}.{method} mutates game facts owned by an Application service; " +
                "host UI must not call it directly"));
        }
    }
}
