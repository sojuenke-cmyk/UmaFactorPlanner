using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Tests.Farming;

public class FarmingCalculatorTests
{
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();

    private static readonly FarmingParameters Parameters = FarmingParameters.LoadDefault();

    private static readonly FarmingCalculator Calculator = new(
        Factors,
        new(CardCatalog.LoadDefault(), AffinityCalculator.LoadDefault(), InheritanceParameters.LoadDefault()),
        Parameters);

    private static readonly PedigreeNode NoLegacy = new();

    private static Factor Factor(string name, int stars) => new(Factors.FindByName(name)!, stars);

    private static int Id(string name) => Factors.FindByName(name)!.Id;

    private static PedigreeNode Node(params Factor[] factors) => new() { Factors = factors };

    [Fact]
    public void 星の確率の合計は1()
    {
        var tables = Parameters.BlueStars.Concat(Parameters.RankStars).Select(t => t.Rates)
            .Append(Parameters.RedStars).Append(Parameters.GeneStars);

        Assert.All(tables, r => Assert.Equal((3, 1.0), (r.Count, Math.Round(r.Sum(), 9))));
        Assert.Equal(Enum.GetValues<SkillGrade>(), Parameters.WhiteRates.Keys.Order());
    }

    [Theory]
    [InlineData(599, 3, 0)]
    [InlineData(600, 3, 0.05)]
    [InlineData(1099, 2, 0.5)]
    [InlineData(1100, 3, 0.1)]
    [InlineData(1400, 3, 0.114)]
    [InlineData(1600, 3, 0.132)]
    [InlineData(0, 1, 1)]
    public void 青因子の星は能力で決まる(int stat, int stars, double expected)
    {
        Assert.Equal(expected, Parameters.GetBlueStarRate(stat, stars), 9);
    }

    [Fact]
    public void 目標が無ければ必ず満たす()
    {
        var estimate = Calculator.Calculate(new(), new(), NoLegacy);

        Assert.Equal((1.0, 1.0), (estimate.DrawRate, estimate.ExpectedRuns));
        Assert.Equal(1, estimate.GetRuns(0.9));
    }

    [Fact]
    public void 青因子は五種から均等()
    {
        var conditions = new FarmingConditions
        {
            Stats = new Dictionary<StatKind, int> { [StatKind.Speed] = 1200, [StatKind.Power] = 700 },
        };
        var goal = new FarmingGoal { Blues = [StatKind.Speed, StatKind.Power], BlueMinStars = 3 };

        Assert.Equal((0.1 + 0.05) / 5, Calculator.Calculate(goal, conditions, NoLegacy).BlueRate, 9);
        Assert.Equal(0.1, Calculator.Calculate(goal, conditions with { DesignatedBlue = StatKind.Speed }, NoLegacy).BlueRate, 9);
        Assert.Equal(0, Calculator.Calculate(goal, conditions with { DesignatedBlue = StatKind.Guts }, NoLegacy).BlueRate);

        // 種類を問わず星 3。
        Assert.Equal((0.1 + 0.05) / 5, Calculator.Calculate(goal with { Blues = [] }, conditions, NoLegacy).BlueRate, 9);

        // 星を問わず種類だけ。
        Assert.Equal(0.4, Calculator.Calculate(goal with { BlueMinStars = 0 }, conditions, NoLegacy).BlueRate, 9);
    }

    [Fact]
    public void 赤因子はA以上の適性から均等()
    {
        var conditions = new FarmingConditions
        {
            HighAptitudes = [AptitudeKind.Turf, AptitudeKind.Dirt, AptitudeKind.Mile, AptitudeKind.Leader],
        };
        var goal = new FarmingGoal { Reds = [AptitudeKind.Dirt], RedMinStars = 3 };

        Assert.Equal(0.1 / 4, Calculator.Calculate(goal, conditions, NoLegacy).RedRate, 9);
        Assert.Equal(0.1, Calculator.Calculate(goal, conditions with { DesignatedRed = AptitudeKind.Dirt }, NoLegacy).RedRate, 9);

        // A 以上でない適性は付かない。
        Assert.Equal(0, Calculator.Calculate(goal with { Reds = [AptitudeKind.Long] }, conditions, NoLegacy).RedRate);
        Assert.Equal(0, Calculator.Calculate(goal, conditions with { DesignatedRed = AptitudeKind.Long }, NoLegacy).RedRate);
    }

    [Fact]
    public void 青と赤は同時に指定できない()
    {
        var conditions = new FarmingConditions { DesignatedBlue = StatKind.Speed, DesignatedRed = AptitudeKind.Turf };

        Assert.Throws<ArgumentException>(() => Calculator.Calculate(new(), conditions, NoLegacy));
    }

    [Fact]
    public void 緑因子は評価点で決まる()
    {
        var goal = new FarmingGoal { GreenMinStars = 3 };

        Assert.Equal(0.05, Calculator.Calculate(goal, new() { Score = 17499 }, NoLegacy).GreenRate, 9);
        Assert.Equal(0.1, Calculator.Calculate(goal, new() { Score = 17500 }, NoLegacy).GreenRate, 9);
        Assert.Equal(0.12, Calculator.Calculate(goal, new() { Score = 28800 }, NoLegacy).GreenRate, 9);
        Assert.Equal(0, Calculator.Calculate(goal, new() { Score = 28800, HasGreen = false }, NoLegacy).GreenRate);
    }

    [Fact]
    public void 白因子は持っている継承元の人数で上がる()
    {
        var skill = Factor("右回り○", 1);
        var pedigree = new PedigreeNode
        {
            Parent1 = Node(skill) with { Parent1 = Node(skill), Parent2 = Node(Factor("左回り○", 3)) },
            Parent2 = Node(skill) with { Parent1 = Node(skill) with { Parent1 = Node(skill) } },
        };
        var goal = new FarmingGoal { RequiredWhites = [new(Id("右回り○"), 1, SkillGrade.Gold)] };

        // 曾祖父母は数えない。
        var white = Assert.Single(Calculator.Calculate(goal, new(), pedigree).RequiredWhites);
        Assert.Equal((4, false), (white.Holders, white.IsAssumed));
        Assert.Equal(0.4 * Math.Pow(1.1, 4), white.Rate, 9);
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(6, 0.4)]
    [InlineData(12, 1)]
    public void 遺伝子は赤因子の星の合計で決まる(int stars, double expected)
    {
        Factor[] Red(int index) => Math.Clamp(stars - index * 3, 0, 3) is > 0 and var s ? [Factor("芝", s)] : [];
        var pedigree = new PedigreeNode
        {
            Parent1 = Node([.. Red(0), Factor("芝の遺伝子", 3)]) with { Parent1 = Node(Red(1)), Parent2 = Node(Red(2)) },
            Parent2 = Node(Red(3)),
        };
        var goal = new FarmingGoal { RequiredWhites = [new(Id("芝の遺伝子"))] };

        Assert.Equal(expected, Calculator.Calculate(goal, new(), pedigree).DrawRate, 9);
    }

    [Fact]
    public void 目覚めやその他の獲得率は仮定の値()
    {
        var goal = new FarmingGoal { RequiredWhites = [new(Id("春の目覚め")), new(Id("東の雄")), new(Id("有馬記念"))] };

        Assert.Equal(
            [true, true, false],
            Calculator.Calculate(goal, new(), NoLegacy).RequiredWhites.Select(w => w.IsAssumed));
    }

    [Fact]
    public void 白因子でないものは狙えない()
    {
        Assert.Throws<ArgumentException>(
            () => Calculator.Calculate(new() { RequiredWhites = [new(Id("スピード"))] }, new(), NoLegacy));
    }

    [Fact]
    public void 選択の白因子は必要な数だけ付けばよい()
    {
        var goal = new FarmingGoal
        {
            OptionalWhites = [new(Id("右回り○")), new(Id("左回り○")), new(Id("春ウマ娘○"))],
            OptionalWhiteCount = 2,
        };

        Assert.Equal(3 * 0.2 * 0.2 * 0.8 + 0.2 * 0.2 * 0.2, Calculator.Calculate(goal, new(), NoLegacy).OptionalRate, 9);
        Assert.Equal(0, Calculator.Calculate(goal with { OptionalWhiteCount = 4 }, new(), NoLegacy).OptionalRate);
    }

    [Fact]
    public void 再獲得を含む周回数()
    {
        var goal = new FarmingGoal { RequiredWhites = [new(Id("右回り○"))] };
        var estimate = Calculator.Calculate(goal, new() { MaxRedraws = 3 }, NoLegacy);

        Assert.Equal(0.2, estimate.DrawRate, 9);
        Assert.Equal(1 - Math.Pow(0.8, 4), estimate.RunRate, 9);
        Assert.Equal(0.2, estimate.GetRunRate(0), 9);
        Assert.Equal(1 / (1 - Math.Pow(0.8, 4)), estimate.ExpectedRuns, 9);
        Assert.Equal(0.8 + 0.64 + 0.512, estimate.ExpectedRedraws, 9);

        // 1 周 59.04%。2 周で 83.2%、3 周で 93.1%。
        Assert.Equal((1, 3), (estimate.GetRuns(0.5), estimate.GetRuns(0.9)));
    }

    [Fact]
    public void 満たせない目標の周回数は無い()
    {
        var estimate = Calculator.Calculate(new() { Reds = [AptitudeKind.Dirt] }, new(), NoLegacy);

        Assert.Equal(double.PositiveInfinity, estimate.ExpectedRuns);
        Assert.Null(estimate.GetRuns(0.5));
    }

    [Fact]
    public void 付いた因子が目標を満たすか()
    {
        var goal = new FarmingGoal
        {
            Blues = [StatKind.Speed, StatKind.Power],
            BlueMinStars = 3,
            Reds = [AptitudeKind.Dirt],
            RequiredWhites = [new(Id("右回り○"), 2)],
            OptionalWhites = [new(Id("有馬記念")), new(Id("左回り○"))],
            OptionalWhiteCount = 1,
        };
        Factor[] factors = [Factor("パワー", 3), Factor("ダート", 1), Factor("右回り○", 2), Factor("左回り○", 1)];

        Assert.True(goal.IsAchieved(factors));
        Assert.True(new FarmingGoal().IsAchieved([]));
        Assert.All(Enumerable.Range(0, 4), i => Assert.False(goal.IsAchieved([.. factors.Where((_, n) => n != i)])));
        Assert.False(goal.IsAchieved([Factor("パワー", 2), .. factors[1..]]));
        Assert.False((goal with { GreenMinStars = 1 }).IsAchieved(factors));
    }

    [Fact]
    public void 実績と試算を比べる()
    {
        var plan = new FarmingPlan
        {
            Id = Guid.NewGuid(),
            Name = "右回り",
            Pedigree = NoLegacy,
            Goal = new() { RequiredWhites = [new(Id("右回り○"))] },
            Conditions = new(),
        };
        FarmingRecord Record(Guid? planId, int redraws, params Factor[] factors) => new()
        {
            Id = Guid.NewGuid(),
            PlanId = planId,
            RecordedAt = DateTimeOffset.UnixEpoch,
            CharacterCardId = 100101,
            Redraws = redraws,
            Factors = factors,
        };
        FarmingRecord[] records =
        [
            Record(plan.Id, 0, Factor("右回り○", 1)), Record(plan.Id, 2), Record(null, 5, Factor("右回り○", 1)),
        ];

        var progress = FarmingProgress.Create(plan, Calculator.Calculate(plan), records);

        Assert.Equal((2, 4, 1, 0.5), (progress.Runs, progress.Draws, progress.Successes, progress.ActualRate));
        Assert.Equal(0.4, progress.ExpectedSuccesses, 9);
        Assert.Null(FarmingProgress.Create(plan, Calculator.Calculate(plan), []).ActualRate);
    }
}
