using Game.Core.Model;
using Game.Core.Persistence;
using Xunit;

namespace Game.Tests.Persistence;

/// <summary>
/// 存档语义校验（SaveGameValidation）单元测试：纯函数、无 IO。
/// 覆盖恢复层会拒绝的字段（货币/回合/时钟/日期 Kind/枚举），并确认合法典型存档通过。
/// </summary>
public sealed class SaveGameValidationTests
{
    private static readonly SaveGame TypedSave = PersistenceTestSupport.CreateTypicalSave();

    [Fact]
    public void TypicalSave_IsValid()
    {
        Assert.True(SaveGameValidation.TryValidate(TypedSave, out var errors), string.Join("; ", errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void NegativeCurrency_IsRejected()
    {
        var invalid = TypedSave with { Currency = TypedSave.Currency with { Silver = -1 } };

        Assert.False(SaveGameValidation.TryValidate(invalid, out var errors));
        Assert.Contains(errors, error => error.Contains("Currency.Silver", StringComparison.Ordinal));
    }

    [Fact]
    public void ZeroRound_IsRejected()
    {
        var invalid = TypedSave with { Adventure = TypedSave.Adventure with { Round = 0 } };

        Assert.False(SaveGameValidation.TryValidate(invalid, out var errors));
        Assert.Contains(errors, error => error.Contains("Adventure.Round", StringComparison.Ordinal));
    }

    [Fact]
    public void ClockOutOfRange_IsRejected()
    {
        var invalid = TypedSave with { Clock = TypedSave.Clock with { Month = 13 } };

        Assert.False(SaveGameValidation.TryValidate(invalid, out var errors));
        Assert.Contains(errors, error => error.Contains("Clock.Month", StringComparison.Ordinal));
    }

    [Fact]
    public void UndefinedAdventureEnum_IsRejected()
    {
        var invalid = TypedSave with { Adventure = TypedSave.Adventure with { Difficulty = (GameDifficulty)999 } };

        Assert.False(SaveGameValidation.TryValidate(invalid, out var errors));
        Assert.Contains(errors, error => error.Contains("Adventure.Difficulty", StringComparison.Ordinal));
    }

    [Fact]
    public void LocalTimestampKind_IsRejected()
    {
        var features = TypedSave.RunFeatureStates!;
        var invalid = TypedSave with
        {
            RunFeatureStates = features with
            {
                Activities = features.Activities with
                {
                    LastDailyReset = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Local),
                },
            },
        };

        Assert.False(SaveGameValidation.TryValidate(invalid, out var errors));
        Assert.Contains(errors, error => error.Contains("Activities.LastDailyReset", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("Local", StringComparison.Ordinal));
    }

    [Fact]
    public void EnsureValid_ThrowsStructuredExceptionWithErrors()
    {
        var invalid = TypedSave with { Currency = TypedSave.Currency with { Gold = -5 } };

        var exception = Assert.Throws<SaveGameValidationException>(() => SaveGameValidation.EnsureValid(invalid));

        Assert.Contains(exception.Errors, error => error.Contains("Currency.Gold", StringComparison.Ordinal));
        Assert.Contains("Currency.Gold", exception.Message, StringComparison.Ordinal);
    }
}
