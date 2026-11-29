using UmaFactorPlanner.Core.Models;

namespace UmaFactorPlanner.Tests;

public class FactorTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void 星が1から3なら生成できる(int stars)
    {
        Assert.Equal(stars, new Factor(FactorKind.Blue, "スピード", stars).Stars);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void 星が範囲外なら例外になる(int stars)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Factor(FactorKind.Blue, "スピード", stars));
    }
}