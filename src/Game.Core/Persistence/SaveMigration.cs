namespace Game.Core.Persistence;

public static class SaveDiagnosticCodes
{
    public const string VersionUnsupported = "save_version_unsupported";
    public const string GameIdMismatch = "save_game_identity_mismatch";
    public const string FormatInvalid = "save_format_invalid";
}

/// <summary>
/// 显式存档迁移步骤：把 <see cref="FromVersion"/> 的存档推进到 <see cref="ToVersion"/>。
/// 每一步可测试、可诊断、可失败（roadmap §8：迁移是显式链）。
/// </summary>
public interface ISaveMigration
{
    int FromVersion { get; }

    int ToVersion { get; }

    SaveGame Apply(SaveGame saveGame);
}

public enum SaveMigrationStatus
{
    Success,
    UnsupportedVersion,
}

/// <summary>迁移结果的结构化形态（供诊断与测试断言）。</summary>
public sealed record SaveMigrationResult(
    SaveMigrationStatus Status,
    int FromVersion,
    int ToVersion,
    string Message)
{
    public static SaveMigrationResult Success(int fromVersion, int toVersion) =>
        new(SaveMigrationStatus.Success, fromVersion, toVersion, "ok");

    public static SaveMigrationResult UnsupportedVersion(int fromVersion, int toVersion) =>
        new(SaveMigrationStatus.UnsupportedVersion, fromVersion, toVersion,
            $"no migration step from version {fromVersion} to {toVersion}");
}

/// <summary>迁移/身份校验失败的结构化异常。</summary>
public sealed class SaveMigrationException : InvalidOperationException
{
    public SaveMigrationException(string code, string message, int fromVersion, int toVersion)
        : base($"[{code}] {message}")
    {
        Code = code;
        FromVersion = fromVersion;
        ToVersion = toVersion;
    }

    public string Code { get; }

    public int FromVersion { get; }

    public int ToVersion { get; }
}

/// <summary>
/// 显式迁移链：逐级执行注册的迁移步骤直到当前版本。
/// 开发期默认链为空 —— 除当前版本外的所有旧档都被拒绝（项目策略：不承诺旧档兼容）；
/// 接口与链结构就绪，未来 schema 变化时注册步骤即可获得可测试的迁移路径。
/// </summary>
public sealed class SaveMigrationChain
{
    public static SaveMigrationChain DevelopmentDefault { get; } = new([]);

    private readonly IReadOnlyList<ISaveMigration> _steps;

    public SaveMigrationChain(IReadOnlyList<ISaveMigration> steps)
    {
        _steps = steps ?? throw new ArgumentNullException(nameof(steps));
    }

    public IReadOnlyList<ISaveMigration> Steps => _steps;

    public SaveGame Upgrade(SaveGame saveGame)
    {
        ArgumentNullException.ThrowIfNull(saveGame);
        var current = saveGame;
        while (current.Version != SaveGame.CurrentVersion)
        {
            var step = _steps.FirstOrDefault(candidate => candidate.FromVersion == current.Version);
            if (step is null)
            {
                throw new SaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Save game version '{current.Version}' is not supported during development. " +
                    $"Supported version is {SaveGame.CurrentVersion}; start a new game after schema changes.",
                    current.Version,
                    SaveGame.CurrentVersion);
            }

            current = step.Apply(current);
            if (current.Version != step.ToVersion)
            {
                throw new SaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Migration step {step.FromVersion}->{step.ToVersion} produced version {current.Version}.",
                    current.Version,
                    step.ToVersion);
            }
        }

        return current;
    }

    public SaveMigrationResult TryUpgrade(SaveGame saveGame)
    {
        try
        {
            Upgrade(saveGame);
            return SaveMigrationResult.Success(saveGame.Version, SaveGame.CurrentVersion);
        }
        catch (SaveMigrationException exception)
        {
            return new SaveMigrationResult(
                SaveMigrationStatus.UnsupportedVersion,
                exception.FromVersion,
                exception.ToVersion,
                exception.Message);
        }
    }
}
