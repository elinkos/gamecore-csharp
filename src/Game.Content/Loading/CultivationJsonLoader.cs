using Game.Core.Cultivation;

namespace Game.Content.Loading;

/// <summary>
/// 修炼数据的加载与仓储构建。
/// 加载 cultivation-paths.json 和 cultivation-realms.json，索引并解析引用。
/// </summary>
public static class CultivationJsonLoader
{
    /// <summary>
    /// 从 ContentPackage 构建修炼数据仓储。
    /// </summary>
    public static InMemoryCultivationRepository BuildRepository(ContentPackage package)
    {
        var paths = IndexById(package.CultivationPaths, static d => d.Id, "CultivationPath");
        var realms = IndexById(package.CultivationRealms, static d => d.Id, "CultivationRealm");

        // 验证：每个 realm 的 pathId 必须对应一个存在的 path
        foreach (var realm in realms.Values)
        {
            JsonContentLoader.EnsureReference(
                paths.ContainsKey(realm.PathId),
                $"CultivationRealm '{realm.Id}' references unknown path '{realm.PathId}'.");
        }

        var repository = new InMemoryCultivationRepository
        {
            Paths = paths,
            Realms = realms
        };

        // 解析路径的境界引用
        foreach (var path in repository.Paths.Values)
        {
            path.Resolve(repository);
        }

        return repository;
    }

    private static Dictionary<string, T> IndexById<T>(
        IEnumerable<T> definitions,
        Func<T, string?> getId,
        string typeName)
        where T : class
    {
        var indexed = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var id = getId(definition);
            JsonContentLoader.Ensure(!string.IsNullOrWhiteSpace(id), $"{typeName} definition has empty id.");
            JsonContentLoader.Ensure(indexed.TryAdd(id!, definition), $"{typeName} '{id}' is duplicated.");
        }
        return indexed;
    }
}
