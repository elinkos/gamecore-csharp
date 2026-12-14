using System.Collections.Generic;
using Xunit;

namespace Game.Tests;

/// <summary>
/// OrderedDictionary 语义契约：同一组断言在两个目标框架上各跑一遍。
/// net10 上验证的是基础库实现（作为语义基准），net8 上验证的是 Game.Core 的补位实现；
/// 两边同时通过，才能说明补位实现与基础库行为一致。
/// </summary>
public sealed class OrderedDictionaryContractTests
{
    private static OrderedDictionary<string, int> CreateAbcd() =>
        new(
        [
            new KeyValuePair<string, int>("a", 1),
            new KeyValuePair<string, int>("b", 2),
            new KeyValuePair<string, int>("c", 3),
            new KeyValuePair<string, int>("d", 4),
        ],
        StringComparer.Ordinal);

    private static void AssertKeyOrder(OrderedDictionary<string, int> dictionary, params string[] expected)
    {
        Assert.Equal(expected, dictionary.Select(static pair => pair.Key).ToArray());
        Assert.Equal(expected, dictionary.Keys.ToArray());
    }

    [Fact]
    public void EnumerationFollowsInsertionOrder_AndReplacementStaysInPlace()
    {
        var dictionary = new OrderedDictionary<string, int>(StringComparer.Ordinal);
        dictionary.Add("a", 1);
        dictionary["b"] = 2;
        dictionary.Add("c", 3);
        dictionary["b"] = 20;
        dictionary["d"] = 4;

        Assert.Equal(4, dictionary.Count);
        Assert.Equal(["a", "b", "c", "d"], dictionary.Select(static pair => pair.Key).ToArray());
        Assert.Equal([1, 20, 3, 4], dictionary.Select(static pair => pair.Value).ToArray());
        Assert.Equal(["a", "b", "c", "d"], dictionary.Keys.ToArray());
        Assert.Equal([1, 20, 3, 4], dictionary.Values.ToArray());
        Assert.Equal(StringComparer.Ordinal, dictionary.Comparer);
    }

    [Fact]
    public void Comparer_IsHonoredForLookupAndExposed()
    {
        var dictionary = new OrderedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        dictionary.Add("alpha", 1);
        dictionary["ALPHA"] = 2;

        Assert.Single(dictionary);
        Assert.True(dictionary.ContainsKey("aLpHa"));
        Assert.Equal(2, dictionary["AlPhA"]);
        Assert.True(dictionary.TryGetValue("alpha", out var value));
        Assert.Equal(2, value);
        Assert.Equal(StringComparer.OrdinalIgnoreCase, dictionary.Comparer);
    }

    [Fact]
    public void Constructor_FromEnumerableKeepsSourceOrderAndHonorsComparer()
    {
        var dictionary = CreateAbcd();

        Assert.Equal(4, dictionary.Count);
        Assert.Equal(["a", "b", "c", "d"], dictionary.Keys.ToArray());
        Assert.Equal(4, dictionary["d"]);
        Assert.Equal(StringComparer.Ordinal, dictionary.Comparer);
    }

    [Fact]
    public void Constructor_FromEnumerableRejectsDuplicateKeys()
    {
        var source = new[]
        {
            new KeyValuePair<string, int>("a", 1),
            new KeyValuePair<string, int>("a", 2),
        };

        Assert.Throws<ArgumentException>(() => new OrderedDictionary<string, int>(source, StringComparer.Ordinal));
    }

    [Fact]
    public void TryGetValue_DistinguishesMissingFromStoredDefault()
    {
        var dictionary = new OrderedDictionary<string, int>(StringComparer.Ordinal);
        dictionary["zero"] = 0;

        Assert.True(dictionary.TryGetValue("zero", out var stored));
        Assert.Equal(0, stored);
        Assert.False(dictionary.TryGetValue("missing", out var missing));
        Assert.Equal(0, missing);
        Assert.False(dictionary.ContainsKey("missing"));
        Assert.Throws<KeyNotFoundException>(() => dictionary["missing"]);
    }

    [Fact]
    public void Add_RejectsDuplicateKey_ButTryAddReportsIt()
    {
        var dictionary = new OrderedDictionary<string, int>(StringComparer.Ordinal);

        Assert.True(dictionary.TryAdd("a", 1));
        Assert.False(dictionary.TryAdd("a", 2));
        Assert.Equal(1, dictionary["a"]);
        Assert.Single(dictionary);
        Assert.Throws<ArgumentException>(() => dictionary.Add("a", 3));
        Assert.Single(dictionary);
    }

    [Fact]
    public void GetAtAndIndexOf_AreConsistentWithEachOther()
    {
        var dictionary = CreateAbcd();

        Assert.Equal(new KeyValuePair<string, int>("b", 2), dictionary.GetAt(1));
        Assert.Equal(2, dictionary.IndexOf("c"));
        Assert.Equal(-1, dictionary.IndexOf("missing"));
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.GetAt(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.GetAt(-1));
    }

    [Fact]
    public void Insert_AtStartMiddleAndEnd_ShiftsFollowingElements()
    {
        var start = CreateAbcd();
        start.Insert(0, "x", 9);
        AssertKeyOrder(start, "x", "a", "b", "c", "d");
        Assert.Equal(9, start["x"]);
        Assert.Equal(5, start.Count);

        var middle = CreateAbcd();
        middle.Insert(2, "y", 9);
        AssertKeyOrder(middle, "a", "b", "y", "c", "d");
        Assert.Equal(2, middle.IndexOf("y"));
        Assert.Equal(3, middle.IndexOf("c"));

        var end = CreateAbcd();
        end.Insert(end.Count, "z", 9);
        AssertKeyOrder(end, "a", "b", "c", "d", "z");
    }

    [Fact]
    public void Insert_RejectsDuplicateKeyAndOutOfRangeIndex()
    {
        var dictionary = CreateAbcd();

        Assert.Throws<ArgumentException>(() => dictionary.Insert(0, "b", 9));
        Assert.Equal(4, dictionary.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.Insert(5, "e", 9));
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.Insert(-1, "e", 9));
        Assert.False(dictionary.ContainsKey("e"));
    }

    [Fact]
    public void SetAt_ReplacesValueInPlace_OrReplacesKeyAndValue()
    {
        var byValue = CreateAbcd();
        byValue.SetAt(1, 99);
        AssertKeyOrder(byValue, "a", "b", "c", "d");
        Assert.Equal(99, byValue["b"]);

        var byKey = CreateAbcd();
        byKey.SetAt(1, "bb", 99);
        AssertKeyOrder(byKey, "a", "bb", "c", "d");
        Assert.Equal(99, byKey["bb"]);
        Assert.False(byKey.ContainsKey("b"));
        Assert.Equal(1, byKey.IndexOf("bb"));

        Assert.Throws<ArgumentException>(() => byKey.SetAt(1, "a", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => byKey.SetAt(9, "k", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => byKey.SetAt(9, 1));
    }

    [Fact]
    public void Remove_PreservesOrderOfRemainingElements()
    {
        var dictionary = CreateAbcd();

        Assert.True(dictionary.Remove("b"));
        AssertKeyOrder(dictionary, "a", "c", "d");
        Assert.Equal([1, 3, 4], dictionary.Values.ToArray());

        Assert.True(dictionary.Remove("c"));
        AssertKeyOrder(dictionary, "a", "d");

        Assert.False(dictionary.Remove("missing"));
        Assert.False(dictionary.Remove("b"));
        Assert.Equal(2, dictionary.Count);
    }

    [Fact]
    public void RemoveAt_ShiftsFollowingElements()
    {
        var dictionary = CreateAbcd();

        dictionary.RemoveAt(1);
        AssertKeyOrder(dictionary, "a", "c", "d");
        Assert.Equal(2, dictionary.IndexOf("d"));

        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.RemoveAt(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => dictionary.RemoveAt(-1));
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var dictionary = CreateAbcd();

        dictionary.Clear();

        Assert.Empty(dictionary);
        Assert.Empty(dictionary.Keys);
        Assert.Empty(dictionary.Values);
        Assert.False(dictionary.ContainsKey("a"));
        dictionary.Add("a", 1);
        Assert.Equal(1, dictionary["a"]);
    }

    [Fact]
    public void Enumeration_ThrowsWhenModifiedDuringIteration()
    {
        var dictionary = CreateAbcd();
        var visited = new List<string>();

        Assert.Throws<InvalidOperationException>(() =>
        {
            foreach (var pair in dictionary)
            {
                visited.Add(pair.Key);
                Assert.True(dictionary.Remove(pair.Key));
            }
        });

        Assert.Equal(["a"], visited);
        Assert.Equal(3, dictionary.Count);
    }
}
