using System.Reflection;
using System.Text.Json.Serialization;
using Game.Core.Model;

namespace Game.Tests;

public sealed class StatCatalogTests
{
    [Fact]
    public void Parse_SupportsJsonCodeAndChineseName()
    {
        Assert.Equal(StatType.Bili, StatCatalog.Parse("bili"));
        Assert.Equal(StatType.Bili, StatCatalog.Parse("臂力"));
        Assert.Equal(StatType.Evasion, StatCatalog.Parse("evasion"));
        Assert.Equal(StatType.Evasion, StatCatalog.Parse("闪避率"));
        Assert.Equal(StatType.MaxHp, StatCatalog.Parse("max_hp"));
        Assert.Equal(StatType.MaxHp, StatCatalog.Parse("气血上限"));
    }

    [Fact]
    public void Metadata_ExposesStableCodeNameAndTenDimensionLists()
    {
        Assert.Equal("bili", StatCatalog.GetCode(StatType.Bili));
        Assert.Equal("力道", StatCatalog.GetDisplayNameCn(StatType.Bili));
        Assert.Equal(StatType.Bili, StatCatalog.Parse("臂力"));
        Assert.Equal("evasion", StatCatalog.GetCode(StatType.Evasion));
        Assert.Equal("闪避率", StatCatalog.GetDisplayNameCn(StatType.Evasion));
        Assert.Equal(
            [
                StatType.Quanzhang,
                StatType.Jianfa,
                StatType.Daofa,
                StatType.Qimen,
                StatType.Bili,
                StatType.Shenfa,
                StatType.Wuxing,
                StatType.Fuyuan,
                StatType.Gengu,
                StatType.Dingli,
            ],
            StatCatalog.TenDimensionStats);
        Assert.Equal(
            [
                StatType.MaxHp,
                StatType.MaxMp,
                StatType.Quanzhang,
                StatType.Jianfa,
                StatType.Daofa,
                StatType.Qimen,
                StatType.Bili,
                StatType.Shenfa,
                StatType.Wuxing,
                StatType.Fuyuan,
                StatType.Gengu,
                StatType.Dingli,
            ],
            StatCatalog.MinusMaxPointsStats);
    }

    [Fact]
    public void GetCode_CoversEveryStatTypeEnumAndMatchesJsonEnumMemberMetadata()
    {
        foreach (var stat in Enum.GetValues<StatType>())
        {
            var code = StatCatalog.GetCode(stat);
            Assert.False(string.IsNullOrWhiteSpace(code));

            var member = typeof(StatType).GetMember(stat.ToString()).Single();
            var attr = member.GetCustomAttribute<JsonStringEnumMemberNameAttribute>();
            Assert.NotNull(attr);
            Assert.Equal(attr!.Name, code);
            Assert.Equal(stat, StatCatalog.Parse(code));
        }
    }
}
