using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Game.Foundation.Abstractions;
using Game.Foundation.Ai;
using Game.Foundation.Engine;
using Game.Foundation.Localization;
using Game.Foundation.Model;
using Game.Foundation.Persistence;
using Game.Foundation.Serialization;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;


namespace Game.Foundation.Runtime;

/// <summary>
/// 模块化运行时的单节序列化载荷：携带节点版本号与 NativeAOT 兼容的 JSON 数据树。
/// </summary>
public sealed record ModularSectionPayload(int Version, JsonElement Data)
{
    /// <summary>使用显式 STJ Source-Generation 元数据构造单节载荷（无反射）。</summary>
    public static ModularSectionPayload FromValue<T>(int version, T value, JsonTypeInfo<T> typeInfo)
    {
        if (version < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(version), "Section payload version cannot be negative.");
        }

        ArgumentNullException.ThrowIfNull(typeInfo);
        var element = JsonSerializer.SerializeToElement(value, typeInfo);
        return new ModularSectionPayload(version, element);
    }

    /// <summary>使用显式 STJ Source-Generation 元数据反序列化单节载荷（无反射）。</summary>
    public T Deserialize<T>(JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        return Data.Deserialize(typeInfo)
            ?? throw new InvalidDataException($"Unable to deserialize modular section payload as '{typeof(T).Name}'.");
    }
}

/// <summary>
/// 模块化多品类存档信封：不绑定任何特定题材字段，仅由活跃能力各自产出并消费对应 section。
/// </summary>
public sealed record ModularSaveEnvelope(
    string Format,
    int Version,
    string GameId,
    DateTimeOffset SavedAtUtc,
    IReadOnlyDictionary<string, ModularSectionPayload> Sections)
{
    public const string CurrentFormat = "modular-game.v1";
    public const int CurrentVersion = 1;
}

/// <summary>
/// 单个可插拔能力契约（对齐 Lua kernel/multi 的 capability 模型）：
/// 游戏可按需组合所需能力。
/// </summary>
public interface IGameCapability
{
    /// <summary>全局唯一能力 ID，同时作为存档 sections 字典键。</summary>
    string Id { get; }

    /// <summary>该能力存档 section 的当前 schema 版本。</summary>
    int SchemaVersion => 1;

    /// <summary>前置依赖能力 ID 列表；构建器按拓扑序初始化并检测循环依赖。</summary>
    IReadOnlyList<string> DependsOn => [];

    /// <summary>初始化能力并向运行时注册强类型服务或订阅事件。</summary>
    void Setup(ModularRuntimeContext context);

    /// <summary>尝试产出可持久化快照；无持久化状态的能力应返回 <c>false</c>。</summary>
    bool TrySave(out ModularSectionPayload? payload)
    {
        payload = null;
        return false;
    }

    /// <summary>从已迁移至当前 <see cref="SchemaVersion"/> 的载荷恢复内部状态。</summary>
    void Restore(ModularSectionPayload payload)
    {
    }

    /// <summary>运行时销毁或安装回滚时清理订阅与瞬态资源（逆序调用）。</summary>
    void Teardown(ModularRuntimeContext context)
    {
    }
}

/// <summary>单步信封迁移：将旧版 <see cref="ModularSaveEnvelope"/> 从 <see cref="FromVersion"/> 升级到 +1。</summary>
public interface IModularEnvelopeMigration
{
    int FromVersion { get; }
    int ToVersion => FromVersion + 1;
    ModularSaveEnvelope Upgrade(ModularSaveEnvelope envelope);
}

/// <summary>单步节迁移：将某个能力的旧版 <see cref="ModularSectionPayload"/> 从 <see cref="FromVersion"/> 升级到 +1。</summary>
public interface IModularSectionMigration
{
    string CapabilityId { get; }
    int FromVersion { get; }
    int ToVersion => FromVersion + 1;
    ModularSectionPayload Upgrade(ModularSectionPayload payload);
}

/// <summary>函数式信封迁移适配器，便于游戏项目以轻量 lambda 注册升级步骤。</summary>
public sealed class DelegateModularEnvelopeMigration : IModularEnvelopeMigration
{
    private readonly Func<ModularSaveEnvelope, ModularSaveEnvelope> _upgrade;

    public DelegateModularEnvelopeMigration(int fromVersion, Func<ModularSaveEnvelope, ModularSaveEnvelope> upgrade)
    {
        ArgumentNullException.ThrowIfNull(upgrade);
        if (fromVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fromVersion), "FromVersion cannot be negative.");
        }

        FromVersion = fromVersion;
        _upgrade = upgrade;
    }

    public int FromVersion { get; }

    public ModularSaveEnvelope Upgrade(ModularSaveEnvelope envelope) => _upgrade(envelope);
}

/// <summary>函数式节迁移适配器，便于游戏项目按能力版本逐步迁移。</summary>
public sealed class DelegateModularSectionMigration : IModularSectionMigration
{
    private readonly Func<ModularSectionPayload, ModularSectionPayload> _upgrade;

    public DelegateModularSectionMigration(
        string capabilityId,
        int fromVersion,
        Func<ModularSectionPayload, ModularSectionPayload> upgrade)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capabilityId);
        ArgumentNullException.ThrowIfNull(upgrade);
        if (fromVersion < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fromVersion), "FromVersion cannot be negative.");
        }

        CapabilityId = capabilityId.Trim();
        FromVersion = fromVersion;
        _upgrade = upgrade;
    }

    public string CapabilityId { get; }
    public int FromVersion { get; }

    public ModularSectionPayload Upgrade(ModularSectionPayload payload) => _upgrade(payload);
}

/// <summary>模块化存档迁移异常，复用统一诊断错误码。</summary>
public sealed class ModularSaveMigrationException : InvalidOperationException
{
    public ModularSaveMigrationException(string diagnosticCode, string message)
        : base($"[{diagnosticCode}] {message}")
    {
        DiagnosticCode = diagnosticCode;
    }

    public string DiagnosticCode { get; }
}

/// <summary>
/// 模块化存档两级迁移链（先升级信封格式版本，再按活跃能力升级各 section 版本）。
/// </summary>
public sealed class ModularSaveMigrationChain
{
    private readonly Dictionary<int, IModularEnvelopeMigration> _envelopeMigrations = new();
    private readonly Dictionary<(string CapabilityId, int FromVersion), IModularSectionMigration> _sectionMigrations = new();

    public ModularSaveMigrationChain RegisterEnvelopeMigration(IModularEnvelopeMigration migration)
    {
        ArgumentNullException.ThrowIfNull(migration);
        if (migration.FromVersion < 0 || migration.ToVersion <= migration.FromVersion)
        {
            throw new ArgumentOutOfRangeException(
                nameof(migration),
                $"Envelope migration must advance forward from a non-negative version (got {migration.FromVersion} -> {migration.ToVersion}).");
        }

        if (!_envelopeMigrations.TryAdd(migration.FromVersion, migration))
        {
            throw new InvalidOperationException($"Duplicate envelope migration from version {migration.FromVersion}.");
        }

        return this;
    }

    public ModularSaveMigrationChain RegisterEnvelopeMigration(
        int fromVersion,
        Func<ModularSaveEnvelope, ModularSaveEnvelope> upgrade) =>
        RegisterEnvelopeMigration(new DelegateModularEnvelopeMigration(fromVersion, upgrade));

    public ModularSaveMigrationChain RegisterSectionMigration(IModularSectionMigration migration)
    {
        ArgumentNullException.ThrowIfNull(migration);
        ArgumentException.ThrowIfNullOrWhiteSpace(migration.CapabilityId);
        if (migration.FromVersion < 0 || migration.ToVersion <= migration.FromVersion)
        {
            throw new ArgumentOutOfRangeException(
                nameof(migration),
                $"Section migration for '{migration.CapabilityId}' must advance forward from a non-negative version (got {migration.FromVersion} -> {migration.ToVersion}).");
        }

        var capabilityId = migration.CapabilityId.Trim();
        var key = (capabilityId, migration.FromVersion);
        if (!_sectionMigrations.TryAdd(key, migration))
        {
            throw new InvalidOperationException(
                $"Duplicate section migration for '{capabilityId}' from version {migration.FromVersion}.");
        }

        return this;
    }

    public ModularSaveMigrationChain RegisterSectionMigration(
        string capabilityId,
        int fromVersion,
        Func<ModularSectionPayload, ModularSectionPayload> upgrade) =>
        RegisterSectionMigration(new DelegateModularSectionMigration(capabilityId, fromVersion, upgrade));

    public ModularSaveEnvelope UpgradeEnvelopeTo(ModularSaveEnvelope envelope, int targetVersion)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (envelope.Version > targetVersion)
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.VersionUnsupported,
                $"Save envelope version {envelope.Version} is newer than supported version {targetVersion}.");
        }

        var current = envelope;
        while (current.Version < targetVersion)
        {
            if (!_envelopeMigrations.TryGetValue(current.Version, out var step))
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"No envelope migration registered from version {current.Version} toward {targetVersion}.");
            }

            var upgraded = step.Upgrade(current)
                ?? throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Envelope migration from version {current.Version} returned null.");
            if (upgraded.Version != step.ToVersion || upgraded.Version <= current.Version || upgraded.Version > targetVersion)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Envelope migration from {current.Version} must produce version {step.ToVersion} (within ({current.Version}, {targetVersion}]), got {upgraded.Version}.");
            }

            current = upgraded;
        }

        return current;
    }

    public ModularSectionPayload UpgradeSectionTo(
        string capabilityId,
        ModularSectionPayload payload,
        int targetVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capabilityId);
        ArgumentNullException.ThrowIfNull(payload);
        var id = capabilityId.Trim();

        if (payload.Version > targetVersion)
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.VersionUnsupported,
                $"Section '{id}' version {payload.Version} is newer than supported version {targetVersion}.");
        }

        var current = payload;
        while (current.Version < targetVersion)
        {
            if (!_sectionMigrations.TryGetValue((id, current.Version), out var step))
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"No section migration registered for '{id}' from version {current.Version} toward {targetVersion}.");
            }

            var upgraded = step.Upgrade(current)
                ?? throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Section migration for '{id}' from version {current.Version} returned null.");
            if (upgraded.Version != step.ToVersion || upgraded.Version <= current.Version || upgraded.Version > targetVersion)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Section migration for '{id}' from {current.Version} must produce version {step.ToVersion} (within ({current.Version}, {targetVersion}]), got {upgraded.Version}.");
            }

            current = upgraded;
        }

        return current;
    }
}

/// <summary>
/// 运行时内嵌确定性事件总线（无全局静态单例，随运行时释放而销毁）。
/// </summary>
public sealed class ModularSessionEventBus
{
    private readonly Dictionary<string, TopicHandlers> _handlers = new(StringComparer.Ordinal);
    private long _nextTokenId = 1;

    private sealed record SubscriptionEntry(long TokenId, Delegate Callback);

    private sealed class TopicHandlers
    {
        public readonly List<SubscriptionEntry> Entries = [];
        public SubscriptionEntry[] Snapshot = [];
        public bool Dirty;

        public SubscriptionEntry[] GetSnapshot()
        {
            if (Dirty)
            {
                Snapshot = Entries.Count == 0 ? [] : Entries.ToArray();
                Dirty = false;
            }

            return Snapshot;
        }
    }

    private sealed class SubscriptionToken(ModularSessionEventBus bus, string topic, long tokenId) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            bus.Unsubscribe(topic, tokenId);
        }
    }

    public IDisposable Subscribe<TPayload>(string topic, Action<TPayload> handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        ArgumentNullException.ThrowIfNull(handler);
        var normalized = topic.Trim();

        if (!_handlers.TryGetValue(normalized, out var bucket))
        {
            bucket = new TopicHandlers();
            _handlers[normalized] = bucket;
        }

        var tokenId = _nextTokenId++;
        bucket.Entries.Add(new SubscriptionEntry(tokenId, handler));
        bucket.Dirty = true;
        return new SubscriptionToken(this, normalized, tokenId);
    }

    public int Publish<TPayload>(string topic, TPayload payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        var normalized = topic.Trim();
        if (!_handlers.TryGetValue(normalized, out var bucket) || bucket.Entries.Count == 0)
        {
            return 0;
        }

        var snapshot = bucket.GetSnapshot();
        var delivered = 0;
        foreach (var entry in snapshot)
        {
            if (entry.Callback is Action<TPayload> typed)
            {
                typed(payload);
                delivered++;
            }
        }

        return delivered;
    }

    private void Unsubscribe(string topic, long tokenId)
    {
        if (!_handlers.TryGetValue(topic, out var bucket))
        {
            return;
        }

        var list = bucket.Entries;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i].TokenId == tokenId)
            {
                list.RemoveAt(i);
                bucket.Dirty = true;
                break;
            }
        }

        if (list.Count == 0)
        {
            _handlers.Remove(topic);
        }
    }
}

/// <summary>
/// 模块化运行时的能力协作上下文：提供能力查询、服务注册表、事件总线、注入时钟与随机源。
/// </summary>
public sealed class ModularRuntimeContext
{
    private readonly Dictionary<string, IGameCapability> _capabilitiesById;
    private readonly Dictionary<Type, object> _services = new();

    internal ModularRuntimeContext(
        string gameId,
        IClock clock,
        IRandomService random,
        Dictionary<string, IGameCapability> capabilitiesById)
    {
        GameId = gameId;
        Clock = clock;
        Random = random;
        _capabilitiesById = capabilitiesById;
    }

    public string GameId { get; }
    public IClock Clock { get; }
    public IRandomService Random { get; }
    public ModularSessionEventBus Events { get; } = new();
    public GameExtensionState Extensions { get; } = new();

    public bool HasCapability(string id) =>
        !string.IsNullOrWhiteSpace(id) && _capabilitiesById.ContainsKey(id.Trim());

    public IGameCapability GetCapability(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var key = id.Trim();
        if (!_capabilitiesById.TryGetValue(key, out var capability))
        {
            throw new KeyNotFoundException($"Capability '{key}' is not registered in this modular runtime.");
        }

        return capability;
    }

    public TCapability GetCapability<TCapability>(string id) where TCapability : class, IGameCapability
    {
        var capability = GetCapability(id);
        return capability as TCapability
            ?? throw new InvalidCastException($"Capability '{id}' is '{capability.GetType().Name}', not '{typeof(TCapability).Name}'.");
    }

    public TCapability GetCapability<TCapability>() where TCapability : class, IGameCapability
    {
        foreach (var capability in _capabilitiesById.Values)
        {
            if (capability is TCapability match)
            {
                return match;
            }
        }

        throw new KeyNotFoundException($"No capability implementing '{typeof(TCapability).Name}' is registered.");
    }

    public void RegisterService<TService>(TService service) where TService : class
    {
        ArgumentNullException.ThrowIfNull(service);
        _services[typeof(TService)] = service;
    }

    public bool TryGetService<TService>(out TService? service) where TService : class
    {
        if (_services.TryGetValue(typeof(TService), out var obj) && obj is TService typed)
        {
            service = typed;
            return true;
        }

        service = null;
        return false;
    }

    public TService GetService<TService>() where TService : class =>
        TryGetService<TService>(out var service) && service is not null
            ? service
            : throw new KeyNotFoundException($"Service '{typeof(TService).Name}' is not registered in this modular runtime.");
}

/// <summary>
/// 引擎无关、题材无关的模块化多品类游戏运行时：
/// 通过组合 <see cref="IGameCapability"/> 组装玩法内核，彻底脱离 <c>Game.Application.GameSession</c> 的单一 RPG 耦合。
/// </summary>
public sealed class ModularGameRuntime : IDisposable
{
    private readonly IReadOnlyList<IGameCapability> _orderedCapabilities;
    private bool _disposed;

    internal ModularGameRuntime(
        ModularRuntimeContext context,
        IReadOnlyList<IGameCapability> orderedCapabilities)
    {
        Context = context;
        _orderedCapabilities = orderedCapabilities;
    }

    public string GameId => Context.GameId;
    public ModularRuntimeContext Context { get; }
    public IReadOnlyList<IGameCapability> Capabilities => _orderedCapabilities;

    public bool HasCapability(string id) => Context.HasCapability(id);
    public IGameCapability GetCapability(string id) => Context.GetCapability(id);
    public TCapability GetCapability<TCapability>(string id) where TCapability : class, IGameCapability =>
        Context.GetCapability<TCapability>(id);
    public TCapability GetCapability<TCapability>() where TCapability : class, IGameCapability =>
        Context.GetCapability<TCapability>();
    public TService GetService<TService>() where TService : class => Context.GetService<TService>();

    /// <summary>收集全部活跃能力快照并打包为模块化存档信封。</summary>
    public const string ExtensionsSectionId = "core.extensions";

    public ModularSaveEnvelope Save()
    {
        ThrowIfDisposed();
        var sections = new Dictionary<string, ModularSectionPayload>(StringComparer.Ordinal);
        foreach (var capability in _orderedCapabilities)
        {
            if (capability.TrySave(out var payload) && payload is not null)
            {
                sections[capability.Id.Trim()] = payload;
            }
        }

        var extRecord = Context.Extensions.ToRecord();
        if (extRecord is not null)
        {
            sections[ExtensionsSectionId] = ModularSectionPayload.FromValue(
                version: 1,
                extRecord,
                FoundationJsonContext.PortableDefault.GameExtensionStateRecord);
        }

        return new ModularSaveEnvelope(
            Format: ModularSaveEnvelope.CurrentFormat,
            Version: ModularSaveEnvelope.CurrentVersion,
            GameId: Context.GameId,
            SavedAtUtc: Context.Clock.UtcNow,
            Sections: sections);
    }

    /// <summary>使用 NativeAOT STJ 源生成上下文将当前状态序列化为 JSON 字符串。</summary>
    public string SaveToJson(bool indented = false)
    {
        var envelope = Save();
        var typeInfo = indented
            ? FoundationJsonContext.PortableIndented.ModularSaveEnvelope
            : FoundationJsonContext.PortableDefault.ModularSaveEnvelope;
        return JsonSerializer.Serialize(envelope, typeInfo);
    }

    /// <summary>先校对 GameId、执行信封与各节点迁移，再按拓扑顺序恢复每个已注册能力的状态。</summary>
    public void Restore(ModularSaveEnvelope envelope, ModularSaveMigrationChain? migrations = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(envelope);

        if (!string.Equals(envelope.GameId, Context.GameId, StringComparison.Ordinal))
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.GameIdMismatch,
                $"Save belongs to game '{envelope.GameId}', expected '{Context.GameId}'.");
        }

        if (envelope.Sections is null)
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.FormatInvalid,
                "Modular save envelope Sections cannot be null.");
        }

        var migratedEnvelope = migrations is not null
            ? migrations.UpgradeEnvelopeTo(envelope, ModularSaveEnvelope.CurrentVersion)
            : envelope;

        if (!string.Equals(migratedEnvelope.Format, ModularSaveEnvelope.CurrentFormat, StringComparison.Ordinal))
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.FormatInvalid,
                $"Unsupported modular save envelope format '{migratedEnvelope.Format}' (expected '{ModularSaveEnvelope.CurrentFormat}').");
        }

        if (migratedEnvelope.Version != ModularSaveEnvelope.CurrentVersion)
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.VersionUnsupported,
                $"Unsupported modular save envelope version {migratedEnvelope.Version} (expected {ModularSaveEnvelope.CurrentVersion}).");
        }

        if (migratedEnvelope.Sections is null)
        {
            throw new ModularSaveMigrationException(
                SaveDiagnosticCodes.FormatInvalid,
                "Migrated modular save envelope Sections cannot be null.");
        }

        GameExtensionState? stagedExtensions = null;
        if (migratedEnvelope.Sections.TryGetValue(ExtensionsSectionId, out var extPayload))
        {
            if (extPayload is null)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.FormatInvalid,
                    $"Section '{ExtensionsSectionId}' payload cannot be null.");
            }

            if (extPayload.Version != 1)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Section '{ExtensionsSectionId}' version {extPayload.Version} is unsupported (expected 1).");
            }

            var extRecord = extPayload.Deserialize(FoundationJsonContext.PortableDefault.GameExtensionStateRecord);
            stagedExtensions = GameExtensionState.Restore(extRecord);
        }

        var staged = new List<(IGameCapability Capability, ModularSectionPayload Payload)>(_orderedCapabilities.Count);
        foreach (var capability in _orderedCapabilities)
        {
            var capabilityId = capability.Id.Trim();
            if (!migratedEnvelope.Sections.TryGetValue(capabilityId, out var rawPayload))
            {
                continue;
            }

            if (rawPayload is null)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.FormatInvalid,
                    $"Section '{capabilityId}' payload cannot be null.");
            }

            var targetVersion = capability.SchemaVersion;
            var migratedPayload = migrations is not null
                ? migrations.UpgradeSectionTo(capabilityId, rawPayload, targetVersion)
                : rawPayload;

            if (migratedPayload.Version != targetVersion)
            {
                throw new ModularSaveMigrationException(
                    SaveDiagnosticCodes.VersionUnsupported,
                    $"Section '{capabilityId}' version {migratedPayload.Version} does not match expected schema version {targetVersion}.");
            }

            staged.Add((capability, migratedPayload));
        }

        var priorExtensions = Context.Extensions.Entries.Count == 0
            ? null
            : new Dictionary<string, string>(Context.Extensions.Entries, StringComparer.Ordinal);
        var priorCapabilities = new List<(IGameCapability Capability, ModularSectionPayload? Payload)>(staged.Count);
        foreach (var (capability, _) in staged)
        {
            ModularSectionPayload? priorPayload = null;
            if (capability.TrySave(out var saved))
            {
                priorPayload = saved;
            }

            priorCapabilities.Add((capability, priorPayload));
        }

        Context.Extensions.Clear();
        if (stagedExtensions is not null)
        {
            foreach (var entry in stagedExtensions.Entries)
            {
                Context.Extensions.SetRaw(entry.Key, entry.Value);
            }
        }

        var appliedCount = 0;
        try
        {
            foreach (var (capability, payload) in staged)
            {
                appliedCount++;
                capability.Restore(payload);
            }
        }
        catch
        {
            for (var i = appliedCount - 1; i >= 0; i--)
            {
                var (capability, priorPayload) = priorCapabilities[i];
                if (priorPayload is null)
                {
                    continue;
                }

                try
                {
                    capability.Restore(priorPayload);
                }
                catch
                {
                    // 不吞掉触发回滚的原始异常；尽力恢复已完成能力。
                }
            }

            Context.Extensions.Clear();
            if (priorExtensions is not null)
            {
                foreach (var entry in priorExtensions)
                {
                    Context.Extensions.SetRaw(entry.Key, entry.Value);
                }
            }

            throw;
        }
    }

    /// <summary>使用 NativeAOT STJ 源生成上下文从 JSON 恢复模块化存档（含可选迁移链）。</summary>
    public void RestoreFromJson(string json, ModularSaveMigrationChain? migrations = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var envelope = JsonSerializer.Deserialize(json, FoundationJsonContext.PortableDefault.ModularSaveEnvelope)
            ?? throw new InvalidDataException("Modular save JSON deserialized to null.");
        Restore(envelope, migrations);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        List<Exception>? errors = null;
        for (var i = _orderedCapabilities.Count - 1; i >= 0; i--)
        {
            try
            {
                _orderedCapabilities[i].Teardown(Context);
            }
            catch (Exception ex)
            {
                errors ??= [];
                errors.Add(ex);
            }
        }

        if (errors is not null)
        {
            throw new AggregateException("One or more capabilities failed during Teardown.", errors);
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}

/// <summary>
/// 能力组装与拓扑排序构建器：验证依赖完整性与无环性，Setup 失败时自动逆序 Teardown 已初始化模块。
/// </summary>
public sealed class ModularRuntimeBuilder
{
    private readonly string _gameId;
    private readonly List<IGameCapability> _capabilities = [];
    private IClock _clock = SystemClock.Instance;
    private IRandomService _random = SystemRandomService.Instance;

    public ModularRuntimeBuilder(string gameId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        _gameId = gameId.Trim();
    }

    public ModularRuntimeBuilder WithClock(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
        return this;
    }

    public ModularRuntimeBuilder WithRandom(IRandomService random)
    {
        ArgumentNullException.ThrowIfNull(random);
        _random = random;
        return this;
    }

    public ModularRuntimeBuilder AddCapability(IGameCapability capability)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentException.ThrowIfNullOrWhiteSpace(capability.Id);
        _capabilities.Add(capability);
        return this;
    }

    public ModularGameRuntime Build()
    {
        var byId = new Dictionary<string, IGameCapability>(StringComparer.Ordinal);
        foreach (var cap in _capabilities)
        {
            var id = cap.Id.Trim();
            if (string.Equals(id, ModularGameRuntime.ExtensionsSectionId, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"Capability ID '{ModularGameRuntime.ExtensionsSectionId}' is reserved for runtime extensions.",
                    "capabilities");
            }

            if (!byId.TryAdd(id, cap))
            {
                throw new ArgumentException($"Duplicate capability ID '{id}'.", "capabilities");
            }
        }

        var ordered = ResolveDependencyOrder(_capabilities, byId);
        var context = new ModularRuntimeContext(_gameId, _clock, _random, byId);
        var initialized = new List<IGameCapability>(ordered.Count);

        try
        {
            foreach (var cap in ordered)
            {
                cap.Setup(context);
                initialized.Add(cap);
            }
        }
        catch
        {
            for (var i = initialized.Count - 1; i >= 0; i--)
            {
                try
                {
                    initialized[i].Teardown(context);
                }
                catch
                {
                    // 保持原始 Setup 异常不被回滚异常掩盖
                }
            }

            throw;
        }

        return new ModularGameRuntime(context, ordered);
    }

    private static IReadOnlyList<IGameCapability> ResolveDependencyOrder(
        List<IGameCapability> registrationOrder,
        Dictionary<string, IGameCapability> byId)
    {
        var ordered = new List<IGameCapability>(registrationOrder.Count);
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 0=unvisited, 1=visiting, 2=visited

        void Visit(IGameCapability cap, Stack<string> path)
        {
            var id = cap.Id.Trim();
            if (state.TryGetValue(id, out var visitState))
            {
                if (visitState == 2)
                {
                    return;
                }

                if (visitState == 1)
                {
                    var cycle = string.Join(" -> ", path.Reverse().Append(id));
                    throw new InvalidOperationException($"Cyclic capability dependency detected: {cycle}");
                }
            }

            state[id] = 1;
            path.Push(id);

            if (cap.DependsOn is not null)
            {
                foreach (var dep in cap.DependsOn)
                {
                    if (string.IsNullOrWhiteSpace(dep))
                    {
                        continue;
                    }

                    var depId = dep.Trim();
                    if (!byId.TryGetValue(depId, out var depCap))
                    {
                        throw new InvalidOperationException(
                            $"Capability '{id}' depends on missing capability '{depId}'.");
                    }

                    Visit(depCap, path);
                }
            }

            path.Pop();
            state[id] = 2;
            ordered.Add(cap);
        }

        var stack = new Stack<string>();
        foreach (var cap in registrationOrder)
        {
            Visit(cap, stack);
        }

        return ordered;
    }
}

/// <summary>内置定步长仿真能力适配器（动作/塔防/即时策略/模拟经营）。</summary>
public sealed class FixedStepSimulationCapability : IGameCapability
{
    public FixedStepSimulationCapability(FixedStepOptions? options = null)
    {
        Scheduler = new FixedStepScheduler(options);
    }

    public string Id => FixedStepScheduler.DefaultExtensionModuleId;
    public int SchemaVersion => 1;
    public FixedStepScheduler Scheduler { get; }

    public void Setup(ModularRuntimeContext context)
    {
        context.RegisterService(Scheduler);
    }

    public FixedStepAdvanceResult Advance(double deltaSeconds) => Scheduler.Advance(deltaSeconds);

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            Scheduler.ToSnapshot(),
            FoundationJsonContext.PortableDefault.FixedStepSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(FoundationJsonContext.PortableDefault.FixedStepSnapshot);
        Scheduler.Restore(snapshot);
    }
}

/// <summary>内置跨品类状态效果/Buff 容器能力适配器（卡牌/肉鸽/战术/RPG 通用）。</summary>
public sealed class StatusEffectsCapability : IGameCapability
{
    private ModularRuntimeContext? _context;
    private Action<StatusEffectPeriodicTrigger>? _periodicForwarder;

    public StatusEffectsCapability(IEnumerable<StatusEffectDefinition> definitions)
    {
        Container = new StatusEffectContainer(definitions);
    }

    public string Id => StatusEffectContainer.DefaultExtensionModuleId;
    public int SchemaVersion => 1;
    public StatusEffectContainer Container { get; }

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_periodicForwarder is not null)
        {
            Container.PeriodicTriggered -= _periodicForwarder;
        }

        _context = context;
        context.RegisterService(Container);
        _periodicForwarder = trigger => _context?.Events.Publish(StatusEffectContainer.PeriodicEventTopic, trigger);
        Container.PeriodicTriggered += _periodicForwarder;
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            Container.ToSnapshot(),
            FoundationJsonContext.PortableDefault.StatusEffectSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(FoundationJsonContext.PortableDefault.StatusEffectSnapshot);
        Container.Restore(snapshot);
    }

    public void Teardown(ModularRuntimeContext context)
    {
        if (_periodicForwarder is not null)
        {
            Container.PeriodicTriggered -= _periodicForwarder;
            _periodicForwarder = null;
        }

        _context = null;
    }
}

/// <summary>内置多语言本地化能力适配器。</summary>
public sealed class LocalizationCapability : IGameCapability
{
    public LocalizationCapability(
        string initialLocale,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> tables,
        IReadOnlyList<string>? fallbackChain = null,
        bool throwOnMissingKey = false)
    {
        Catalog = new LocalizationCatalog(initialLocale, tables, fallbackChain, throwOnMissingKey);
    }

    public string Id => LocalizationCatalog.DefaultExtensionModuleId;
    public int SchemaVersion => 1;
    public LocalizationCatalog Catalog { get; }

    public void Setup(ModularRuntimeContext context)
    {
        context.RegisterService(Catalog);
    }

    public bool TrySave(out ModularSectionPayload? payload)
    {
        payload = ModularSectionPayload.FromValue(
            SchemaVersion,
            Catalog.ToSnapshot(),
            FoundationJsonContext.PortableDefault.LocalizationSnapshot);
        return true;
    }

    public void Restore(ModularSectionPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var snapshot = payload.Deserialize(FoundationJsonContext.PortableDefault.LocalizationSnapshot);
        Catalog.Restore(snapshot);
    }
}

/// <summary>内置效用 AI 决策能力适配器（纯无状态打分，不额外产生存档节）。</summary>
public sealed class UtilityAiCapability : IGameCapability
{
    public string Id => "core.ai.utility";
    public int SchemaVersion => 1;

    public void Setup(ModularRuntimeContext context)
    {
        context.RegisterService(this);
    }

    public IReadOnlyList<UtilityEvaluatedAction> EvaluateAll(IEnumerable<UtilityActionCandidate> candidates) =>
        UtilityAiSelector.EvaluateAll(candidates);

    public UtilityEvaluatedAction? DecideBest(IEnumerable<UtilityActionCandidate> candidates) =>
        UtilityAiSelector.DecideBest(candidates);
}
