using Game.Foundation.Abstractions;
using Game.Foundation.Engine;

namespace Game.Foundation.Networking;

public enum NetworkConnectionState
{
    Disconnected = 0,
    Connecting = 1,
    Connected = 2,
    Disconnecting = 3,
}

public enum NetworkDeliveryMode
{
    UnreliableSequenced = 0,
    ReliableOrdered = 1,
}

/// <summary>引擎无关的网络消息帧，由宿主传输端口填充并在主循环轮询消费。</summary>
public readonly record struct NetworkPacket(
    int Channel,
    NetworkDeliveryMode Delivery,
    ReadOnlyMemory<byte> Payload);

/// <summary>
/// 引擎与传输协议无关的实时网络端口：
/// 宿主可接入 Godot Multiplayer / ENet / LiteNetLib / KCP / WebSocket 或内存回环桩；
/// 核心逻辑自身不直接引用任何 Socket 或网络 SDK。
/// </summary>
public interface INetworkTransport
{
    NetworkConnectionState State { get; }
    string? Endpoint { get; }
    double RoundTripTimeSeconds { get; }

    void Connect(string endpoint);
    void Disconnect(string? reason = null);
    bool Send(int channel, NetworkDeliveryMode delivery, ReadOnlyMemory<byte> payload);
    int Poll(IList<NetworkPacket> inboundBuffer);
}

public sealed record LoopbackNetworkOptions(
    double OneWayLatencySeconds = 0.0,
    double UnreliableDropRate = 0.0);

/// <summary>
/// 确定性内存回环传输桩：通过注入的 <see cref="IClock"/> 与 <see cref="IRandomService"/>
/// 模拟单程延迟与不可靠通道丢包，用于在无真实服务端情况下自动化验证预测回滚与插值。
/// </summary>
public sealed class LoopbackNetworkTransport : INetworkTransport
{
    private readonly IClock _clock;
    private readonly IRandomService _random;
    private readonly double _oneWayLatencySeconds;
    private readonly double _dropRate;
    private readonly Queue<ScheduledPacket> _inbox = new();
    private LoopbackNetworkTransport? _peer;

    private readonly record struct ScheduledPacket(DateTimeOffset DeliverAtUtc, NetworkPacket Packet);

    public LoopbackNetworkTransport(
        IClock? clock = null,
        IRandomService? random = null,
        LoopbackNetworkOptions? options = null)
    {
        _clock = clock ?? SystemClock.Instance;
        _random = random ?? SystemRandomService.Instance;
        var opts = options ?? new LoopbackNetworkOptions();
        if (double.IsNaN(opts.OneWayLatencySeconds) || double.IsInfinity(opts.OneWayLatencySeconds) ||
            opts.OneWayLatencySeconds < 0 || opts.OneWayLatencySeconds > 1_000_000.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "OneWayLatencySeconds must be finite in [0, 1000000].");
        }

        if (double.IsNaN(opts.UnreliableDropRate) || double.IsInfinity(opts.UnreliableDropRate) ||
            opts.UnreliableDropRate < 0.0 || opts.UnreliableDropRate >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "UnreliableDropRate must be in [0.0, 1.0).");
        }

        _oneWayLatencySeconds = opts.OneWayLatencySeconds;
        _dropRate = opts.UnreliableDropRate;
    }

    public static (LoopbackNetworkTransport Client, LoopbackNetworkTransport Server) CreatePair(
        IClock? clock = null,
        IRandomService? random = null,
        LoopbackNetworkOptions? clientToServer = null,
        LoopbackNetworkOptions? serverToClient = null)
    {
        var sharedClock = clock ?? SystemClock.Instance;
        var sharedRandom = random ?? SystemRandomService.Instance;
        var client = new LoopbackNetworkTransport(sharedClock, sharedRandom, clientToServer);
        var server = new LoopbackNetworkTransport(sharedClock, sharedRandom, serverToClient);
        client.LinkTo(server);
        return (client, server);
    }

    public NetworkConnectionState State { get; private set; } = NetworkConnectionState.Disconnected;
    public string? Endpoint { get; private set; }
    public double RoundTripTimeSeconds => (_oneWayLatencySeconds + (_peer?._oneWayLatencySeconds ?? _oneWayLatencySeconds));

    public void LinkTo(LoopbackNetworkTransport peer)
    {
        ArgumentNullException.ThrowIfNull(peer);
        if (ReferenceEquals(this, peer))
        {
            throw new ArgumentException("Cannot link loopback transport to itself.", nameof(peer));
        }

        if (_peer is not null && !ReferenceEquals(_peer, peer) && ReferenceEquals(_peer._peer, this))
        {
            _peer._peer = null;
        }

        if (peer._peer is not null && !ReferenceEquals(peer._peer, this) && ReferenceEquals(peer._peer._peer, peer))
        {
            peer._peer._peer = null;
        }

        _peer = peer;
        peer._peer = this;
    }

    public void Connect(string endpoint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);
        _inbox.Clear();
        Endpoint = endpoint.Trim();
        State = NetworkConnectionState.Connected;
        if (_peer is not null && _peer.State == NetworkConnectionState.Disconnected)
        {
            _peer._inbox.Clear();
            _peer.Endpoint = Endpoint;
            _peer.State = NetworkConnectionState.Connected;
        }
    }

    public void Disconnect(string? reason = null)
    {
        State = NetworkConnectionState.Disconnected;
        Endpoint = null;
        _inbox.Clear();
        if (_peer is not null && _peer.State == NetworkConnectionState.Connected)
        {
            _peer.State = NetworkConnectionState.Disconnected;
            _peer.Endpoint = null;
            _peer._inbox.Clear();
        }
    }

    public bool Send(int channel, NetworkDeliveryMode delivery, ReadOnlyMemory<byte> payload)
    {
        if (State != NetworkConnectionState.Connected || _peer is null || _peer.State != NetworkConnectionState.Connected)
        {
            return false;
        }

        if (delivery == NetworkDeliveryMode.UnreliableSequenced && _dropRate > 0.0)
        {
            var roll = _random.Next(0, 1_000_000) / 1_000_000.0;
            if (roll < _dropRate)
            {
                return true;
            }
        }

        // 复制载荷快照，防止调用方复用缓冲导致数据竞争
        var copy = payload.ToArray();
        var deliverAt = _clock.UtcNow + TimeSpan.FromSeconds(_oneWayLatencySeconds);
        _peer._inbox.Enqueue(new ScheduledPacket(deliverAt, new NetworkPacket(channel, delivery, copy)));
        return true;
    }

    public int Poll(IList<NetworkPacket> inboundBuffer)
    {
        ArgumentNullException.ThrowIfNull(inboundBuffer);
        if (State != NetworkConnectionState.Connected || _inbox.Count == 0)
        {
            return 0;
        }

        var now = _clock.UtcNow;
        var delivered = 0;
        while (_inbox.Count > 0 && _inbox.Peek().DeliverAtUtc <= now)
        {
            inboundBuffer.Add(_inbox.Dequeue().Packet);
            delivered++;
        }

        return delivered;
    }
}
