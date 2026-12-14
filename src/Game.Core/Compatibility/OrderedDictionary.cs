#if !NET9_0_OR_GREATER
using System.Collections;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace System.Collections.Generic;

/// <summary>
/// net8.0 目标专用的 <see cref="OrderedDictionary{TKey, TValue}"/> 补位实现。
/// .NET 9 起该类型属于基础库；本文件只在 net8.0 下参与编译，并沿用基础库的完整类型名，
/// 使所有引用处、测试与宿主在两个目标框架下写法完全一致。
/// 可观测语义（插入顺序、删除后保持顺序、按下标读写、枚举期间修改即抛异常等）
/// 由 <c>OrderedDictionaryContractTests</c> 在两个运行时上分别校验：net10 跑基础库实现（语义基准），
/// net8 跑本实现。
/// 与基础库的差别仅在不影响行为的实现细节：本实现基于列表，插入与删除为线性复杂度。
/// </summary>
[DebuggerDisplay("Count = {Count}")]
public sealed class OrderedDictionary<TKey, TValue> :
    IDictionary<TKey, TValue>,
    ICollection<KeyValuePair<TKey, TValue>>,
    IEnumerable<KeyValuePair<TKey, TValue>>,
    IEnumerable,
    IReadOnlyDictionary<TKey, TValue>,
    IDictionary
    where TKey : notnull
{
    private const string ModifiedAfterEnumerationMessage = "Collection was modified after the enumerator was instantiated.";

    private readonly List<KeyValuePair<TKey, TValue>> _entries = [];
    private readonly Dictionary<TKey, int> _map;
    private int _version;

    public OrderedDictionary()
        : this(0, null)
    {
    }

    public OrderedDictionary(int capacity)
        : this(capacity, null)
    {
    }

    public OrderedDictionary(IEqualityComparer<TKey>? comparer)
        : this(0, comparer)
    {
    }

    public OrderedDictionary(int capacity, IEqualityComparer<TKey>? comparer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        _map = capacity > 0 ? new Dictionary<TKey, int>(capacity, comparer) : new Dictionary<TKey, int>(comparer);
    }

    public OrderedDictionary(
        IEnumerable<KeyValuePair<TKey, TValue>> collection,
        IEqualityComparer<TKey>? comparer)
        : this(0, comparer)
    {
        ArgumentNullException.ThrowIfNull(collection);
        foreach (var pair in collection)
        {
            Add(pair.Key, pair.Value);
        }
    }

    public int Count => _entries.Count;

    public IEqualityComparer<TKey> Comparer => _map.Comparer;

    public bool IsReadOnly => false;

    public KeyCollection Keys => new(this);

    public ValueCollection Values => new(this);

    IEnumerable<TKey> IReadOnlyDictionary<TKey, TValue>.Keys => Keys;

    IEnumerable<TValue> IReadOnlyDictionary<TKey, TValue>.Values => Values;

    ICollection<TKey> IDictionary<TKey, TValue>.Keys => Keys;

    ICollection<TValue> IDictionary<TKey, TValue>.Values => Values;

    public TValue this[TKey key]
    {
        get => TryGetValue(key, out var value)
            ? value
            : throw new KeyNotFoundException($"The given key '{key}' was not present in the dictionary.");
        set
        {
            ArgumentNullException.ThrowIfNull(key);
            if (_map.TryGetValue(key, out var index))
            {
                _entries[index] = new KeyValuePair<TKey, TValue>(key, value);
                _version++;
                return;
            }

            Add(key, value);
        }
    }

    public void Add(TKey key, TValue value)
    {
        if (!TryAdd(key, value))
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {key}");
        }
    }

    public bool TryAdd(TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_map.ContainsKey(key))
        {
            return false;
        }

        _entries.Add(new KeyValuePair<TKey, TValue>(key, value));
        _map.Add(key, _entries.Count - 1);
        _version++;
        return true;
    }

    public bool ContainsKey(TKey key) => _map.ContainsKey(key);

    public bool TryGetValue(TKey key, [MaybeNullWhen(false)] out TValue value)
    {
        if (_map.TryGetValue(key, out var index))
        {
            value = _entries[index].Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>按下标读取，返回该位置的键值对。下标越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public KeyValuePair<TKey, TValue> GetAt(int index)
    {
        if ((uint)index >= (uint)_entries.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Index was out of range.");
        }

        return _entries[index];
    }

    /// <summary>替换指定下标处的值，键不变。</summary>
    public void SetAt(int index, TValue value)
    {
        var pair = GetAt(index);
        _entries[index] = new KeyValuePair<TKey, TValue>(pair.Key, value);
        _version++;
    }

    /// <summary>替换指定下标处的键和值。新键已存在于其他位置时抛 <see cref="ArgumentException"/>。</summary>
    public void SetAt(int index, TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        GetAt(index);
        if (_map.TryGetValue(key, out var existing) && existing != index)
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {key}");
        }

        var oldKey = _entries[index].Key;
        _entries[index] = new KeyValuePair<TKey, TValue>(key, value);
        if (!_map.Comparer.Equals(oldKey, key))
        {
            _map.Remove(oldKey);
            _map[key] = index;
        }

        _version++;
    }

    /// <summary>返回键所在的下标；不存在返回 -1。</summary>
    public int IndexOf(TKey key) => _map.TryGetValue(key, out var index) ? index : -1;

    /// <summary>在指定下标处插入键值对，原位置及其后的元素依次后移。</summary>
    public void Insert(int index, TKey key, TValue value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if ((uint)index > (uint)_entries.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Index must be within the bounds of the dictionary.");
        }

        if (_map.ContainsKey(key))
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {key}");
        }

        _entries.Insert(index, new KeyValuePair<TKey, TValue>(key, value));
        RefreshIndexesFrom(index);
        _version++;
    }

    /// <summary>移除指定键，其后元素依次前移，保持剩余元素的相对顺序。</summary>
    public bool Remove(TKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _map.TryGetValue(key, out var index) && RemoveAtCore(index);
    }

    /// <summary>移除指定下标处的元素，其后元素依次前移，保持剩余元素的相对顺序。</summary>
    public void RemoveAt(int index)
    {
        if ((uint)index >= (uint)_entries.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Index was out of range.");
        }

        RemoveAtCore(index);
    }

    public void Clear()
    {
        _entries.Clear();
        _map.Clear();
        _version++;
    }

    public IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => new EntryEnumerator(this);

    private bool RemoveAtCore(int index)
    {
        _map.Remove(_entries[index].Key);
        _entries.RemoveAt(index);
        RefreshIndexesFrom(index);
        _version++;
        return true;
    }

    private void RefreshIndexesFrom(int startIndex)
    {
        for (var i = startIndex; i < _entries.Count; i++)
        {
            _map[_entries[i].Key] = i;
        }
    }

    void ICollection<KeyValuePair<TKey, TValue>>.Add(KeyValuePair<TKey, TValue> item) => Add(item.Key, item.Value);

    bool ICollection<KeyValuePair<TKey, TValue>>.Contains(KeyValuePair<TKey, TValue> item) =>
        TryGetValue(item.Key, out var value) && EqualityComparer<TValue>.Default.Equals(value, item.Value);

    void ICollection<KeyValuePair<TKey, TValue>>.CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) =>
        _entries.CopyTo(array, arrayIndex);

    bool ICollection<KeyValuePair<TKey, TValue>>.Remove(KeyValuePair<TKey, TValue> item) =>
        TryGetValue(item.Key, out var value)
        && EqualityComparer<TValue>.Default.Equals(value, item.Value)
        && Remove(item.Key);

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    IDictionaryEnumerator IDictionary.GetEnumerator() => new DictionaryEnumerator(GetEnumerator());

    object? IDictionary.this[object key]
    {
        get => key is TKey typedKey && TryGetValue(typedKey, out var value) ? value : null;
        set => this[(TKey)key] = (TValue)value!;
    }

    bool IDictionary.IsFixedSize => false;

    bool IDictionary.IsReadOnly => false;

    ICollection IDictionary.Keys => Keys.ToArray();

    ICollection IDictionary.Values => Values.ToArray();

    void IDictionary.Add(object? key, object? value) => Add((TKey)key!, (TValue)value!);

    bool IDictionary.Contains(object? key) => key is TKey typedKey && ContainsKey(typedKey);

    void IDictionary.Remove(object? key)
    {
        if (key is TKey typedKey)
        {
            Remove(typedKey);
        }
    }

    void ICollection.CopyTo(Array array, int index) =>
        ((ICollection)_entries.ToArray()).CopyTo(array, index);

    bool ICollection.IsSynchronized => false;

    object ICollection.SyncRoot => this;

    private sealed class EntryEnumerator(OrderedDictionary<TKey, TValue> parent) : IEnumerator<KeyValuePair<TKey, TValue>>
    {
        private readonly int _version = parent._version;
        private int _index = -1;

        public KeyValuePair<TKey, TValue> Current => parent._entries[_index];

        object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            EnsureUnchanged();
            if (_index >= parent._entries.Count - 1)
            {
                return false;
            }

            _index++;
            return true;
        }

        public void Reset()
        {
            EnsureUnchanged();
            _index = -1;
        }

        public void Dispose()
        {
        }

        private void EnsureUnchanged()
        {
            if (_version != parent._version)
            {
                throw new InvalidOperationException(ModifiedAfterEnumerationMessage);
            }
        }
    }

    private sealed class ProjectionEnumerator<TResult>(
        OrderedDictionary<TKey, TValue> parent,
        Func<KeyValuePair<TKey, TValue>, TResult> projector) : IEnumerator<TResult>
    {
        private readonly int _version = parent._version;
        private int _index = -1;

        public TResult Current => projector(parent._entries[_index]);

        object IEnumerator.Current => Current!;

        public bool MoveNext()
        {
            EnsureUnchanged();
            if (_index >= parent._entries.Count - 1)
            {
                return false;
            }

            _index++;
            return true;
        }

        public void Reset()
        {
            EnsureUnchanged();
            _index = -1;
        }

        public void Dispose()
        {
        }

        private void EnsureUnchanged()
        {
            if (_version != parent._version)
            {
                throw new InvalidOperationException(ModifiedAfterEnumerationMessage);
            }
        }
    }

    private sealed class DictionaryEnumerator(IEnumerator<KeyValuePair<TKey, TValue>> inner) : IDictionaryEnumerator
    {
        public bool MoveNext() => inner.MoveNext();

        public void Reset() => inner.Reset();

        public object Current => inner.Current;

        public DictionaryEntry Entry => new(inner.Current.Key, inner.Current.Value);

        public object Key => inner.Current.Key;

        public object? Value => inner.Current.Value;
    }

    public sealed class KeyCollection : IReadOnlyList<TKey>, IReadOnlyCollection<TKey>, ICollection<TKey>
    {
        private readonly OrderedDictionary<TKey, TValue> _parent;

        internal KeyCollection(OrderedDictionary<TKey, TValue> parent) => _parent = parent;

        public int Count => _parent.Count;

        public bool IsReadOnly => true;

        public TKey this[int index] => _parent.GetAt(index).Key;

        public bool Contains(TKey key) => _parent.ContainsKey(key);

        public IEnumerator<TKey> GetEnumerator() => new ProjectionEnumerator<TKey>(_parent, static pair => pair.Key);

        void ICollection<TKey>.Add(TKey item) => throw new NotSupportedException();

        void ICollection<TKey>.Clear() => throw new NotSupportedException();

        void ICollection<TKey>.CopyTo(TKey[] array, int arrayIndex)
        {
            ArgumentNullException.ThrowIfNull(array);
            ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
            for (var i = 0; i < _parent.Count; i++)
            {
                array[arrayIndex + i] = _parent._entries[i].Key;
            }
        }

        bool ICollection<TKey>.Remove(TKey item) => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public sealed class ValueCollection : IReadOnlyList<TValue>, IReadOnlyCollection<TValue>, ICollection<TValue>
    {
        private readonly OrderedDictionary<TKey, TValue> _parent;

        internal ValueCollection(OrderedDictionary<TKey, TValue> parent) => _parent = parent;

        public int Count => _parent.Count;

        public bool IsReadOnly => true;

        public TValue this[int index] => _parent.GetAt(index).Value;

        public bool Contains(TValue value) =>
            _parent._entries.Exists(pair => EqualityComparer<TValue>.Default.Equals(pair.Value, value));

        public IEnumerator<TValue> GetEnumerator() => new ProjectionEnumerator<TValue>(_parent, static pair => pair.Value);

        void ICollection<TValue>.Add(TValue item) => throw new NotSupportedException();

        void ICollection<TValue>.Clear() => throw new NotSupportedException();

        void ICollection<TValue>.CopyTo(TValue[] array, int arrayIndex)
        {
            ArgumentNullException.ThrowIfNull(array);
            ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
            for (var i = 0; i < _parent.Count; i++)
            {
                array[arrayIndex + i] = _parent._entries[i].Value;
            }
        }

        bool ICollection<TValue>.Remove(TValue item) => throw new NotSupportedException();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
#endif
