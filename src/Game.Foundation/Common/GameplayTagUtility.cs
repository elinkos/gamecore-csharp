namespace Game.Foundation;

/// <summary>
/// 共享层级 GameplayTag 展开与引用计数工具：
/// 在标签登记或施加时一次性展开点分父路径（如 "state.debuff.stun" -> ["state", "state.debuff", "state.debuff.stun"]），
/// 使运行期所有 <c>HasTag</c> / 互斥校验保持 O(1) 哈希查询且零字符串切割与零堆分配。
/// </summary>
internal static class GameplayTagUtility
{
    public static IReadOnlyList<string> ExpandTagList(IReadOnlyList<string>? rawTags)
    {
        if (rawTags is null || rawTags.Count == 0)
        {
            return [];
        }

        var result = new List<string>(rawTags.Count * 2);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < rawTags.Count; i++)
        {
            var raw = rawTags[i];
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            AddTagWithAncestors(raw.Trim(), result, seen);
        }

        return result.Count == 0 ? [] : result.ToArray();
    }

    public static void ExpandSingleTag(string normalizedTag, IList<string> destination)
    {
        if (string.IsNullOrEmpty(normalizedTag))
        {
            return;
        }

        var start = 0;
        string? lastAdded = null;
        while (start < normalizedTag.Length)
        {
            var dotIndex = normalizedTag.IndexOf('.', start);
            if (dotIndex < 0)
            {
                break;
            }

            if (dotIndex > start)
            {
                var prefix = normalizedTag[..dotIndex];
                destination.Add(prefix);
                lastAdded = prefix;
            }

            start = dotIndex + 1;
        }

        if (!string.Equals(lastAdded, normalizedTag, StringComparison.Ordinal))
        {
            destination.Add(normalizedTag);
        }
    }

    public static void IncrementTagCounts(Dictionary<string, int> counts, IReadOnlyList<string> expandedTags)
    {
        for (var i = 0; i < expandedTags.Count; i++)
        {
            var tag = expandedTags[i];
            counts.TryGetValue(tag, out var cur);
            counts[tag] = cur + 1;
        }
    }

    public static void DecrementTagCounts(Dictionary<string, int> counts, IReadOnlyList<string> expandedTags)
    {
        for (var i = 0; i < expandedTags.Count; i++)
        {
            var tag = expandedTags[i];
            if (!counts.TryGetValue(tag, out var cur))
            {
                continue;
            }

            if (cur <= 1)
            {
                counts.Remove(tag);
            }
            else
            {
                counts[tag] = cur - 1;
            }
        }
    }

    private static void AddTagWithAncestors(string normalizedTag, List<string> result, HashSet<string> seen)
    {
        if (string.IsNullOrEmpty(normalizedTag))
        {
            return;
        }

        var start = 0;
        while (start < normalizedTag.Length)
        {
            var dotIndex = normalizedTag.IndexOf('.', start);
            if (dotIndex < 0)
            {
                break;
            }

            if (dotIndex > start)
            {
                var prefix = normalizedTag[..dotIndex];
                if (seen.Add(prefix))
                {
                    result.Add(prefix);
                }
            }

            start = dotIndex + 1;
        }

        if (seen.Add(normalizedTag))
        {
            result.Add(normalizedTag);
        }
    }
}
