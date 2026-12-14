using System.Text.RegularExpressions;

namespace Game.Tests.Architecture;

/// <summary>
/// 一条源码扫描规则：在某目录范围内的 .cs 文件上禁止命中的正则。
/// <para><see cref="ExcludedRelativeFiles"/> 是本规则的显式文件豁免（相对 root 的正斜杠路径）。
/// 每个豁免条目代表一个已登记、待收敛的存量点；豁免只允许移除（收紧），不允许增加。
/// </para>
/// </summary>
internal sealed record SourceScanRule(
    string Id,
    string Description,
    string Pattern,
    IReadOnlyList<string>? ExcludedRelativeFiles = null)
{
    public Regex Build() => new(Pattern, RegexOptions.Compiled, TimeSpan.FromSeconds(5));
}

internal sealed record SourceScanViolation(
    string RuleId,
    string FilePath,
    int LineNumber,
    string LineText)
{
    public override string ToString() => $"{RuleId}: {FilePath}:{LineNumber}: {LineText.Trim()}";
}

/// <summary>
/// 对目录树执行源码规则扫描的纯扫描器。生产检查与负例测试共用同一实现。
/// 排除 obj/ 与 bin/ 生成目录，只扫描 .cs 源文件。
/// <paramref name="excludedRelativeDirectories"/> 用于排除"规则定义场所"
/// （守卫自身的规则文本与负例样本所在目录）；排除必须是精确目录路径，
/// 不得用于隐藏真实业务代码中的违规。
/// </summary>
internal static class SourceRuleScanner
{
    public static IReadOnlyList<SourceScanViolation> Scan(
        string rootDirectory,
        IReadOnlyList<SourceScanRule> rules,
        IReadOnlyList<string>? excludedRelativeDirectories = null)
    {
        if (!Directory.Exists(rootDirectory))
        {
            throw new DirectoryNotFoundException($"Source root not found: {rootDirectory}");
        }

        var compiled = rules.Select(rule => (Rule: rule, Regex: rule.Build())).ToArray();
        var exclusions = (excludedRelativeDirectories ?? [])
            .Select(path => path.Replace('\\', '/').TrimEnd('/'))
            .ToArray();
        var violations = new List<SourceScanViolation>();

        foreach (var file in Directory.EnumerateFiles(rootDirectory, "*.cs", SearchOption.AllDirectories))
        {
            var normalized = file.Replace('\\', '/');
            if (normalized.Contains("/obj/", StringComparison.Ordinal) ||
                normalized.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var relative = normalized[rootDirectory.Replace('\\', '/').TrimEnd('/').Length..]
                .TrimStart('/');
            if (exclusions.Any(exclusion =>
                    relative.StartsWith(exclusion + "/", StringComparison.Ordinal) ||
                    string.Equals(relative, exclusion, StringComparison.Ordinal)))
            {
                continue;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(file);
            }
            catch (IOException)
            {
                throw; // 源文件不可读是环境问题，必须暴露而不是当作通过。
            }

            for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
            {
                var line = lines[lineIndex];
                foreach (var (rule, regex) in compiled)
                {
                    if (!regex.IsMatch(line))
                    {
                        continue;
                    }

                    if (rule.ExcludedRelativeFiles is { Count: > 0 } &&
                        rule.ExcludedRelativeFiles.Any(excluded => string.Equals(
                            excluded.Replace('\\', '/'),
                            relative,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    violations.Add(new SourceScanViolation(rule.Id, file, lineIndex + 1, line));
                }
            }
        }

        return violations;
    }
}
