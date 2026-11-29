using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Tests.Succession;

public class InheritanceCalculatorTests
{
    private const int SpecialWeek = 100101;

    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();

    private static readonly InheritanceParameters Parameters = InheritanceParameters.LoadDefault();

    private static readonly InheritanceCalculator Calculator =
        new(CardCatalog.LoadDefault(), AffinityCalculator.LoadDefault(), Parameters);

    /// <summary>ナリタブライアンとナイスネイチャを親にした、スペシャルウィークの設計図。</summary>
    private static PedigreeNode Tree(
        string[]? parent1 = null, string[]? grandparent11 = null, string[]? grandparent12 = null,
        string[]? parent2 = null, string[]? grandparent21 = null, string[]? grandparent22 = null) => new()
        {
            CharacterCardId = SpecialWeek,
            Parent1 = Node(101601, parent1) with
            {
                Parent1 = Node(101501, grandparent11),
                Parent2 = Node(100801, grandparent12),
            },
            Parent2 = Node(106001, parent2) with
            {
                Parent1 = Node(100701, grandparent21),
                Parent2 = Node(101301, grandparent22),
            },
        };

    /// <summary>因子は「名前 星」で書く。</summary>
    private static PedigreeNode Node(int? cardId, params string[]? factors) => new()
    {
        CharacterCardId = cardId,
        Factors = [.. (factors ?? []).Select(f => new Factor(Factors.FindByName(f[..^2])!, f[^1] - '0'))],
    };

    [Fact]
    public void 継承元ごとの相性()
    {
        var affinity = Calculator.Calculate(Tree()).Affinity;

        Assert.Equal(212, affinity.Total);
        Assert.Equal(
            [121, 26, 25, 124, 27, 27],
            Enum.GetValues<LegacySlot>().Select(affinity.GetIndividual));
    }

    [Fact]
    public void 開始時の基礎能力は青因子の合計()
    {
        var result = Calculator.Calculate(Tree(["スピード 3"], ["スピード 1"], ["根性 2"], ["スピード 2"]));

        Assert.Equal(21 + 5 + 12, result.StartStats[StatKind.Speed]);
        Assert.Equal(16 + 4 + 9, result.StartStatLimits[StatKind.Speed]);
        Assert.Equal(12, result.StartStats[StatKind.Guts]);
        Assert.Equal(0, result.StartStats[StatKind.Wisdom]);
    }

    [Theory]
    [InlineData(1, Aptitude.F)]
    [InlineData(3, Aptitude.F)]
    [InlineData(4, Aptitude.E)]
    [InlineData(7, Aptitude.D)]
    [InlineData(10, Aptitude.C)]
    [InlineData(18, Aptitude.C)]
    public void 開始時の適性は赤因子の星の合計で上がる(int stars, Aptitude expected)
    {
        string[][] factors = [.. Enumerable.Range(0, 6)
            .Select(i => Math.Clamp(stars - i * 3, 0, 3))
            .Select(s => s == 0 ? [] : new[] { $"ダート {s}" })];
        var result = Calculator.Calculate(Tree(factors[0], factors[1], factors[2], factors[3], factors[4], factors[5]));

        var dirt = Assert.Single(result.StartAptitudes, a => a.Kind == AptitudeKind.Dirt);
        Assert.Equal((Aptitude.G, stars, expected), (dirt.Base, dirt.Stars, dirt.Result));
    }

    [Fact]
    public void 開始時の適性はAまで()
    {
        var result = Calculator.Calculate(Tree(["マイル 3"], ["マイル 3"], ["マイル 3"], ["マイル 3"], ["芝 3"]));

        Assert.Equal(Aptitude.A, Assert.Single(result.StartAptitudes, a => a.Kind == AptitudeKind.Mile).Result);
        Assert.Equal(Aptitude.A, Assert.Single(result.StartAptitudes, a => a.Kind == AptitudeKind.Turf).Result);
    }

    [Fact]
    public void 開始時の継承固有は親だけ()
    {
        var result = Calculator.Calculate(Tree([Factors.GetGreen(101601).Name + " 2"], [Factors.GetGreen(101501).Name + " 3"]));

        Assert.Equal([Factors.GetGreen(101601).SkillId!.Value], result.StartSkillIds);
        Assert.Equal(2, result.Activations.Count);
    }

    [Fact]
    public void 発動率は相性で上がる()
    {
        // 親 1 は相性 121、祖父母は 26。
        var result = Calculator.Calculate(Tree(["右回り○ 3"], ["右回り○ 1"]));

        var activation = Assert.Single(result.Activations);
        Assert.Equal([0.09 * 2.21, 0.03 * 1.26], activation.Sources.Select(s => s.Rate), (a, b) => Math.Abs(a - b) < 1e-9);

        var miss = (1 - 0.09 * 2.21) * (1 - 0.03 * 1.26);
        Assert.Equal(1 - miss, activation.EventRate, 9);
        Assert.Equal(1 - miss * miss, activation.CareerRate, 9);
        Assert.Equal(2 * (0.09 * 2.21 + 0.03 * 1.26), activation.ExpectedCount, 9);
    }

    [Fact]
    public void 発動率は100パーセントまで()
    {
        Assert.Equal(1, Parameters.GetRate(FactorCategory.Blue, 3, 50));
        Assert.Equal(0.45, Parameters.GetRate(FactorCategory.Green, 3, 200), 9);
        Assert.Equal(0.06, Parameters.GetRate(FactorCategory.Race, 3, 100), 9);
    }

    [Fact]
    public void 全種類に発動率がある()
    {
        Assert.All(Enum.GetValues<FactorCategory>(), c => Assert.Equal(3, Parameters.Rates[c].Length));
    }

    [Fact]
    public void 赤因子は1回の継承で3つまで()
    {
        var limited = new InheritanceCalculator(
            CardCatalog.LoadDefault(),
            AffinityCalculator.LoadDefault(),
            Parameters with { Rates = new Dictionary<FactorCategory, double[]> { [FactorCategory.Red] = [1, 1, 1] } });
        var result = limited.Calculate(
            Tree(["芝 1"], ["芝 1"], ["ダート 1"], ["ダート 1"], ["ダート 1"], ["ダート 1"]));

        // 6 つがすべて発動し、そのうち 3 つが均等に選ばれる。
        var turf = Assert.Single(result.Activations, a => a.Factor.Name == "芝");
        var dirt = Assert.Single(result.Activations, a => a.Factor.Name == "ダート");
        Assert.Equal(1 - 4 / 20.0, turf.EventRate, 9);
        Assert.Equal(2 * 3 * 2 / 6.0, turf.ExpectedCount, 9);
        Assert.Equal(2 * 3 * 4 / 6.0, dirt.ExpectedCount, 9);
    }

    [Theory]
    [InlineData(5, GeneOutlook.None)]
    [InlineData(6, GeneOutlook.Chance)]
    [InlineData(11, GeneOutlook.Chance)]
    [InlineData(12, GeneOutlook.Certain)]
    public void 遺伝子の見込み(int stars, GeneOutlook expected)
    {
        string[] Red(int index) => Math.Clamp(stars - index * 3, 0, 3) is > 0 and var s ? [$"中距離 {s}"] : [];
        var node = Node(101601, "中距離 3") with
        {
            Parent1 = Node(null, Red(0)) with { Parent1 = Node(null, Red(1)), Parent2 = Node(null, Red(2)) },
            Parent2 = Node(null, Red(3)),
        };

        // 本人の赤因子は数えない。
        var forecast = Assert.Single(Calculator.GetGeneForecasts(node), f => f.Kind == AptitudeKind.Middle);
        Assert.Equal((stars, expected), (forecast.Stars, forecast.Outlook));
    }

    [Fact]
    public void 選べない組み合わせ()
    {
        Assert.Empty(Calculator.GetProblems(Tree()));
        Assert.Empty(Calculator.GetProblems(new PedigreeNode()));

        // 衣装違いも同じウマ娘。
        var tree = new PedigreeNode
        {
            CharacterCardId = SpecialWeek,
            Parent1 = Node(100102) with { Parent1 = Node(100101), Parent2 = Node(100101) },
            Parent2 = Node(100103),
        };
        Assert.Equal(Enum.GetValues<PedigreeProblem>(), Calculator.GetProblems(tree));
    }

    [Fact]
    public void 育成ウマ娘が無ければ計算できない()
    {
        Assert.Throws<ArgumentException>(() => Calculator.Calculate(new()));
    }

    [Fact]
    public void 適性の種類は赤因子と一致する()
    {
        Assert.Equal(
            Factors.Factors.Where(f => f.Category == FactorCategory.Red).Select(f => f.Id).Order(),
            Enum.GetValues<AptitudeKind>().Select(k => (int)k).Order());
        Assert.Equal("逃げ", Factors.Get((int)AptitudeKind.Runner).Name);
        Assert.Equal("短距離", Factors.Get((int)AptitudeKind.Short).Name);
    }
}
