namespace Game.Core.Persistence;

/// <summary>
/// 游戏内容包身份：包所属游戏、包版本、内容 schema 版本与依赖声明。
/// 身份声明文件（content-package.json）在包内可选；缺失时使用
/// <see cref="Current"/>（代码声明的当前游戏包），保证现有内容目录不受子模块更新影响。
/// </summary>
public sealed record ContentPackageIdentity(
    string GameId,
    string PackageVersion,
    int ContentSchemaVersion,
    IReadOnlyList<string> Dependencies)
{
    /// <summary>当前仓库声明的游戏包身份（代码单一事实源）。</summary>
    public static ContentPackageIdentity Current { get; } = new(
        GameId: "xianwu",
        PackageVersion: "1.0.0",
        ContentSchemaVersion: 1,
        Dependencies: []);
}

/// <summary>包身份校验失败原因。</summary>
public enum ContentPackageIdentityRejection
{
    None,
    GameIdMismatch,
    SchemaUnsupported,
}
