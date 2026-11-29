using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Tests.Factors;

public class FactorTests
{
    private static readonly FactorDefinition Speed = FactorCatalog.LoadDefault().Get(1);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void 星が1から3なら生成できる(int stars)
    {
        Assert.Equal(stars, new Factor(Speed, stars).Stars);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void 星が範囲外なら例外になる(int stars)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Factor(Speed, stars));
    }
}
