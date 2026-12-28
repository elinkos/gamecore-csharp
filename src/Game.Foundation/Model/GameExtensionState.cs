using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Game.Foundation.Persistence;


namespace Game.Foundation.Model;

/// <summary>
/// 通用扩展状态包（GameId / 功能模块无关的持久化扩展槽位）：
/// 供不同游戏或宿主模块按 moduleId 存取自定义 JSON 状态，无需修改 <see cref="GameState"/> 或 <see cref="SaveGame"/> 的固定 schema。
/// </summary>
public sealed class GameExtensionState
{
    private readonly Dictionary<string, string> _entries = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> Entries => _entries;

    public bool IsEmpty => _entries.Count == 0;

    public bool Contains(string moduleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        return _entries.ContainsKey(moduleId.Trim());
    }

    public bool TryGetRaw(string moduleId, out string? payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        return _entries.TryGetValue(moduleId.Trim(), out payloadJson);
    }

    public void SetRaw(string moduleId, string payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        ArgumentNullException.ThrowIfNull(payloadJson);
        _entries[moduleId.Trim()] = payloadJson;
    }

    public bool Remove(string moduleId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleId);
        return _entries.Remove(moduleId.Trim());
    }

    public void Clear() => _entries.Clear();

    public bool TryGet<T>(string moduleId, JsonTypeInfo<T> jsonTypeInfo, out T? value)
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        if (!TryGetRaw(moduleId, out var rawJson) || string.IsNullOrWhiteSpace(rawJson))
        {
            value = default;
            return false;
        }

        value = JsonSerializer.Deserialize(rawJson, jsonTypeInfo);
        return value is not null;
    }

    public void Set<T>(string moduleId, T value, JsonTypeInfo<T> jsonTypeInfo)
    {
        ArgumentNullException.ThrowIfNull(jsonTypeInfo);
        var json = JsonSerializer.Serialize(value, jsonTypeInfo);
        SetRaw(moduleId, json);
    }

    public GameExtensionStateRecord? ToRecord() =>
        _entries.Count == 0
            ? null
            : new GameExtensionStateRecord(new Dictionary<string, string>(_entries, StringComparer.Ordinal));

    public static GameExtensionState Restore(GameExtensionStateRecord? record)
    {
        var state = new GameExtensionState();
        if (record?.Entries is null)
        {
            return state;
        }

        foreach (var entry in record.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value is null)
            {
                throw new InvalidOperationException("Extension state record contains an empty module id or null payload.");
            }

            state._entries[entry.Key.Trim()] = entry.Value;
        }

        return state;
    }
}
