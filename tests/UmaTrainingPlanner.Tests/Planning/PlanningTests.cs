using System.IO;
using System.Text.Json;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Core.Succession;

namespace UmaTrainingPlanner.Tests.Planning;

public sealed class PlanningTests : IDisposable
{
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly TargetSelector Selector = new();
    private static readonly FactorPlan Plan = new() { Metric = GainMetric.PerSkillPoint, TargetCount = 40, Id = Guid.NewGuid(), Name = "計画", CourseId = 10101 };

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaTrainingPlannerTests", Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, "plans.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private static Skill Skill(string name) => Skills.Skills.Single(s => s.Name == name);

    private static SkillEvaluation Evaluation(string name, double bashin) => new()
    {
        Skill = Skill(name),
        CanActivate = true,
        Bashin = new(bashin, bashin, bashin, bashin),
    };

    private static IReadOnlyList<SkillGain> Select(FactorPlan plan, Dictionary<int, SkillAvailability>? main = null) => Selector.Select(
        [Evaluation("右回り○", 0.9), Evaluation("本領発揮", 1.3), Evaluation("直線巧者", 0.17), Evaluation("ハヤテ一文字", 2), Evaluation("左回り○", 0)],
        main ?? [],
        plan);

    [Fact]
    public void 収益は百SPあたりのバ身かバ身()
    {
        var gains = Select(Plan);

        // 右回り○ 90、本領発揮 180、直線巧者 170。
        Assert.Equal(1.0, gains.Single(g => g.Skill.Name == "右回り○").Gain, 9);
        Assert.Equal(0.722, gains.Single(g => g.Skill.Name == "本領発揮").Gain, 3);
        Assert.Equal(gains.OrderByDescending(g => g.Gain), gains);

        var bashin = Select(Plan with { Metric = GainMetric.Bashin });
        Assert.Equal(["ハヤテ一文字", "本領発揮", "右回り○", "直線巧者", "左回り○"], bashin.Select(g => g.Skill.Name));
    }

    [Fact]
    public void 因子で得られて収益のあるものを狙う()
    {
        Assert.Equal(["右回り○", "本領発揮", "直線巧者"], Select(Plan).Where(g => g.IsTarget).Select(g => g.Skill.Name));
        Assert.Equal(["右回り○", "本領発揮"], Select(Plan with { TargetCount = 2 }).Where(g => g.IsTarget).Select(g => g.Skill.Name));
    }

    [Fact]
    public void 本育成で取れるものは狙わず択一は狙う()
    {
        var gains = Select(Plan, new()
        {
            [Skill("右回り○").Id] = new(AvailabilityKind.Certain, []),
            [Skill("本領発揮").Id] = new(AvailabilityKind.Choice, []),
            [Skill("直線巧者").Id] = new(AvailabilityKind.Uncertain, []),
        });

        Assert.Equal(["本領発揮", "直線巧者"], gains.Where(g => g.IsTarget).Select(g => g.Skill.Name));
    }

    [Fact]
    public void 手で決めたものはそれに従う()
    {
        var plan = Plan with
        {
            TargetCount = 1,
            Overrides = new Dictionary<int, bool>
            {
                [Skill("右回り○").Id] = true,
                [Skill("本領発揮").Id] = false,
                [Skill("ハヤテ一文字").Id] = true,
            },
        };
        var gains = Select(plan, new()
        {
            [Skill("右回り○").Id] = new(AvailabilityKind.Certain, []),
            [Skill("本領発揮").Id] = new(AvailabilityKind.Choice, []),
        });

        // 手で決めたものは、自動で狙う数に入れない。レアは因子で得られないので狙えない。
        Assert.Equal(["右回り○", "直線巧者"], gains.Where(g => g.IsTarget).Select(g => g.Skill.Name));
    }

    [Fact]
    public void 重みは収益の累乗()
    {
        var weights = TargetSelector.GetWeights(Select(Plan), Plan with { Emphasis = 2 });

        Assert.Equal(Math.Pow(1.3 / 1.8, 2), weights[Skill("本領発揮").Id], 9);
        Assert.Equal(3, weights.Count);
    }

    [Fact]
    public void 優先度は重みに掛かる()
    {
        var plain = TargetSelector.GetWeights(Select(Plan), Plan);
        var plan = Plan with
        {
            Priorities = new Dictionary<int, TargetPriority>
            {
                [Skill("直線巧者").Id] = TargetPriority.High,
                [Skill("本領発揮").Id] = TargetPriority.Low,
            },
        };
        var weights = TargetSelector.GetWeights(Select(plan), plan);

        Assert.Equal(plain[Skill("直線巧者").Id] * 3, weights[Skill("直線巧者").Id], 9);
        Assert.Equal(plain[Skill("本領発揮").Id] / 3, weights[Skill("本領発揮").Id], 9);
        Assert.Equal(plain[Skill("右回り○").Id], weights[Skill("右回り○").Id], 9);
    }

    [Fact]
    public async Task 保存して読み込むと同じ内容()
    {
        var store = new PlanStore(FilePath);
        await store.LoadAsync();
        var plan = Plan with
        {
            MainDeck = [30001, 30002],
            FarmDeck = [30003],
            Overrides = new Dictionary<int, bool> { [200012] = true, [200362] = false },
            Priorities = new Dictionary<int, TargetPriority> { [200012] = TargetPriority.High },
            Season = 4,
        };
        var node = new PedigreeNode { Red = new(AptitudeKind.Dirt, 3) };
        for (var i = 0; i < PedigreePath.MaxGeneration; i++)
        {
            node = new() { CharacterCardId = 100101, Parent1 = node, Parent2 = node };
        }

        await store.UpdateAsync(d => d with { Plans = [plan], Blueprints = [new() { Id = Guid.NewGuid(), Name = "図", Root = node }] });
        var loaded = new PlanStore(FilePath);
        await loaded.LoadAsync();

        Assert.Equal(JsonSerializer.Serialize(store.Data), JsonSerializer.Serialize(loaded.Data));
        Assert.Equal(new RedFactor(AptitudeKind.Dirt, 3), PedigreePath.Get(loaded.Data.Blueprints[0].Root, "1212")?.Red);

        await loaded.UpdateAsync(_ => new());
        Assert.True(File.Exists(FilePath + ".bak"));
        Assert.Empty(loaded.Data.Plans);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{ "version": 999 }""")]
    public async Task 読み込めないデータは上書きしない(string text)
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(FilePath, text);
        var store = new PlanStore(FilePath);

        await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.UpdateAsync(d => d));
        Assert.Equal(text, await File.ReadAllTextAsync(FilePath));
    }
}
