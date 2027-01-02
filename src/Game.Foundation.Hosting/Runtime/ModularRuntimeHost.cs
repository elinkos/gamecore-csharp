using System.Text.Json;
using Game.Foundation.Hosting.Persistence;
using Game.Foundation.Persistence;
using Game.Foundation.Runtime;
using Game.Foundation.Serialization;

namespace Game.Foundation.Hosting.Runtime;

public enum ModularLoadFailureReason
{
    None = 0,
    MissingSave,
    TransientIoExhausted,
    InvalidFormat,
    GameIdMismatch,
    VersionUnsupported,
}

/// <summary>
/// 引擎无关的模块化运行时宿主适配器：通过 <see cref="IPersistenceStorage"/> 与 NativeAOT JSON 源生成，
/// 为任意品类 C# 游戏提供建档、槽位存/读档、命名存档、自动存档与迁移管线。
/// </summary>
public sealed class ModularRuntimeHost : IDisposable
{
    public const int DefaultSlotCount = 4;
    private const string SlotFileNameFormat = "slot-{0}.json";
    private const string AutoSaveFileName = "autosave.json";
    private const string NamedSubDirectory = "named";

    private readonly object _gate = new();
    private readonly IPersistenceStorage _storage;
    private readonly Func<ModularGameRuntime> _createRuntime;
    private readonly ModularSaveMigrationChain? _migrations;
    private readonly string _saveDirectory;
    private readonly bool _indentedJson;
    private bool _disposed;

    public ModularRuntimeHost(
        IPersistenceStorage storage,
        Func<ModularGameRuntime> createRuntime,
        ModularSaveMigrationChain? migrations = null,
        string saveDirectory = "saves",
        bool indentedJson = false)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(createRuntime);
        ArgumentException.ThrowIfNullOrWhiteSpace(saveDirectory);

        _storage = storage;
        _createRuntime = createRuntime;
        _migrations = migrations;
        _saveDirectory = PersistencePath.NormalizeRelativePath(saveDirectory);
        _indentedJson = indentedJson;
    }

    public ModularGameRuntime? CurrentRuntime { get; private set; }

    /// <summary>新建一局模块化运行时并设为当前活跃实例（自动释放旧实例）。</summary>
    public ModularGameRuntime StartNew()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var runtime = _createRuntime()
                ?? throw new InvalidOperationException("Runtime factory returned null.");
            ReplaceCurrentRuntime(runtime);
            return runtime;
        }
    }

    public ModularGameRuntime EnsureStarted()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return CurrentRuntime ?? StartNewUnlocked();
        }
    }

    public bool HasSlot(int slotIndex)
    {
        ValidateSlotIndex(slotIndex);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Exists(ResolveSlotPath(slotIndex));
        }
    }

    public bool HasAutoSave()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Exists(ResolveAutoSavePath());
        }
    }

    public bool HasNamed(string saveKey)
    {
        var path = ResolveNamedPath(saveKey);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Exists(path);
        }
    }

    public string SaveSlot(int slotIndex)
    {
        ValidateSlotIndex(slotIndex);
        return SaveAtLogicalPath(ResolveSlotPath(slotIndex));
    }

    public string SaveAutoSave() => SaveAtLogicalPath(ResolveAutoSavePath());

    public string SaveNamed(string saveKey) => SaveAtLogicalPath(ResolveNamedPath(saveKey));

    public ModularGameRuntime LoadSlot(int slotIndex)
    {
        ValidateSlotIndex(slotIndex);
        return LoadAtLogicalPathOrThrow(ResolveSlotPath(slotIndex));
    }

    public ModularGameRuntime LoadAutoSave() => LoadAtLogicalPathOrThrow(ResolveAutoSavePath());

    public ModularGameRuntime LoadNamed(string saveKey) => LoadAtLogicalPathOrThrow(ResolveNamedPath(saveKey));

    public bool TryLoadSlot(
        int slotIndex,
        out ModularGameRuntime? runtime,
        out ModularLoadFailureReason failureReason,
        out string? errorMessage)
    {
        ValidateSlotIndex(slotIndex);
        return TryLoadAtLogicalPath(ResolveSlotPath(slotIndex), out runtime, out failureReason, out errorMessage);
    }

    public bool TryLoadAutoSave(
        out ModularGameRuntime? runtime,
        out ModularLoadFailureReason failureReason,
        out string? errorMessage) =>
        TryLoadAtLogicalPath(ResolveAutoSavePath(), out runtime, out failureReason, out errorMessage);

    public bool TryLoadNamed(
        string saveKey,
        out ModularGameRuntime? runtime,
        out ModularLoadFailureReason failureReason,
        out string? errorMessage) =>
        TryLoadAtLogicalPath(ResolveNamedPath(saveKey), out runtime, out failureReason, out errorMessage);

    public bool DeleteSlot(int slotIndex)
    {
        ValidateSlotIndex(slotIndex);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Delete(ResolveSlotPath(slotIndex));
        }
    }

    public bool DeleteAutoSave()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Delete(ResolveAutoSavePath());
        }
    }

    public bool DeleteNamed(string saveKey)
    {
        var path = ResolveNamedPath(saveKey);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _storage.Delete(path);
        }
    }

    private ModularGameRuntime StartNewUnlocked()
    {
        var runtime = _createRuntime()
            ?? throw new InvalidOperationException("Runtime factory returned null.");
        ReplaceCurrentRuntime(runtime);
        return runtime;
    }

    private string SaveAtLogicalPath(string logicalPath)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var runtime = CurrentRuntime ?? StartNewUnlocked();
            var json = runtime.SaveToJson(_indentedJson);
            return _storage.WriteAllText(logicalPath, json);
        }
    }

    private ModularGameRuntime LoadAtLogicalPathOrThrow(string logicalPath)
    {
        if (TryLoadAtLogicalPath(logicalPath, out var runtime, out var reason, out var errorMessage)
            && runtime is not null)
        {
            return runtime;
        }

        if (reason == ModularLoadFailureReason.MissingSave)
        {
            throw new FileNotFoundException(errorMessage ?? $"Modular save '{logicalPath}' does not exist.", logicalPath);
        }

        throw new InvalidDataException(errorMessage ?? $"Failed to load modular save '{logicalPath}' ({reason}).");
    }

    private bool TryLoadAtLogicalPath(
        string logicalPath,
        out ModularGameRuntime? runtime,
        out ModularLoadFailureReason failureReason,
        out string? errorMessage)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var status = _storage.TryReadAllText(logicalPath, out var json, out var readError);
            if (status == PersistenceReadStatus.NotFound)
            {
                runtime = null;
                failureReason = ModularLoadFailureReason.MissingSave;
                errorMessage = $"Save '{_storage.DescribeLocation(logicalPath)}' does not exist.";
                return false;
            }

            if (status != PersistenceReadStatus.Success || string.IsNullOrWhiteSpace(json))
            {
                runtime = null;
                failureReason = status == PersistenceReadStatus.TransientIoExhausted
                    ? ModularLoadFailureReason.TransientIoExhausted
                    : ModularLoadFailureReason.InvalidFormat;
                errorMessage = readError?.Message ?? $"Unable to read save '{_storage.DescribeLocation(logicalPath)}'.";
                return false;
            }

            ModularSaveEnvelope? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize(json, FoundationJsonContext.PortableDefault.ModularSaveEnvelope);
            }
            catch (JsonException ex)
            {
                runtime = null;
                failureReason = ModularLoadFailureReason.InvalidFormat;
                errorMessage = $"Corrupt modular save JSON at '{_storage.DescribeLocation(logicalPath)}': {ex.Message}";
                return false;
            }

            if (envelope is null)
            {
                runtime = null;
                failureReason = ModularLoadFailureReason.InvalidFormat;
                errorMessage = $"Save '{_storage.DescribeLocation(logicalPath)}' deserialized to null.";
                return false;
            }

            var candidate = _createRuntime()
                ?? throw new InvalidOperationException("Runtime factory returned null.");
            try
            {
                candidate.Restore(envelope, _migrations);
            }
            catch (ModularSaveMigrationException ex)
            {
                candidate.Dispose();
                runtime = null;
                failureReason = ex.DiagnosticCode switch
                {
                    SaveDiagnosticCodes.GameIdMismatch => ModularLoadFailureReason.GameIdMismatch,
                    SaveDiagnosticCodes.FormatInvalid => ModularLoadFailureReason.InvalidFormat,
                    _ => ModularLoadFailureReason.VersionUnsupported,
                };
                errorMessage = ex.Message;
                return false;
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or JsonException)
            {
                candidate.Dispose();
                runtime = null;
                failureReason = ModularLoadFailureReason.InvalidFormat;
                errorMessage = ex.Message;
                return false;
            }

            ReplaceCurrentRuntime(candidate);
            runtime = candidate;
            failureReason = ModularLoadFailureReason.None;
            errorMessage = null;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            var prior = CurrentRuntime;
            CurrentRuntime = null;
            prior?.Dispose();
        }
    }

    private void ReplaceCurrentRuntime(ModularGameRuntime next)
    {
        var prior = CurrentRuntime;
        CurrentRuntime = next;
        if (prior is not null && !ReferenceEquals(prior, next))
        {
            prior.Dispose();
        }
    }

    private string ResolveSlotPath(int slotIndex) =>
        PersistencePath.NormalizeRelativePath($"{_saveDirectory}/{string.Format(SlotFileNameFormat, slotIndex)}");

    private string ResolveAutoSavePath() =>
        PersistencePath.NormalizeRelativePath($"{_saveDirectory}/{AutoSaveFileName}");

    private string ResolveNamedPath(string saveKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saveKey);
        var trimmed = saveKey.Trim();
        if (trimmed is "." or ".." || trimmed.Contains('/') || trimmed.Contains('\\'))
        {
            throw new ArgumentException(
                $"Named save key '{saveKey}' must be a flat key without path separators or dot segments.",
                nameof(saveKey));
        }

        var fileName = trimmed.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"{trimmed}.json";
        return PersistencePath.NormalizeRelativePath($"{_saveDirectory}/{NamedSubDirectory}/{fileName}", nameof(saveKey));
    }

    private static void ValidateSlotIndex(int slotIndex)
    {
        if (slotIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, "Save slot index must be >= 1.");
        }
    }
}
