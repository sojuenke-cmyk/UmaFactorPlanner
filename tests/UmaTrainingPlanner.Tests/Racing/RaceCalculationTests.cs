using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Tests.Racing;

public class RaceCalculationTests
{
    private static readonly CourseCatalog Catalog = CourseCatalog.LoadDefault();

    // 検算に使う条件: ロンシャン芝 2400m・不良・先行。
    private static readonly RunnerCondition Condition = new()
    {
        Stats = new(2200, 1700, 1700, 1200, 1800),
        DistanceAptitude = Aptitude.S,
        SurfaceAptitude = Aptitude.A,
        Mood = Mood.Great,
        Strategy = Strategy.PaceChaser,
        CourseSpeedMultiplier = 1.2,
    };

    private static readonly RunnerProfile Profile =
        RunnerProfile.Create(Condition, Catalog.Get("ロンシャン", Surface.Turf, 2400), GroundCondition.Heavy);

    // 参照した計算では、脚色十分にやる気を含まないパワーが使われている。比較のためだけに合わせる。
    private static readonly RunnerProfile ReferenceProfile =
        Profile with { ConservedPowerAcceleration = RaceFormulas.ConservedPowerAcceleration(1700) };

    [Fact]
    public void 補正後の値が参照値と一致する()
    {
        Assert.Equal(2071.6, Profile.Adjusted.Speed, 6);
        Assert.Equal(1508, Profile.Adjusted.Stamina, 6);
        Assert.Equal(1458, Profile.Adjusted.Power, 6);
        Assert.Equal(1248, Profile.Adjusted.Guts, 6);
        Assert.Equal(1560, Profile.Adjusted.Wisdom, 6);
        Assert.Equal(19.6, Profile.BaseSpeed, 6);
        Assert.Equal(17.15959984, Profile.MinimumSpeed, 7);
        Assert.Equal(19.1688, Profile.TargetSpeeds[0], 6);
        Assert.Equal(19.4236, Profile.TargetSpeeds[1], 6);
        Assert.Equal(21.24725946, Profile.TargetSpeeds[2], 7);
        Assert.Equal(24.92333186, Profile.SpurtSpeed, 7);
        Assert.Equal(0.5046046462, Profile.Accelerations[0], 9);
        Assert.Equal(0.5122889809, Profile.Accelerations[1], 9);
        Assert.Equal(0.510239825, Profile.Accelerations[2], 9);
        Assert.Equal(3473.696, Profile.InitialHp, 6);
        Assert.Equal(0.9423076923, Profile.SkillActivationRate, 9);
        Assert.Equal(0.08761969425, Profile.RushRate, 9);
        Assert.Equal(0.2025783799, Profile.StaminaBattleSpeed, 9);
        Assert.Equal(0.009331821073, Profile.FullThrottleAcceleration, 9);
        Assert.All(Profile.WisdomSkillBonuses, b => Assert.Equal(0.1974, b, 9));
    }

    [Fact]
    public void スキル無しの走行が参照値と一致する()
    {
        var result = RaceSimulator.Run(ReferenceProfile);

        Assert.Equal(116.7385894, result.Time, 0.002);
        Assert.Equal(1808.164919, result.SpurtReachedPosition!.Value, 0.1);
        Assert.Equal(9.2797126, result.SpurtAccelerationTime!.Value, 0.005);
        Assert.Equal(301.6829342, result.FinalHp, 0.5);
        Assert.Null(result.HpDepletedPosition);
    }

    [Fact]
    public void 脚色十分はやる気込みのパワーで計算する()
    {
        Assert.Equal(0.2717351652, Profile.ConservedPowerAcceleration, 9);
    }

    [Theory]
    [InlineData(0, 4.505)]
    [InlineData(50, 2.572)]
    [InlineData(100, 1.259)]
    [InlineData(200, 0.036)]
    public void 加速スキルは終盤開始から遅れるほど効果が下がる(double delay, double bashin)
    {
        var skill = new SkillDefinition { Name = "加速", Acceleration = 0.4, BaseDuration = 4 };

        var sweep = SkillBenefitCalculator.SweepFromFinalStart(ReferenceProfile, skill, [delay]);

        Assert.Equal(bashin, sweep[0].Benefit.Bashin, 0.02);
    }

    [Fact]
    public void スキルの持続時間は距離に比例する()
    {
        var skill = new SkillDefinition { Name = "速度", TargetSpeed = 0.35, BaseDuration = 3 };

        var effect = skill.ToEffect(new(1000), Profile);

        Assert.Equal(7.2, effect.Duration, 9);
        Assert.Equal(0.35, effect.TargetSpeed, 9);
    }

    [Fact]
    public void レアと固有だけに賢さ補正が掛かり加速度には掛からない()
    {
        var skill = new SkillDefinition { Name = "レア", Kind = SkillKind.Rare, TargetSpeed = 0.35, Acceleration = 0.4, BaseDuration = 3 };

        var effect = skill.ToEffect(new(1000), Profile);

        Assert.Equal(0.35 * 1.1974, effect.TargetSpeed, 9);
        Assert.Equal(0.4, effect.Acceleration, 9);
    }

    [Fact]
    public void 現在速度スキルは発動した瞬間に速度を上げる()
    {
        var effect = new RaceEffect { Name = "現在速度", Start = new(800), Duration = 2, CurrentSpeed = 0.3 };

        var benefit = SkillBenefitCalculator.Calculate(Profile, [effect]);

        Assert.True(benefit.SecondsGained > 0);
        Assert.Equal(800, Assert.Single(benefit.With.Activations).StartPosition, 0.1);
    }

    [Fact]
    public void 秒数指定は地点を通過してから数える()
    {
        var effect = new RaceEffect { Name = "秒数", Start = new(400, 5), Duration = 1, TargetSpeed = 0.1 };

        var start = Assert.Single(RaceSimulator.Run(Profile, [effect]).Activations).StartPosition;

        Assert.InRange(start, 400 + 5 * 18, 400 + 5 * 20);
    }

    [Theory]
    [InlineData(Aptitude.E, 0.6)]
    [InlineData(Aptitude.F, 0.5)]
    [InlineData(Aptitude.G, 0.4)]
    public void 加速度の距離係数は距離適性で決まる(Aptitude distance, double rate)
    {
        var low = RunnerProfile.Create(Condition with { DistanceAptitude = distance }, Profile.Course, Profile.Ground);

        Assert.Equal(Profile.Accelerations[2] * rate, low.Accelerations[2], 9);
    }

    [Fact]
    public void 追い比べの速度と加速度()
    {
        var duel = RaceMechanics.Duel(Profile, 2000)!;

        Assert.Equal(0.6625965394, duel.TargetSpeed, 9);
        Assert.Equal(0.1340285734, duel.Acceleration, 9);
        Assert.Null(RaceMechanics.Duel(Profile, 1800));
    }

    [Fact]
    public void 位置取りの効果()
    {
        Assert.Equal(0.2369810119, RaceMechanics.SecureLead(Profile, 1000)!.TargetSpeed, 9);
        Assert.Equal(0.3010437873, RaceMechanics.PositionAdjustment(Profile, 1200)!.TargetSpeed, 9);
        Assert.Null(RaceMechanics.PositionAdjustment(Profile, 1501));
        Assert.Null(RaceMechanics.LeadCompetition(Profile));

        var front = RunnerProfile.Create(Condition with { Strategy = Strategy.FrontRunner }, Profile.Course, Profile.Ground);
        var lead = RaceMechanics.LeadCompetition(front)!;
        Assert.Equal(0.2999927463, lead.TargetSpeed, 9);
        Assert.Equal(11.21598859, lead.Duration, 7);
        Assert.Equal(900, lead.EndPosition);
    }

    [Fact]
    public void 賢さ補正は賢さに対して下がらない()
    {
        var values = Enumerable.Range(1200, 2200)
            .Select(w => RaceFormulas.WisdomSkillFactor(w, RaceParameters.Default)).ToArray();

        Assert.All(values.Zip(values.Skip(1)), x => Assert.True(x.Second >= x.First - 1e-12));
        Assert.Equal(0.94, RaceFormulas.WisdomSkillFactor(1872, RaceParameters.Default), 9);
        Assert.Equal(1.0, RaceFormulas.WisdomSkillFactor(2000, RaceParameters.Default), 9);
    }

    [Fact]
    public void スキル発動率は緑スキルを含まず下限がある()
    {
        var green = RunnerProfile.Create(
            Condition with { GreenSkillBonus = new(0, 0, 0, 0, 60) }, Profile.Course, Profile.Ground);

        Assert.Equal(Profile.SkillActivationRate, green.SkillActivationRate, 9);
        Assert.Equal(0.2, RaceFormulas.SkillActivationRate(80, 0.2), 9);
    }

    [Fact]
    public void 函館ダートにはダートの馬場補正が掛かる()
    {
        var course = Catalog.Get("函館", Surface.Dirt, 1700);

        var profile = RunnerProfile.Create(Condition, course, GroundCondition.Firm);

        Assert.Equal(1450 * 1.04 - 100, profile.Adjusted.Power, 6);
    }

    [Fact]
    public void 刻みを変えても結果がほぼ変わらない()
    {
        var coarse = RaceSimulator.Run(Profile, options: new() { TimeStep = 0.002 }).Time;
        var fine = RaceSimulator.Run(Profile, options: new() { TimeStep = 0.0005 }).Time;

        Assert.Equal(fine, coarse, 0.005);
    }

    [Fact]
    public void 助走は既定ではタイムに含めない()
    {
        var course = Catalog.Get("サンタアニタパーク", Surface.Dirt, 1600);
        var profile = RunnerProfile.Create(Condition, course, GroundCondition.Firm);

        var without = RaceSimulator.Run(profile).Time;
        var with = RaceSimulator.Run(profile, options: new() { IncludeRunUp = true }).Time;

        Assert.InRange(with - without, 2, 6);
    }

    [Fact]
    public void 全コースを全脚質で完走できる()
    {
        foreach (var course in Catalog.Courses)
        {
            foreach (var strategy in Enum.GetValues<Strategy>())
            {
                var profile = RunnerProfile.Create(Condition with { Strategy = strategy }, course, GroundCondition.Firm);
                var time = RaceSimulator.Run(profile, options: new() { TimeStep = 0.01 }).Time;
                Assert.InRange(time, course.Distance / 24.0, course.Distance / 15.0);
            }
        }
    }
}
