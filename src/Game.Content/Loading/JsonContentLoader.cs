using System.Text.Json;
using Game.Core.Definitions;
using Game.Core.Persistence;
using Game.Core.Serialization;

namespace Game.Content.Loading;

public sealed partial class JsonContentLoader
{
    /// <summary>
    /// 从内存中的单个 <see cref="ContentPackage"/> JSON 文档构建仓储。本方法不做任何文件 IO；
    /// 从目录或引擎资源层装载时统一经 <see cref="IContentSource"/> 走
    /// <see cref="ContentPackageReader"/>（见 <see cref="LoadPackageFromDirectory"/>）。
    /// </summary>
    public InMemoryContentRepository LoadFromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            var package = JsonSerializer.Deserialize(json, GameContentJsonContext.PortableDefault.ContentPackage)
                ?? throw new ContentLoadException(
                    ContentDiagnosticCodes.DeserializeFailed,
                    "Unable to deserialize content package.");
            return LoadFromPackage(package);
        }
        catch (ContentLoadException)
        {
            throw;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.DeserializeFailed,
                "Unable to load content package from JSON.",
                exception);
        }
    }

    public InMemoryContentRepository LoadFromDirectory(string directoryPath) =>
        LoadFromPackage(LoadPackageFromDirectory(directoryPath));

    public InMemoryContentRepository LoadFromPackage(ContentPackage package) =>
        LoadFromPackage(package, ContentPackageIdentity.Current);

    public InMemoryContentRepository LoadFromPackage(
        ContentPackage package,
        ContentPackageIdentity? expectedIdentity)
    {
        ValidatePackageIdentity(package, expectedIdentity);
        var repository = BuildRepository(package);
        ValidateRepository(repository);
        return repository;
    }

    /// <summary>
    /// 游戏包身份校验：包内声明了身份（content-package.json）时，GameId 必须与期望一致、
    /// 内容 schema 版本不得高于当前支持版本；声明缺失的旧包放行（兼容既有内容目录）。
    /// 错误的游戏包在此被拒绝，带结构化诊断码。
    /// </summary>
    private static void ValidatePackageIdentity(ContentPackage package, ContentPackageIdentity? expected)
    {
        var identity = package.Identity;
        if (identity is null || expected is null)
        {
            return;
        }

        if (!string.Equals(identity.GameId, expected.GameId, StringComparison.Ordinal))
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.PackageIdentityMismatch,
                $"Content package gameId '{identity.GameId}' does not match expected '{expected.GameId}'. " +
                "The wrong game package cannot be loaded into this game.");
        }

        if (identity.ContentSchemaVersion > expected.ContentSchemaVersion)
        {
            throw new ContentLoadException(
                ContentDiagnosticCodes.PackageSchemaUnsupported,
                $"Content package schema version {identity.ContentSchemaVersion} is newer than the " +
                $"supported version {expected.ContentSchemaVersion} (game '{expected.GameId}').");
        }
    }

    internal static void Ensure(bool condition, string message) =>
        Ensure(condition, ContentDiagnosticCodes.ValidationFailed, message);

    /// <summary>
    /// 内容引用完整性校验（跨定义/仓储查找失败）：稳定码
    /// <see cref="ContentDiagnosticCodes.MissingReference"/>，供宿主按码分流。
    /// </summary>
    internal static void EnsureReference(bool condition, string message) =>
        Ensure(condition, ContentDiagnosticCodes.MissingReference, message);

    internal static void Ensure(bool condition, string code, string message)
    {
        if (!condition)
        {
            // 统一经 ContentLoadException 抛出（InvalidOperationException 的子类型，
            // 既有 catch 不受影响）：每条内容失败都携带机器可读 Code 与 Detail。
            throw new ContentLoadException(code, message);
        }
    }
}
