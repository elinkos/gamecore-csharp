namespace Game.Core.Persistence;

/// <summary>
/// feature owner 存档映射的共享纯工具。集合类字段统一按 Ordinal 排序入档，
/// 保证同一状态多次保存产出字节稳定的 record（先例：原 RunFeatureStatesRecord.Sort）。
/// </summary>
internal static class OwnerRecordHelper
{
    internal static string[] SortOrdinal(IEnumerable<string> values) =>
        values.OrderBy(static value => value, StringComparer.Ordinal).ToArray();
}
