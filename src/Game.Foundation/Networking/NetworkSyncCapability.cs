using Game.Foundation.Runtime;

namespace Game.Foundation.Networking;

/// <summary>引擎无关 3D 向量值类型，供动作移动预测、纠偏与远端插值复用（零 GC 分配）。</summary>
public readonly record struct NetVec3(float X, float Y, float Z)
{
    public static NetVec3 Zero => default;

    public float DistanceSquaredTo(NetVec3 other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        var dz = Z - other.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    public float DistanceTo(NetVec3 other) => MathF.Sqrt(DistanceSquaredTo(other));

    public static NetVec3 Lerp(NetVec3 a, NetVec3 b, float t)
    {
        var clamped = Math.Clamp(t, 0f, 1f);
        return new NetVec3(
            a.X + (b.X - a.X) * clamped,
            a.Y + (b.Y - a.Y) * clamped,
            a.Z + (b.Z - a.Z) * clamped);
    }

    public static NetVec3 operator +(NetVec3 a, NetVec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static NetVec3 operator -(NetVec3 a, NetVec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static NetVec3 operator *(NetVec3 a, float s) => new(a.X * s, a.Y * s, a.Z * s);
}

public readonly record struct PredictedInputFrame<TInput>(
    uint Sequence,
    double TimestampSeconds,
    TInput Input);

public readonly record struct ReconciliationResult(
    NetVec3 Position,
    bool Snapped,
    int ReplayedInputs,
    float ErrorDistance);

/// <summary>
/// 有界客户端输入预测缓冲：记录尚未获权威确认的输入序列，支持按 ack 序号裁剪、重演与位置平滑纠偏。
/// </summary>
public sealed class InputPredictionBuffer<TInput>
{
    private readonly PredictedInputFrame<TInput>[] _ring;
    private int _head;
    private int _count;

    public InputPredictionBuffer(int maxCapacity = 256)
    {
        if (maxCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCapacity), "MaxCapacity must be at least 1.");
        }

        _ring = new PredictedInputFrame<TInput>[maxCapacity];
    }

    public int Capacity => _ring.Length;
    public int Count => _count;
    public uint LastAssignedSequence { get; private set; }
    public uint LastAcknowledgedSequence { get; private set; }

    public PredictedInputFrame<TInput> Enqueue(double timestampSeconds, TInput input)
    {
        var sequence = unchecked(++LastAssignedSequence);
        var frame = new PredictedInputFrame<TInput>(sequence, timestampSeconds, input);

        if (_count == _ring.Length)
        {
            _head = (_head + 1) % _ring.Length;
            _count--;
        }

        var tail = (_head + _count) % _ring.Length;
        _ring[tail] = frame;
        _count++;
        return frame;
    }

    public int Acknowledge(uint ackSequence)
    {
        if (unchecked((int)(ackSequence - LastAcknowledgedSequence)) > 0)
        {
            LastAcknowledgedSequence = ackSequence;
        }

        var removed = 0;
        while (_count > 0 && unchecked((int)(_ring[_head].Sequence - ackSequence)) <= 0)
        {
            _ring[_head] = default;
            _head = (_head + 1) % _ring.Length;
            _count--;
            removed++;
        }

        return removed;
    }

    public int CopyPending(IList<PredictedInputFrame<TInput>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        for (var i = 0; i < _count; i++)
        {
            destination.Add(_ring[(_head + i) % _ring.Length]);
        }

        return _count;
    }

    public ReconciliationResult ReconcileVector3(
        NetVec3 authoritativePosition,
        uint ackSequence,
        Func<NetVec3, PredictedInputFrame<TInput>, NetVec3> stepInput,
        NetVec3 currentPredictedPosition,
        float snapThreshold = 2.0f,
        float smoothBlend = 0.25f)
    {
        ArgumentNullException.ThrowIfNull(stepInput);
        if (float.IsNaN(snapThreshold) || float.IsInfinity(snapThreshold) || snapThreshold < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(snapThreshold), "SnapThreshold must be finite non-negative.");
        }

        if (float.IsNaN(smoothBlend) || float.IsInfinity(smoothBlend))
        {
            throw new ArgumentOutOfRangeException(nameof(smoothBlend), "SmoothBlend must be finite.");
        }

        var clampedBlend = Math.Clamp(smoothBlend, 0f, 1f);
        Acknowledge(ackSequence);

        var replayed = authoritativePosition;
        for (var i = 0; i < _count; i++)
        {
            replayed = stepInput(replayed, _ring[(_head + i) % _ring.Length]);
        }

        var errSq = replayed.DistanceSquaredTo(currentPredictedPosition);
        var err = MathF.Sqrt(errSq);
        if (errSq > snapThreshold * snapThreshold)
        {
            return new ReconciliationResult(replayed, Snapped: true, _count, err);
        }

        var blended = errSq < 1e-6f
            ? replayed
            : NetVec3.Lerp(currentPredictedPosition, replayed, clampedBlend);
        return new ReconciliationResult(blended, Snapped: false, _count, err);
    }

    public void Clear()
    {
        Array.Clear(_ring);
        _head = 0;
        _count = 0;
    }
}

public readonly record struct RemoteEntitySnapshot(
    uint EntityId,
    double ServerTimeSeconds,
    NetVec3 Position,
    float YawRadians,
    uint StateFlags = 0,
    int CurrentHp = 0,
    int MaxHp = 0);

public readonly record struct InterpolatedEntityState(
    uint EntityId,
    NetVec3 Position,
    float YawRadians,
    uint StateFlags,
    int CurrentHp,
    int MaxHp,
    bool Extrapolated);

/// <summary>
/// 远端实体快照时间轴插值器（含可控时间上限的线性外推与 AOI 脱视清理）。
/// </summary>
public sealed class EntitySnapshotInterpolator
{
    private sealed class SnapshotRing
    {
        private readonly RemoteEntitySnapshot[] _ring;
        private int _head;
        private int _count;

        public SnapshotRing(int capacity)
        {
            _ring = new RemoteEntitySnapshot[capacity];
        }

        public int Count => _count;
        public RemoteEntitySnapshot this[int index] => _ring[(_head + index) % _ring.Length];
        public RemoteEntitySnapshot First => _ring[_head];
        public RemoteEntitySnapshot Last => _ring[(_head + _count - 1) % _ring.Length];

        public void Add(RemoteEntitySnapshot snapshot)
        {
            if (_count == 0 || snapshot.ServerTimeSeconds > Last.ServerTimeSeconds)
            {
                if (_count == _ring.Length)
                {
                    // 稳态顺序入队与淘汰最旧帧均 O(1)，零数组搬移
                    _ring[_head] = snapshot;
                    _head = (_head + 1) % _ring.Length;
                }
                else
                {
                    _ring[(_head + _count) % _ring.Length] = snapshot;
                    _count++;
                }
                return;
            }

            // 偶发乱序包或同时间戳替换
            var insertAt = _count;
            for (var i = _count - 1; i >= 0; i--)
            {
                var idx = (_head + i) % _ring.Length;
                if (Math.Abs(_ring[idx].ServerTimeSeconds - snapshot.ServerTimeSeconds) < 1e-9)
                {
                    _ring[idx] = snapshot;
                    return;
                }

                if (_ring[idx].ServerTimeSeconds < snapshot.ServerTimeSeconds)
                {
                    insertAt = i + 1;
                    break;
                }

                if (i == 0)
                {
                    insertAt = 0;
                }
            }

            if (_count == _ring.Length)
            {
                if (insertAt == 0)
                {
                    return; // 比当前窗口最旧快照更旧且缓冲已满，直接丢弃
                }

                for (var i = 0; i < insertAt - 1; i++)
                {
                    _ring[(_head + i) % _ring.Length] = _ring[(_head + i + 1) % _ring.Length];
                }

                _ring[(_head + insertAt - 1) % _ring.Length] = snapshot;
            }
            else
            {
                for (var i = _count; i > insertAt; i--)
                {
                    _ring[(_head + i) % _ring.Length] = _ring[(_head + i - 1) % _ring.Length];
                }

                _ring[(_head + insertAt) % _ring.Length] = snapshot;
                _count++;
            }
        }
    }

    private readonly Dictionary<uint, SnapshotRing> _entities = new();
    private readonly int _maxSnapshotsPerEntity;
    private readonly double _maxExtrapolationSeconds;

    public EntitySnapshotInterpolator(
        int maxSnapshotsPerEntity = 32,
        double maxExtrapolationSeconds = 0.15)
    {
        if (maxSnapshotsPerEntity < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSnapshotsPerEntity), "Must retain at least 2 snapshots per entity.");
        }

        if (double.IsNaN(maxExtrapolationSeconds) || double.IsInfinity(maxExtrapolationSeconds) || maxExtrapolationSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxExtrapolationSeconds), "MaxExtrapolationSeconds must be finite non-negative.");
        }

        _maxSnapshotsPerEntity = maxSnapshotsPerEntity;
        _maxExtrapolationSeconds = maxExtrapolationSeconds;
    }

    public int TrackedEntityCount => _entities.Count;

    public void Ingest(RemoteEntitySnapshot snapshot)
    {
        if (double.IsNaN(snapshot.ServerTimeSeconds) || double.IsInfinity(snapshot.ServerTimeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "ServerTimeSeconds must be finite.");
        }

        if (!_entities.TryGetValue(snapshot.EntityId, out var ring))
        {
            ring = new SnapshotRing(_maxSnapshotsPerEntity);
            _entities[snapshot.EntityId] = ring;
        }

        ring.Add(snapshot);
    }

    public bool TrySample(uint entityId, double renderServerTimeSeconds, out InterpolatedEntityState state)
    {
        if (double.IsNaN(renderServerTimeSeconds) || double.IsInfinity(renderServerTimeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(renderServerTimeSeconds), "RenderServerTimeSeconds must be finite.");
        }

        if (!_entities.TryGetValue(entityId, out var list) || list.Count == 0)
        {
            state = default;
            return false;
        }

        if (list.Count == 1 || renderServerTimeSeconds <= list[0].ServerTimeSeconds)
        {
            var first = list[0];
            state = new InterpolatedEntityState(
                entityId,
                first.Position,
                first.YawRadians,
                first.StateFlags,
                first.CurrentHp,
                first.MaxHp,
                Extrapolated: false);
            return true;
        }

        var lastIndex = list.Count - 1;
        var last = list[lastIndex];
        if (renderServerTimeSeconds >= last.ServerTimeSeconds)
        {
            var dtSinceLast = renderServerTimeSeconds - last.ServerTimeSeconds;
            var prev = list[lastIndex - 1];
            var span = last.ServerTimeSeconds - prev.ServerTimeSeconds;
            if (dtSinceLast <= 1e-9 || span <= 1e-6 || _maxExtrapolationSeconds <= 0.0)
            {
                state = new InterpolatedEntityState(
                    entityId,
                    last.Position,
                    last.YawRadians,
                    last.StateFlags,
                    last.CurrentHp,
                    last.MaxHp,
                    Extrapolated: false);
                return true;
            }

            var extraDt = Math.Min(dtSinceLast, _maxExtrapolationSeconds);
            var ratio = (float)(extraDt / span);
            var extrapPos = last.Position + (last.Position - prev.Position) * ratio;
            var extrapYaw = ExtrapolateAngleRadians(prev.YawRadians, last.YawRadians, ratio);
            state = new InterpolatedEntityState(
                entityId,
                extrapPos,
                extrapYaw,
                last.StateFlags,
                last.CurrentHp,
                last.MaxHp,
                Extrapolated: true);
            return true;
        }

        for (var i = 0; i < lastIndex; i++)
        {
            var a = list[i];
            var b = list[i + 1];
            if (renderServerTimeSeconds >= a.ServerTimeSeconds && renderServerTimeSeconds <= b.ServerTimeSeconds)
            {
                var span = b.ServerTimeSeconds - a.ServerTimeSeconds;
                var alpha = span <= 1e-9 ? 1f : (float)((renderServerTimeSeconds - a.ServerTimeSeconds) / span);
                var pos = NetVec3.Lerp(a.Position, b.Position, alpha);
                var yaw = LerpAngleRadians(a.YawRadians, b.YawRadians, alpha);
                var attrSource = alpha >= 0.5f ? b : a;
                state = new InterpolatedEntityState(
                    entityId,
                    pos,
                    yaw,
                    attrSource.StateFlags,
                    attrSource.CurrentHp,
                    attrSource.MaxHp,
                    Extrapolated: false);
                return true;
            }
        }

        state = default;
        return false;
    }

    public bool RemoveEntity(uint entityId) => _entities.Remove(entityId);

    public int PruneStale(double currentServerTimeSeconds, double maxSilentSeconds)
    {
        if (double.IsNaN(currentServerTimeSeconds) || double.IsInfinity(currentServerTimeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(currentServerTimeSeconds), "CurrentServerTimeSeconds must be finite.");
        }

        if (double.IsNaN(maxSilentSeconds) || double.IsInfinity(maxSilentSeconds) || maxSilentSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSilentSeconds), "MaxSilentSeconds must be finite non-negative.");
        }

        List<uint>? toRemove = null;
        foreach (var pair in _entities)
        {
            if (pair.Value.Count == 0 || (currentServerTimeSeconds - pair.Value.Last.ServerTimeSeconds) > maxSilentSeconds)
            {
                toRemove ??= [];
                toRemove.Add(pair.Key);
            }
        }

        if (toRemove is null)
        {
            return 0;
        }

        foreach (var id in toRemove)
        {
            _entities.Remove(id);
        }

        return toRemove.Count;
    }

    public void Clear() => _entities.Clear();

    private static float ShortestAngleDelta(float from, float to)
    {
        const float TwoPi = MathF.PI * 2f;
        var diff = (to - from) % TwoPi;
        if (diff > MathF.PI)
        {
            diff -= TwoPi;
        }
        else if (diff < -MathF.PI)
        {
            diff += TwoPi;
        }

        return diff;
    }

    private static float LerpAngleRadians(float from, float to, float t) =>
        from + ShortestAngleDelta(from, to) * Math.Clamp(t, 0f, 1f);

    private static float ExtrapolateAngleRadians(float prev, float last, float ratio) =>
        last + ShortestAngleDelta(prev, last) * ratio;
}

public sealed record NetworkSyncOptions(
    double InterpolationDelaySeconds = 0.10,
    double MaxExtrapolationSeconds = 0.15,
    int MaxSnapshotsPerEntity = 32);

/// <summary>
/// 可选挂载的多人/MMOARPG 联网同步能力（<see cref="IGameCapability"/>）：
/// 仅包含客户端同步原语（通道收发、输入预测缓冲、权威时钟对齐、远端实体快照插值与事件总线路由），
/// 不将核心变成服务端，也不在单机存档产生任何联网状态污染。
/// </summary>
public sealed class NetworkSyncCapability : IGameCapability
{
    public const string DefaultCapabilityId = "core.networking.sync";
    public const string PacketReceivedEventTopic = "net.packet";

    private readonly List<NetworkPacket> _pollScratch = new(32);
    private readonly Dictionary<int, ChannelBucket> _channelHandlers = new();
    private ModularRuntimeContext? _context;
    private double _serverClockOffsetSeconds;
    private long _nextHandlerToken = 1;

    private sealed record ChannelSubscription(long TokenId, Action<NetworkPacket> Handler);

    private sealed class ChannelBucket
    {
        public readonly List<ChannelSubscription> Entries = [];
        public ChannelSubscription[] Snapshot = [];
        public bool Dirty;

        public ChannelSubscription[] GetSnapshot()
        {
            if (Dirty)
            {
                Snapshot = Entries.Count == 0 ? [] : Entries.ToArray();
                Dirty = false;
            }

            return Snapshot;
        }
    }

    private sealed class ChannelHandlerToken(NetworkSyncCapability owner, int channel, long tokenId) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner.UnregisterHandler(channel, tokenId);
        }
    }

    public NetworkSyncCapability(INetworkTransport transport, NetworkSyncOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        Transport = transport;
        Options = options ?? new NetworkSyncOptions();
        if (double.IsNaN(Options.InterpolationDelaySeconds) || double.IsInfinity(Options.InterpolationDelaySeconds) || Options.InterpolationDelaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "InterpolationDelaySeconds must be finite non-negative.");
        }

        if (double.IsNaN(Options.MaxExtrapolationSeconds) || double.IsInfinity(Options.MaxExtrapolationSeconds) || Options.MaxExtrapolationSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxExtrapolationSeconds must be finite non-negative.");
        }

        RemoteEntities = new EntitySnapshotInterpolator(
            Options.MaxSnapshotsPerEntity,
            Options.MaxExtrapolationSeconds);
    }

    private readonly Dictionary<int, string> _channelTopics = new();
    private int _pollDepth;

    public string Id => DefaultCapabilityId;
    public int SchemaVersion => 1;
    public INetworkTransport Transport { get; }
    public NetworkSyncOptions Options { get; }
    public EntitySnapshotInterpolator RemoteEntities { get; }

    public NetworkConnectionState ConnectionState => Transport.State;
    public double RoundTripTimeSeconds => Transport.RoundTripTimeSeconds;
    public double LocalSimulationSeconds { get; private set; }
    public double EstimatedServerTimeSeconds => LocalSimulationSeconds + _serverClockOffsetSeconds;
    public double RenderServerTimeSeconds => Math.Max(0.0, EstimatedServerTimeSeconds - Options.InterpolationDelaySeconds);

    public void Setup(ModularRuntimeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        context.RegisterService(this);
        context.RegisterService(Transport);
        context.RegisterService(RemoteEntities);
    }

    public void Connect(string endpoint) => Transport.Connect(endpoint);

    public void Disconnect(string? reason = null)
    {
        Transport.Disconnect(reason);
        RemoteEntities.Clear();
        LocalSimulationSeconds = 0.0;
        _serverClockOffsetSeconds = 0.0;
    }

    public bool SendUnreliable(int channel, ReadOnlyMemory<byte> payload) =>
        Transport.Send(channel, NetworkDeliveryMode.UnreliableSequenced, payload);

    public bool SendReliable(int channel, ReadOnlyMemory<byte> payload) =>
        Transport.Send(channel, NetworkDeliveryMode.ReliableOrdered, payload);

    public void AlignServerClock(double authoritativeServerTimeSeconds)
    {
        if (double.IsNaN(authoritativeServerTimeSeconds) || double.IsInfinity(authoritativeServerTimeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(authoritativeServerTimeSeconds), "AuthoritativeServerTimeSeconds must be finite.");
        }

        _serverClockOffsetSeconds = authoritativeServerTimeSeconds - LocalSimulationSeconds;
    }

    public IDisposable RegisterChannelHandler(int channel, Action<NetworkPacket> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!_channelHandlers.TryGetValue(channel, out var bucket))
        {
            bucket = new ChannelBucket();
            _channelHandlers[channel] = bucket;
        }

        var token = _nextHandlerToken++;
        bucket.Entries.Add(new ChannelSubscription(token, handler));
        bucket.Dirty = true;
        return new ChannelHandlerToken(this, channel, token);
    }

    /// <summary>推进本地模拟时间、在主循环安全轮询收包并分发至通道处理器与运行时事件总线。</summary>
    public int PumpInbound(double deltaSeconds)
    {
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "DeltaSeconds must be finite non-negative.");
        }

        LocalSimulationSeconds += deltaSeconds;
        var buffer = _pollDepth == 0 ? _pollScratch : new List<NetworkPacket>(8);
        _pollDepth++;
        try
        {
            buffer.Clear();
            var received = Transport.Poll(buffer);
            if (received == 0)
            {
                return 0;
            }

            for (var i = 0; i < buffer.Count; i++)
            {
                var packet = buffer[i];
                if (_channelHandlers.TryGetValue(packet.Channel, out var bucket) && bucket.Entries.Count > 0)
                {
                    var snapshot = bucket.GetSnapshot();
                    foreach (var entry in snapshot)
                    {
                        entry.Handler(packet);
                    }
                }

                if (_context is not null)
                {
                    _context.Events.Publish(PacketReceivedEventTopic, packet);
                    if (!_channelTopics.TryGetValue(packet.Channel, out var channelTopic))
                    {
                        channelTopic = $"net.channel.{packet.Channel}";
                        _channelTopics[packet.Channel] = channelTopic;
                    }

                    _context.Events.Publish(channelTopic, packet);
                }
            }

            return received;
        }
        finally
        {
            _pollDepth--;
        }
    }

    public void Teardown(ModularRuntimeContext context)
    {
        _channelHandlers.Clear();
        _channelTopics.Clear();
        RemoteEntities.Clear();
        LocalSimulationSeconds = 0.0;
        _serverClockOffsetSeconds = 0.0;
        _context = null;
    }

    private void UnregisterHandler(int channel, long tokenId)
    {
        if (!_channelHandlers.TryGetValue(channel, out var bucket))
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
            _channelHandlers.Remove(channel);
        }
    }
}
