using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Evaluation;

public class SkillEvaluatorTests
{
    private static readonly CourseCatalog Courses = CourseCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly RaceCourse Longchamp = Courses.Get("ロンシャン", Surface.Turf, 2400);

    [Theory]
    [InlineData("phase==2", 1600, 2000)]
    [InlineData("phase_firsthalf_random==2", 1600, 1800)]
    [InlineData("phase_firstquarter_random==2", 1600, 1700)]
    [InlineData("is_finalcorner==1", 1417, 2400)]
    [InlineData("is_finalcorner==1&corner!=0", 1417, 1617)]
    [InlineData("is_finalcorner==1&corner==0", 1617, 2400)]
    [InlineData("is_finalcorner_laterhalf==1", 1517, 1617)]
    [InlineData("is_last_straight==1", 1867, 2400)]
    [InlineData("corner_random==3", 1000, 1417)]
    [InlineData("phase>=2&remain_distance<=401&remain_distance>=399", 1999, 2001)]
    [InlineData("distance_rate>=50&distance_rate<=60", 1200, 1440)]
    [InlineData("slope==1", 400, 1000)]
    [InlineData("up_slope_random==1", 400, 1000)]
    [InlineData("distance_rate_after_random==50", 1200, 2400)]
    [InlineData("furlong==3", 600, 800)]
    [InlineData("phase_corner_random==1", 1000, 1600)]
    public void 発動しうる区間(string condition, double start, double end)
    {
        var range = Resolve(condition);

        Assert.Equal(start, range.Zone.Segments[0].Start, 6);
        Assert.Equal(end, range.Zone.Segments[^1].End, 6);
        Assert.Empty(range.Assumptions);
    }

    [Theory]
    [InlineData("distance_type==3", true)]
    [InlineData("distance_type==4", false)]
    [InlineData("ground_type==1", true)]
    [InlineData("rotation==1", true)]
    [InlineData("track_id==10201", true)]
    [InlineData("is_basis_distance==1", true)]
    [InlineData("is_abroad==1", true)]
    [InlineData("running_style==2", true)]
    [InlineData("running_style==3@running_style==4", false)]
    [InlineData("ground_condition==4", true)]
    [InlineData("base_power>=1200", true)]
    [InlineData("motivation==5", true)]
    [InlineData("phase_random==0&phase==1", false)]
    public void コースと出走条件での可否(string condition, bool expected)
    {
        Assert.Equal(expected, Resolve(condition).CanActivate);
    }

    [Fact]
    public void 展開に左右される条件は満たすものとして記録する()
    {
        var range = Resolve("phase_random==1&order_rate<=50&temptation_count==0");

        Assert.True(range.CanActivate);
        Assert.Equal(["order_rate"], range.Assumptions);
        Assert.True(range.IsRandom);
    }

    [Theory]
    [InlineData("phase_firstquarter==2&order==1@phase_firstquarter_random==2", false, 1600, 1600)]
    [InlineData("phase_firstquarter==2&is_overtake==1@phase_firstquarter_random==2", true, 1600, 1650)]
    [InlineData("phase_random==2&order_rate<=50", true, 1600, 1800)]
    [InlineData("phase_firstquarter==2&corner==0@phase_firstquarter_random==2", true, 1600, 1617)]
    [InlineData("phase==2&order_rate<=50", false, 1600, 1600)]
    public void すぐに発動する条件を満たせば区間のどこかでは発動しない(string condition, bool isRandom, double earliest, double middle)
    {
        var range = Resolve(condition);

        Assert.Equal(isRandom, range.IsRandom);
        Assert.Equal(earliest, range.GetPosition(0)!.Value, 6);
        Assert.Equal(middle, range.GetPosition(isRandom ? 0.5 : 0)!.Value, 6);
    }

    [Fact]
    public void 加速は位置が決まらないときだけ平均で評価する()
    {
        var evaluator = CreateEvaluator(Longchamp);
        // いつ起きるか分からないことを待つものは、平均のままにする。
        var waiting = evaluator.Evaluate(Skills.Get(200492)).Bashin;
        Assert.True(waiting.Average < waiting.Earliest);

        // 続く効果だけが、区間のどこかで発動する。
        SkillPattern Acceleration(string condition) => CreatePattern(condition) with { Effects = [new(SkillEffect.Types.Acceleration, 4000, 1, 0)] };
        var chain = evaluator.Evaluate(CreateSkill(Acceleration("phase==2&order_rate<=50"), CreatePattern("is_activate_other_skill_detail==1&phase_random==3")));
        Assert.True(chain.IsRandom);
        Assert.NotEqual(chain.Bashin.Earliest, chain.Bashin.Average);

        var random = evaluator.Evaluate(CreateSkill(Acceleration("phase_random==2&order_rate<=50"))).Bashin;
        Assert.True(random.Average < random.Earliest);

        // 加速のほかは、展開に左右される位置の平均のままにする。
        var speed = evaluator.Evaluate(CreateSkill(CreatePattern("phase==1&order_rate<=50"))).Bashin;
        Assert.NotEqual(speed.Earliest, speed.Average);
    }

    [Theory]
    [InlineData("", "phase==2&order_rate<=50", false)]
    [InlineData("", "phase==2&infront_near_lane_time>=1", true)]
    [InlineData("", "phase==2&order==1@phase==2&is_overtake==1", false)]
    [InlineData("phase==1&distance_diff_top<=10", "phase==2", false)]
    [InlineData("phase==1&blocked_side_continuetime>=2", "phase==2", false)]
    [InlineData("blocked_side_continuetime>=2", "phase==2", true)]
    public void いつ起きるか分からない条件を区別する(string precondition, string condition, bool expected)
    {
        var range = new ActivationResolver(CreateContext(Longchamp)).Resolve(CreatePattern(condition) with { Precondition = precondition });

        Assert.Equal(expected, range.IsUncertain);
    }

    [Fact]
    public void 本領発揮は有馬記念の終盤開始で発動するものとして評価する()
    {
        var evaluation = CreateEvaluator(Courses.Get("中山", Surface.Turf, 2500)).Evaluate(Skills.Get(202482));

        Assert.Equal(evaluation.Bashin.Earliest, evaluation.Bashin.Average);
        Assert.True(evaluation.Bashin.Average > 1);
        Assert.Equal(["distance_diff_top"], evaluation.Assumptions);
    }

    [Theory]
    [InlineData(1600, false)]
    [InlineData(2000, true)]
    [InlineData(2400, true)]
    public void 巧妙なるギャンビットは距離が合うコースでだけ評価する(int distance, bool expected)
    {
        var evaluation = CreateEvaluator(Courses.Get("東京", Surface.Turf, distance)).Evaluate(Skills.Get(114501111));

        Assert.Equal(expected, evaluation.Bashin.Average > 0);
    }

    [Fact]
    public void 灰雪の冠は3回発動する()
    {
        var resolver = new ActivationResolver(CreateContext(Longchamp));

        Assert.All([100751, 900751], id => Assert.Equal(3, SkillPlacement.Create(Skills.Get(id), resolver)!.GetPositions(_ => 0).Count));
    }

    [Fact]
    public void 前提条件より前では発動しない()
    {
        var pattern = CreatePattern("always==1") with { Precondition = "phase==2" };

        Assert.Equal(1600, new ActivationResolver(CreateContext(Longchamp)).Resolve(pattern).Zone.At(0));
    }

    [Fact]
    public void 前提条件で別の効果に続くものも続けて発動する()
    {
        // 暮れに刻む誉れ。中山芝 2500m で能力が上がり、その後に加速する。
        var course = Courses.Get("中山", Surface.Turf, 2500);
        var profile = RunnerProfile.Create(
            new() { Stats = new(1600, 1200, 1200, 1200, 1200), Strategy = Strategy.EndCloser }, course, GroundCondition.Firm);
        var placement = SkillPlacement.Create(Skills.Get(111901121), new(new() { Profile = profile }))!;

        Assert.Equal(2, placement.Links.Count);
        Assert.Equal(60, placement.Passives.Power);
        Assert.Equal(course.FinalStart, placement.GetPositions(_ => 0)[1], 6);
    }

    [Theory]
    [InlineData(1600, 1)]
    [InlineData(2200, 2)]
    public void 全開スパートはスピードが足りるときだけ発動しうる(double speed, int count)
    {
        var course = Courses.Get("中山", Surface.Turf, 1600);
        var profile = RunnerProfile.Create(
            new() { Stats = new(speed, 1200, 1200, 1200, 1200), Strategy = Strategy.EndCloser }, course, GroundCondition.Firm);
        var resolver = new ActivationResolver(new() { Profile = profile });
        var skill = Skills.Get(112102111);

        Assert.Equal(count, skill.Patterns.Count(p => resolver.Resolve(p).CanActivate));

        // どちらか一方だけが発動する。終盤のどこかでの加速の方が先になる。
        var link = Assert.Single(SkillPlacement.Create(skill, resolver)!.Links);
        Assert.Equal("phase_random==2", link.Pattern.Condition);
    }

    [Fact]
    public void 直線だけのコースではコーナーの条件を満たさない()
    {
        var resolver = new ActivationResolver(CreateContext(Courses.Get("新潟", Surface.Turf, 1000)));

        Assert.False(resolver.Resolve(CreatePattern("is_finalcorner==1")).CanActivate);
        Assert.False(resolver.Resolve(CreatePattern("all_corner_random==1")).CanActivate);
        Assert.True(resolver.Resolve(CreatePattern("corner_count==0")).CanActivate);
    }

    [Fact]
    public void 全コースで全スキルの条件を調べられる()
    {
        foreach (var course in Courses.Courses)
        {
            var resolver = new ActivationResolver(CreateContext(course));
            foreach (var pattern in Skills.Skills.SelectMany(s => s.Patterns))
            {
                var range = resolver.Resolve(pattern);
                Assert.All(range.Zone.Segments, s => Assert.True(s.Start >= 0 && s.End <= course.Distance));
            }
        }
    }

    [Fact]
    public void コーナー巧者は発動位置に幅がある()
    {
        var evaluation = CreateEvaluator(Longchamp).Evaluate(Skills.Get(200332));

        Assert.True(evaluation.CanActivate);
        Assert.True(evaluation.IsRandom);
        Assert.Empty(evaluation.Assumptions);
        Assert.Equal(new Segment(1000, 1617), Assert.Single(evaluation.Zone));
        Assert.True(evaluation.Bashin.Average > 0);
    }

    [Fact]
    public void レアは下位の通常より効果が大きい()
    {
        var evaluator = CreateEvaluator(Longchamp);

        Assert.True(evaluator.Evaluate(Skills.Get(200331)).Bashin.Average > evaluator.Evaluate(Skills.Get(200332)).Bashin.Average);
    }

    [Fact]
    public void 継承固有は固有より効果が小さい()
    {
        var evaluator = CreateEvaluator(Longchamp);

        Assert.True(evaluator.Evaluate(Skills.Get(100011)).Bashin.Best > evaluator.Evaluate(Skills.Get(900011)).Bashin.Best);
    }

    [Fact]
    public void 固有のLvで効果が上がる()
    {
        var evaluator = CreateEvaluator(Longchamp);

        Assert.True(evaluator.Evaluate(Skills.Get(100011), 6).Bashin.Best > evaluator.Evaluate(Skills.Get(100011), 1).Bashin.Best);
    }

    [Fact]
    public void 緑スキルは能力の上昇として評価する()
    {
        var evaluation = CreateEvaluator(Longchamp).Evaluate(Skills.Get(200011));

        Assert.True(evaluation.CanActivate);
        Assert.True(evaluation.Bashin.Average > 0);
        Assert.False(CreateEvaluator(Courses.Get("東京", Surface.Turf, 2400)).Evaluate(Skills.Get(200011)).CanActivate);
    }

    [Fact]
    public void 続きの効果も合わせて評価する()
    {
        var skill = CreateSkill(
            CreatePattern("phase_random==1"),
            CreatePattern("is_activate_other_skill_detail==1&phase==3"));
        var first = CreateSkill(CreatePattern("phase_random==1"));
        var evaluator = CreateEvaluator(Longchamp);

        Assert.True(evaluator.Evaluate(skill).Bashin.Average > evaluator.Evaluate(first).Bashin.Average + 0.1);
    }

    [Fact]
    public void 先に書かれた条件を優先する()
    {
        var strong = CreatePattern("distance_type==3&phase==2", 4500);
        var weak = CreatePattern("phase==2", 1500);
        var evaluator = CreateEvaluator(Longchamp);

        Assert.Equal(
            evaluator.Evaluate(CreateSkill(strong)).Bashin.Average,
            evaluator.Evaluate(CreateSkill(strong, weak)).Bashin.Average,
            9);
    }

    [Fact]
    public void まとめて評価すると平均の大きい順に並ぶ()
    {
        var results = CreateEvaluator(Longchamp).EvaluateAll(Skills.Skills.Where(s => s.Form == SkillForm.InheritedUnique));

        Assert.NotEmpty(results);
        Assert.All(results, r => Assert.True(r.CanActivate));
        Assert.Equal(results.OrderByDescending(r => r.Bashin.Average).Select(r => r.Skill.Id), results.Select(r => r.Skill.Id));
    }

    [Fact]
    public void 全スキルを評価できる()
    {
        var evaluator = CreateEvaluator(Longchamp);

        var results = evaluator.EvaluateAll(Skills.Skills);

        Assert.All(results, r => Assert.True(double.IsFinite(r.Bashin.Average)));
        Assert.True(results.Count > 1000);
    }

    private static ActivationRange Resolve(string condition) =>
        new ActivationResolver(CreateContext(Longchamp)).Resolve(CreatePattern(condition));

    private static SkillEvaluator CreateEvaluator(RaceCourse course) =>
        new(CreateContext(course), new() { TimeStep = 0.01 });

    private static RaceContext CreateContext(RaceCourse course) => new()
    {
        Profile = RunnerProfile.Create(
            new()
            {
                Stats = new(1800, 1200, 1200, 1200, 1200),
                DistanceAptitude = Aptitude.S,
                Strategy = Strategy.PaceChaser,
            },
            course,
            GroundCondition.Heavy),
    };

    private static SkillPattern CreatePattern(string condition, int value = 2500) => new()
    {
        Precondition = "",
        Condition = condition,
        Duration = 30000,
        Cooldown = 5000000,
        Effects = [new(SkillEffect.Types.TargetSpeed, value, 1, 0)],
    };

    private static Skill CreateSkill(params SkillPattern[] patterns) => Skills.Get(200332) with { Patterns = patterns };
}
