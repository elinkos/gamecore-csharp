using System.Text.Json;
using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Persistence;
using Game.Tests.Persistence;

using Game.Foundation.Serialization;
using Game.Foundation.Hosting.Persistence;

namespace Game.Tests.QaReview;

/// <summary>
/// QA 评审表第 25 行（专项测试/安全性测试 · 客户端作弊 · 内存修改）在核心中的对应面。
/// 原名：原测试目标「内存修改」；原前置「已知本地金币数值」；原步骤「用修改器修改本地金币后购买道具/下线存盘」；
/// 原预期「服务端校验拦截，数据回滚；异常行为被记录并触发风控；修改不生效」。
/// 引擎无关核心没有服务端，手游的"改内存"在本核心的真实形态是"直接改写本地存档文件"。
/// 本组验证本地持久化层能发现什么、不能发现什么，不臆造风控能力。
/// </summary>
public sealed class QaReviewRow25_SaveTamperingTests : IDisposable
{
    private readonly string _root = PersistenceTestSupport.CreateTempRoot();

    private string SlotPath => Path.Combine(_root, "saves", "save-slot-1.json");

    private LocalSaveStore CreateStore() =>
        new(new FileSystemUserDirectory(_root), PersistenceTestSupport.CreateTypicalSave, NullDiagnosticLogger.Instance);

    private void WriteSave(SaveGame save)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SlotPath)!);
        var envelope = new LocalSaveEnvelope(
            LocalSaveEnvelope.CurrentVersion,
            save,
            new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        File.WriteAllText(SlotPath, JsonSerializer.Serialize(envelope, GameJson.Default));
    }

    /// <summary>
    /// 原用例第 25 行 / 原测试目标：内存修改 / 核心对应面：本地存档 Currency.Silver 被改写成正数极大值。
    /// 结论：本地存档没有完整性校验（无签名/HMAC），正数篡改（如 999,999,999）会被原样加载，
    /// 存档层与摘要都认为"可加载"。服务端回滚/风控不在核心内。这是离线核心的既定缺口，非本组修复目标。
    /// </summary>
    [Fact]
    public void QaReviewRow25_SaveTampering_InflatedSilver_IsLoadedUnchanged_NoIntegrityCheck()
    {
        var original = PersistenceTestSupport.CreateTypicalSave();
        Assert.Equal(120, original.Currency.Silver);
        WriteSave(original with { Currency = original.Currency with { Silver = 999_999_999 } });

        var store = CreateStore();

        Assert.True(store.TryLoad(1, out var envelope, out var failureReason), failureReason.ToString());
        Assert.Equal(LocalSaveReadFailureReason.None, failureReason);
        Assert.Equal(999_999_999, envelope!.SaveGame.Currency.Silver);
        Assert.True(store.GetSlotSummary(1).CanLoad);
    }

    /// <summary>
    /// 原用例第 25 行 / 原测试目标：内存修改 / 核心对应面：本地存档写入负数银两。
    /// 正确行为：负数银两不是"可加载"的存档。存储层必须在加载边界判为 <c>InvalidFormat</c>
    /// （而不是先放行、等到恢复层才抛裸 <see cref="ArgumentOutOfRangeException"/>），
    /// <c>CanLoad</c> 必须为 false；即便有人绕过存储层直接把越界存档塞给
    /// <see cref="SaveGameService.LoadSave"/>，也必须抛带错误列表的
    /// <see cref="SaveGameValidationException"/> 而不是裸 <see cref="ArgumentOutOfRangeException"/>。
    /// </summary>
    [Fact]
    public void QaReviewRow25_SaveTampering_NegativeSilver_IsRejectedAsInvalidFormat()
    {
        var original = PersistenceTestSupport.CreateTypicalSave();
        WriteSave(original with { Currency = original.Currency with { Silver = -1 } });

        var store = CreateStore();

        Assert.False(store.TryLoad(1, out var envelope, out var failureReason));
        Assert.Null(envelope);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, failureReason);

        var summary = store.GetSlotSummary(1);
        Assert.False(summary.CanLoad);
        Assert.Equal(LocalSaveReadFailureReason.InvalidFormat, summary.FailureReason);

        // 第二道防线：绕过存储层直接塞入同一份越界存档。
        var session = PersistenceTestSupport.CreateSession(0, 1);
        var bypassed = original with { Currency = original.Currency with { Silver = -1 } };
        var exception = Assert.Throws<SaveGameValidationException>(() => session.SaveGameService.LoadSave(bypassed));
        Assert.Contains(exception.Errors, error => error.Contains("Currency.Silver", StringComparison.Ordinal));
    }

    /// <summary>
    /// 原用例第 25 行 / 原测试目标：内存修改 / 核心对应面：本地存档写入 int.MaxValue 银两。
    /// 正确行为：货币字段上限取 int 类型上限（离线核心无服务端，<c>int.MaxValue</c> 是合法值），
    /// 因此该存档可加载；下一次正常获得银两时加法**饱和**到上限、不再抛 <see cref="OverflowException"/>。
    /// 依据：离线核心无服务端校验，饱和比崩溃安全。
    /// </summary>
    [Fact]
    public void QaReviewRow25_SaveTampering_MaxIntSilver_LoadsAndNextGainSaturates()
    {
        var original = PersistenceTestSupport.CreateTypicalSave();
        WriteSave(original with { Currency = original.Currency with { Silver = int.MaxValue } });

        var store = CreateStore();
        Assert.True(store.TryLoad(1, out var envelope, out _));

        var session = PersistenceTestSupport.CreateSession(0, 1);
        session.SaveGameService.LoadSave(envelope!.SaveGame);

        Assert.Equal(int.MaxValue, session.State.Currency.Silver);
        session.State.Currency.AddSilver(1);
        Assert.Equal(int.MaxValue, session.State.Currency.Silver);
        session.State.Currency.AddGold(1);
        Assert.Equal(1, session.State.Currency.Gold);
    }

    public void Dispose() => PersistenceTestSupport.DeleteTempRoot(_root);
}
