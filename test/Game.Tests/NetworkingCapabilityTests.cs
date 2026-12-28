using System.Buffers.Binary;
using Game.Foundation.Abstractions;
using Game.Foundation.Engine;
using Game.Foundation.Networking;
using Game.Foundation.Runtime;
using Game.Foundation.Simulation;
using Game.Foundation.StatusEffects;
using Xunit;

namespace Game.Tests;

public sealed class NetworkingCapabilityTests
{
    private sealed class ManualClock(DateTimeOffset startUtc) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = startUtc;
        public void AdvanceSeconds(double seconds) => UtcNow += TimeSpan.FromSeconds(seconds);
    }

    private readonly record struct MoveInput(float Dx, float Dz);

    [Fact]
    public void NetworkSyncCapability_PumpsLoopbackTransport_AndDrivesStatusEffectWithoutSaveBloat()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 15, 19, 40, 0, TimeSpan.Zero));
        var random = new DeterministicRandomService(42);
        var (clientTransport, serverTransport) = LoopbackNetworkTransport.CreatePair(
            clock,
            random,
            clientToServer: new LoopbackNetworkOptions(OneWayLatencySeconds: 0.05, UnreliableDropRate: 0.0),
            serverToClient: new LoopbackNetworkOptions(OneWayLatencySeconds: 0.05, UnreliableDropRate: 0.0));

        var effects = new[]
        {
            new StatusEffectDefinition(
                "battle_fury",
                ["buff"],
                StatusEffectStackPolicy.Stack,
                MaxStacks: 3,
                Modifiers: [new StatModifierSpec("attack", StatModifierOperation.Flat, 20)]),
        };

        using var runtime = new ModularRuntimeBuilder("mmo-arpg-client")
            .WithClock(clock)
            .AddCapability(new FixedStepSimulationCapability(new FixedStepOptions(1.0 / 20.0, 4)))
            .AddCapability(new StatusEffectsCapability(effects))
            .AddCapability(new NetworkSyncCapability(clientTransport, new NetworkSyncOptions(InterpolationDelaySeconds: 0.10)))
            .Build();

        var net = runtime.GetService<NetworkSyncCapability>();
        var fx = runtime.GetService<StatusEffectContainer>();

        net.Connect("zone-01.example.invalid:7777");
        Assert.Equal(NetworkConnectionState.Connected, net.ConnectionState);
        Assert.Equal(0.10, net.RoundTripTimeSeconds, precision: 6);

        // 订阅可靠通道 2（服务端战斗事件），收到即施加权威 Buff
        var receivedPackets = 0;
        using var sub = runtime.Context.Events.Subscribe<NetworkPacket>("net.channel.2", pkt =>
        {
            receivedPackets++;
            if (pkt.Payload.Span[0] == 99)
            {
                fx.Apply("battle_fury", durationTicks: 10);
            }
        });

        // 服务端发出一条权威 Buff 下行消息
        Assert.True(serverTransport.Send(2, NetworkDeliveryMode.ReliableOrdered, new byte[] { 99 }));

        // 时间未到 50ms 单程延迟时，客户端轮询不到
        Assert.Equal(0, net.PumpInbound(0.02));
        Assert.Equal(0, receivedPackets);

        // 推进时钟跨过 50ms 单程延迟，客户端精确收包并更新本地状态容器
        clock.AdvanceSeconds(0.06);
        Assert.Equal(1, net.PumpInbound(0.05));
        Assert.Equal(1, receivedPackets);
        Assert.Equal(120, fx.EvaluateStat(100, "attack"), precision: 6);

        // 离线存盘快照不包含瞬态联网缓冲污染
        var json = runtime.SaveToJson();
        Assert.DoesNotContain(NetworkSyncCapability.DefaultCapabilityId, json, StringComparison.Ordinal);
    }

    [Fact]
    public void LoopbackTransport_DropsOnlyUnreliableUnderLoss_AndPreservesReliableDelivery()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 15, 19, 45, 0, TimeSpan.Zero));
        var random = new DeterministicRandomService(123);
        var (client, server) = LoopbackNetworkTransport.CreatePair(
            clock,
            random,
            clientToServer: new LoopbackNetworkOptions(OneWayLatencySeconds: 0.0, UnreliableDropRate: 0.5));
        client.Connect("match.invalid:9000");

        for (var i = 0; i < 40; i++)
        {
            var buf = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(buf, i);
            client.Send(1, NetworkDeliveryMode.UnreliableSequenced, buf);
            client.Send(2, NetworkDeliveryMode.ReliableOrdered, buf);
        }

        var inbox = new List<NetworkPacket>();
        server.Poll(inbox);

        var unreliableCount = inbox.Count(static p => p.Channel == 1);
        var reliableValues = inbox
            .Where(static p => p.Channel == 2)
            .Select(static p => BinaryPrimitives.ReadInt32LittleEndian(p.Payload.Span))
            .ToArray();

        Assert.InRange(unreliableCount, 5, 35);
        Assert.Equal(Enumerable.Range(0, 40).ToArray(), reliableValues);
    }

    [Fact]
    public void InputPredictionBuffer_ReplaysUnackedInputs_AndDistinguishesSmoothBlendVsHardSnap()
    {
        var buffer = new InputPredictionBuffer<MoveInput>(maxCapacity: 8);
        for (var i = 1; i <= 4; i++)
        {
            var frame = buffer.Enqueue(i * 0.05, new MoveInput(1.0f, 0.0f));
            Assert.Equal((uint)i, frame.Sequence);
        }

        static NetVec3 Step(NetVec3 pos, PredictedInputFrame<MoveInput> frame) =>
            new(pos.X + frame.Input.Dx, pos.Y, pos.Z + frame.Input.Dz);

        // 本地预测位置在 4 帧后为 (4, 0, 0)；服务端确认到 seq=2 的权威位置为 (1.6, 0, 0)（例如碰撞修正）
        // 重演 seq=3,4 得纠正目标 (3.6, 0, 0)，偏差 0.4 <= 1.0 -> 平滑插值混合（blend=0.5）
        var smooth = buffer.ReconcileVector3(
            authoritativePosition: new NetVec3(1.6f, 0f, 0f),
            ackSequence: 2,
            stepInput: Step,
            currentPredictedPosition: new NetVec3(4.0f, 0f, 0f),
            snapThreshold: 1.0f,
            smoothBlend: 0.5f);

        Assert.False(smooth.Snapped);
        Assert.Equal(2, smooth.ReplayedInputs);
        Assert.Equal(3.8f, smooth.Position.X, precision: 5);
        Assert.Equal(0.4f, smooth.ErrorDistance, precision: 5);

        // 若服务端确认纠偏偏差超过阈值（例如被传送或大硬直退回），则直接硬吸附 Snapped=true
        var hardSnap = buffer.ReconcileVector3(
            authoritativePosition: new NetVec3(0.0f, 0f, 0f),
            ackSequence: 2,
            stepInput: Step,
            currentPredictedPosition: new NetVec3(10.0f, 0f, 0f),
            snapThreshold: 1.5f,
            smoothBlend: 0.25f);

        Assert.True(hardSnap.Snapped);
        Assert.Equal(2.0f, hardSnap.Position.X, precision: 5);
    }

    [Fact]
    public void EntitySnapshotInterpolator_HandlesOutOfOrderWraparoundYawBoundedExtrapAndPrune()
    {
        var interp = new EntitySnapshotInterpolator(maxSnapshotsPerEntity: 4, maxExtrapolationSeconds: 0.15);

        // 故意乱序写入实体 101 快照，且朝向跨越 ±π 边界（3.0 -> -3.0 rad，最短角路径应经过 π）
        interp.Ingest(new RemoteEntitySnapshot(101, 0.30, new NetVec3(30f, 0f, 0f), -3.0f, StateFlags: 2, CurrentHp: 80, MaxHp: 100));
        interp.Ingest(new RemoteEntitySnapshot(101, 0.10, new NetVec3(10f, 0f, 0f), 3.0f, StateFlags: 1, CurrentHp: 100, MaxHp: 100));
        interp.Ingest(new RemoteEntitySnapshot(101, 0.20, new NetVec3(20f, 0f, 0f), MathF.PI, StateFlags: 1, CurrentHp: 90, MaxHp: 100));

        // 采样 t=0.15（0.10 与 0.20 之间）
        Assert.True(interp.TrySample(101, 0.15, out var mid));
        Assert.False(mid.Extrapolated);
        Assert.Equal(15f, mid.Position.X, precision: 4);
        Assert.True(mid.YawRadians > 3.0f);

        // 采样 t=0.25（在 3.0 与 -3.0 最短路径跨越 π 中间，应接近 ±π，而不是反向绕 0 度！）
        Assert.True(interp.TrySample(101, 0.25, out var wrapMid));
        Assert.True(MathF.Abs(wrapMid.YawRadians) > 3.0f);

        // 外推截断：t=1.00 远超最后快照 0.30，速度 (30-20)/0.1 = 100，最大外推 0.15s -> 30 + 15 = 45
        Assert.True(interp.TrySample(101, 1.00, out var extrap));
        Assert.True(extrap.Extrapolated);
        Assert.Equal(45f, extrap.Position.X, precision: 4);

        // AOI 超时实体清理
        interp.Ingest(new RemoteEntitySnapshot(202, 5.00, new NetVec3(1f, 0f, 0f), 0f));
        Assert.Equal(2, interp.TrackedEntityCount);
        Assert.Equal(1, interp.PruneStale(currentServerTimeSeconds: 5.10, maxSilentSeconds: 1.0));
        Assert.Equal(1, interp.TrackedEntityCount);
        Assert.False(interp.TrySample(101, 0.20, out _));
        Assert.True(interp.TrySample(202, 5.00, out _));
    }
}
