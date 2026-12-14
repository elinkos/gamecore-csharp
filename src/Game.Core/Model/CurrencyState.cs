using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class CurrencyState
{
    public int Silver { get; private set; }

    public int Gold { get; private set; }

    public static CurrencyState Restore(CurrencyRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Silver);
        ArgumentOutOfRangeException.ThrowIfNegative(record.Gold);

        return new CurrencyState
        {
            Silver = record.Silver,
            Gold = record.Gold,
        };
    }

    public void ChangeSilver(int delta)
    {
        if (delta >= 0)
        {
            AddSilver(delta);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(delta, int.MinValue);

        SpendSilver(-delta);
    }

    public void ChangeGold(int delta)
    {
        if (delta >= 0)
        {
            AddGold(delta);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(delta, int.MinValue);

        SpendGold(-delta);
    }

    public void AddSilver(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        // 离线核心没有服务端校验，货币不会从外部被追回；溢出时饱和到类型上限比运行期抛
        // OverflowException 安全（后者会让一次正常发奖把整局存档/进程打崩）。负数入参照旧拒绝。
        Silver = (int)Math.Min((long)Silver + amount, int.MaxValue);
    }

    public void AddGold(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        // 同 AddSilver：离线核心无服务端校验，饱和比崩溃安全。
        Gold = (int)Math.Min((long)Gold + amount, int.MaxValue);
    }

    public void SpendSilver(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (!CanSpendSilver(amount))
        {
            throw new InvalidOperationException("Not enough silver.");
        }

        Silver -= amount;
    }

    public void SpendGold(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (!CanSpendGold(amount))
        {
            throw new InvalidOperationException("Not enough gold.");
        }

        Gold -= amount;
    }

    public bool CanSpendSilver(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        return Silver >= amount;
    }

    public bool CanSpendGold(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        return Gold >= amount;
    }

    public CurrencyRecord ToRecord() => new(Silver, Gold);
}
