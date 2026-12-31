using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Succession;

namespace UmaTrainingPlanner.Tests.Succession;

public class AffinityCalculatorTests
{
    private const int SpecialWeek = 1001;
    private const int GoldShip = 1007;
    private const int Vodka = 1008;
    private const int MejiroMcQueen = 1013;
    private const int TMOperaO = 1015;
    private const int NaritaBrian = 1016;
    private const int NiceNature = 1060;

    private static readonly AffinityCalculator Calculator = AffinityCalculator.LoadDefault();

    [Fact]
    public void 関係性グループの数と点()
    {
        Assert.Equal(2889, Calculator.Relations.Count);
        Assert.Equal(2889, Calculator.Relations.Select(r => r.Type).Distinct().Count());
        Assert.All(Calculator.Relations, r =>
        {
            Assert.Contains(r.Point, new[] { 1, 2, 7, 8 });
            Assert.Equal(r.CharacterIds.Count, r.CharacterIds.Distinct().Count());
        });
    }

    [Fact]
    public void 全ウマ娘が関係性グループに属する()
    {
        var members = Calculator.Relations.SelectMany(r => r.CharacterIds).ToHashSet();

        Assert.All(CardCatalog.LoadDefault().Characters, c => Assert.Contains(c.CharacterId, members));
    }

    [Theory]
    [InlineData(37, SpecialWeek, NaritaBrian)]
    [InlineData(37, SpecialWeek, NiceNature)]
    [InlineData(33, NaritaBrian, NiceNature)]
    [InlineData(26, SpecialWeek, NaritaBrian, TMOperaO)]
    [InlineData(27, SpecialWeek, NiceNature, GoldShip)]
    public void 二人と三人の相性(int expected, params int[] characterIds)
    {
        Assert.Equal(expected, Calculator.GetPoint(characterIds));
        Assert.Equal(expected, Calculator.GetPoint([.. characterIds.Reverse()]));
    }

    [Fact]
    public void 一人では計算できない()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Calculator.GetPoint(SpecialWeek));
    }

    [Fact]
    public void 成立した関係性グループを引ける()
    {
        // 同室のサイレンススズカ。
        Assert.Contains(Calculator.GetShared(SpecialWeek, 1002), r => r.Name == "同室" && r.Point == 2);
        Assert.DoesNotContain(Calculator.GetShared(SpecialWeek, NaritaBrian), r => r.Name == "同室");
    }

    [Fact]
    public void 六人の相性を合計する()
    {
        var result = Calculator.Calculate(
            SpecialWeek, new(NaritaBrian, TMOperaO, Vodka), new(NiceNature, GoldShip, MejiroMcQueen));

        Assert.Equal(new ParentAffinity(37, 26, 25), result.Parent1);
        Assert.Equal(new ParentAffinity(37, 27, 27), result.Parent2);
        Assert.Equal(33, result.BetweenParents);
        Assert.Equal(212, result.Total);
    }

    [Fact]
    public void 決めていない枠は0点()
    {
        var result = Calculator.Calculate(SpecialWeek, new(NaritaBrian, null, TMOperaO), new(null, GoldShip, MejiroMcQueen));

        Assert.Equal(new ParentAffinity(37, 0, 26), result.Parent1);
        Assert.Equal(63, result.Total);
    }

    [Fact]
    public void 同じウマ娘が重なる組は0点()
    {
        var result = Calculator.Calculate(
            SpecialWeek, new(NaritaBrian, SpecialWeek, NaritaBrian), new(NaritaBrian, TMOperaO, TMOperaO));

        Assert.Equal(new ParentAffinity(37, 0, 0), result.Parent1);
        Assert.Equal(new ParentAffinity(37, 26, 26), result.Parent2);
        Assert.Equal(0, result.BetweenParents);
    }
}
