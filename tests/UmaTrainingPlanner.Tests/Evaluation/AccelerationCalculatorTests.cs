using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Evaluation;

public class AccelerationCalculatorTests
{
    private static readonly RaceCourse Course = CourseCatalog.LoadDefault().Get("東京", Surface.Turf, 2400);

    private readonly RaceContext _context = CreateContext(1200);

    [Fact]
    public void 加速が重なるほど1つあたりの収益は減る()
    {
        var one = Calculate(Acceleration(1600));
        var two = Calculate(Acceleration(1600), Acceleration(1600));

        Assert.True(one.Total > 1);
        Assert.Equal(one.Total, one.Gains[0].Alone, 9);
        Assert.Equal(one.Total, one.Gains[0].Combined, 9);
        Assert.Equal(one.Total, two.Gains[0].Alone, 9);
        Assert.True(two.Gains[0].Combined < two.Gains[0].Alone);
        Assert.True(two.Total < two.Gains.Sum(g => g.Alone));
        Assert.Equal(two.Total - one.Total, two.Gains[1].Combined, 9);
        Assert.InRange(two.Total, one.Total, two.Limit);
    }

    [Fact]
    public void 有効でないものは加えたときの収益を出す()
    {
        var result = Calculate(Acceleration(1600), Acceleration(1600) with { IsEnabled = false });
        var both = Calculate(Acceleration(1600), Acceleration(1600));

        Assert.Equal(both.Total - result.Total, result.Gains[1].Combined, 9);
        Assert.Empty(result.Gains[1].Activations);
        Assert.Equal(1600, Assert.Single(result.Gains[0].Activations).StartPosition, 0);
    }

    [Fact]
    public void 中盤の速度は終盤に接続したときだけ数える()
    {
        // 2400m では 3 秒のスキルが 7.2 秒、およそ 145m 続く。
        var connected = Calculate(Speed(1550));
        var ended = Calculate(Speed(1200));
        var final = Calculate(Speed(1650));

        Assert.True(connected.Total > 0.3);
        Assert.Equal(0, ended.Total, 3);
        Assert.Equal(0, final.Total, 3);

        // 終盤開始を同じ速度で通過すれば、早く発動しても同じになる。
        Assert.Equal(connected.Total, Calculate(Speed(1500)).Total, 2);

        // 加速とは収益を分け合う。
        var both = Calculate(Speed(1550), Acceleration(1600));
        Assert.True(both.Gains[0].Combined < connected.Total);
    }

    [Fact]
    public void 加速中の現在速度の上昇を数える()
    {
        var early = Calculate(CurrentSpeed(1620));
        var late = Calculate(CurrentSpeed(2200));

        Assert.True(early.Total > 0.3);
        Assert.Equal(0, late.Total, 3);
        Assert.True(Calculate(CurrentSpeed(1620), Acceleration(1600)).Gains[0].Combined < early.Total);
    }

    [Fact]
    public void 脚色十分と追い比べも収益を分け合う()
    {
        var context = CreateContext(1800);
        var result = new AccelerationCalculator(context).Calculate(
            [Acceleration(1600), AccelerationSource.ConservedPower(), AccelerationSource.Duel(1875)]);

        Assert.True(result.Gains[1].Alone > 0);
        Assert.True(result.Gains[0].Combined < result.Gains[0].Alone);
        Assert.True(result.Gains[1].Combined < result.Gains[1].Alone);
        Assert.True(result.Gains[2].Combined >= 0);
    }

    [Fact]
    public void 区間のどこかで発動するものは期待値を出す()
    {
        var placement = Place(SkillEffect.Types.Acceleration, 4000, "phase_random==2")!;
        var calculator = new AccelerationCalculator(_context);
        var gain = calculator.Calculate([AccelerationSource.Skill(placement, [1600])]).Gains[0];

        Assert.True(gain.Expected < gain.Combined);
        Assert.Equal([1800], AccelerationSource.GetDefaultPositions(placement));
        Assert.Equal(gain.Expected!.Value, Assert.Single(calculator.CalculateAdditions([], [AccelerationSource.Skill(placement, [1600])])), 9);
    }

    [Fact]
    public void すぐに発動する条件を満たすものは期待値を出さない()
    {
        var placement = Place(SkillEffect.Types.Acceleration, 4000, "phase_firstquarter==2&order==1@phase_firstquarter_random==2")!;
        var gain = new AccelerationCalculator(_context).Calculate(
            [AccelerationSource.Skill(placement, AccelerationSource.GetDefaultPositions(placement))]).Gains[0];

        Assert.Null(gain.Expected);
        Assert.Equal([1600], AccelerationSource.GetDefaultPositions(placement));
    }

    [Fact]
    public void パワーの緑スキルは加速の収益に数えスピードは数えない()
    {
        var power = Passive(SkillEffect.Types.Power);
        var speed = Passive(SkillEffect.Types.Speed);
        var result = new AccelerationCalculator(_context).Calculate([power, speed]);

        Assert.True(result.Gains[0].Combined > 0);
        Assert.Equal(0, result.Gains[1].Combined, 9);

        AccelerationSource Passive(int type) =>
            AccelerationSource.Skill(Place(type, 600000, "always==1", -1)!, [0]);
    }

    [Fact]
    public void 有無の走行を比べる()
    {
        var sources = new[] { Acceleration(1600), Acceleration(1700) with { IsEnabled = false } };
        var calculator = new AccelerationCalculator(_context);

        var without = calculator.Calculate(sources, 0);
        Assert.Equal(without.Bare.Time, without.Compared!.Time, 9);
        var with = calculator.Calculate(sources, 1);
        Assert.True(with.Compared!.Time < with.Full.Time);
        Assert.Null(calculator.Calculate(sources).Compared);
        Assert.NotEmpty(with.Full.Samples);
    }

    private AccelerationResult Calculate(params AccelerationSource[] sources) => new AccelerationCalculator(_context).Calculate(sources);

    private AccelerationSource Acceleration(double position) => Create(SkillEffect.Types.Acceleration, 4000, position);

    private AccelerationSource Speed(double position) => Create(SkillEffect.Types.TargetSpeed, 4500, position);

    private AccelerationSource CurrentSpeed(double position) => Create(SkillEffect.Types.CurrentSpeed, 2500, position);

    private AccelerationSource Create(int type, int value, double position) =>
        AccelerationSource.Skill(Place(type, value, "always==1")!, [position]);

    private SkillPlacement? Place(int type, int value, string condition, int duration = 30000) => SkillPlacement.Create(
        new()
        {
            Id = 1, Name = "試験", Description = "", Form = SkillForm.Rare, Rarity = 2, GroupId = 1, GroupRate = 1, GradeValue = 0,
            Category = 0, Tags = [], ActivateLot = 1, IconId = 0, ConditionSource = ConditionSource.Master,
            Patterns = [new() { Precondition = "", Condition = condition, Duration = duration, Cooldown = 0, Effects = [new(type, value, 1, 0)] }],
        },
        new(_context));

    private static RaceContext CreateContext(double power) => new()
    {
        Profile = RunnerProfile.Create(
            new() { Stats = new(1600, 1200, power, 1200, 1200), Strategy = Strategy.PaceChaser }, Course, GroundCondition.Firm),
    };
}
