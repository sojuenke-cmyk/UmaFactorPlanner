using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Core.Farming;

/// <summary>白因子 1 つの獲得率。</summary>
/// <param name="Rate">星の条件も含む、1 回の獲得で付く確率。</param>
/// <param name="Holders">同じ因子を持つ継承元の人数。</param>
/// <param name="IsAssumed">獲得率が未確認で、通常の白因子と同じと仮定したか。</param>
public sealed record WhiteEstimate(WhiteTarget Target, FactorDefinition Factor, double Rate, int Holders, bool IsAssumed);

/// <summary>周回の見込み。確率は 0〜1。</summary>
public sealed record FarmingEstimate
{
    public required double BlueRate { get; init; }

    public required double RedRate { get; init; }

    public required double GreenRate { get; init; }

    public required IReadOnlyList<WhiteEstimate> RequiredWhites { get; init; }

    public required IReadOnlyList<WhiteEstimate> OptionalWhites { get; init; }

    /// <summary>選択の白因子が必要な数だけ付く確率。</summary>
    public required double OptionalRate { get; init; }

    public required int MaxRedraws { get; init; }

    /// <summary>1 回の獲得で目標を満たす確率。</summary>
    public double DrawRate =>
        BlueRate * RedRate * GreenRate * RequiredWhites.Aggregate(1.0, (p, w) => p * w.Rate) * OptionalRate;

    /// <summary>再獲得を含め、1 周で目標を満たす確率。</summary>
    public double RunRate => GetRunRate(MaxRedraws);

    /// <summary>目標を満たすまでの周回数の期待値。満たせないなら無限大。</summary>
    public double ExpectedRuns => 1 / RunRate;

    /// <summary>1 周で行う再獲得の期待値。目標を満たしたらやめる。</summary>
    public double ExpectedRedraws => Enumerable.Range(1, MaxRedraws).Sum(n => Math.Pow(1 - DrawRate, n));

    /// <summary>再獲得の上限を変えたときの、1 周で目標を満たす確率。</summary>
    public double GetRunRate(int maxRedraws) => 1 - Math.Pow(1 - DrawRate, maxRedraws + 1);

    /// <summary>指定の確率で目標を満たすのに要る周回数。満たせないなら null。</summary>
    public int? GetRuns(double probability)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(probability, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(probability, 1);
        return RunRate switch
        {
            <= 0 => null,
            >= 1 => 1,
            var rate => (int)Math.Ceiling(Math.Log(1 - probability) / Math.Log(1 - rate)),
        };
    }
}

/// <summary>1 周で狙いの因子が揃う確率を計算する。再獲得は、すべての因子を引き直すものとする。</summary>
public sealed class FarmingCalculator(
    FactorCatalog factors, InheritanceCalculator inheritance, FarmingParameters parameters)
{
    public FarmingEstimate Calculate(FarmingPlan plan) => Calculate(plan.Goal, plan.Conditions, plan.Pedigree);

    public FarmingEstimate Calculate(FarmingGoal goal, FarmingConditions conditions, PedigreeNode pedigree)
    {
        if (conditions is { DesignatedBlue: not null, DesignatedRed: not null })
        {
            throw new ArgumentException("青因子と赤因子は同時に指定できません。", nameof(conditions));
        }

        var genes = inheritance.GetGeneForecasts(pedigree).ToDictionary(g => g.Kind);
        var optional = goal.OptionalWhites.Select(Estimate).ToArray();

        return new()
        {
            BlueRate = GetBlueRate(goal, conditions),
            RedRate = GetRedRate(goal, conditions),
            GreenRate = goal.GreenMinStars == 0 ? 1
                : conditions.HasGreen ? parameters.GetRankStarRate(conditions.Score, goal.GreenMinStars)
                : 0,
            RequiredWhites = [.. goal.RequiredWhites.Select(Estimate)],
            OptionalWhites = optional,
            OptionalRate = Probability.CountDistribution(optional.Select(w => w.Rate)).Skip(goal.OptionalWhiteCount).Sum(),
            MaxRedraws = conditions.MaxRedraws,
        };

        WhiteEstimate Estimate(WhiteTarget target) => EstimateWhite(target, conditions, pedigree, genes);
    }

    private double GetBlueRate(FarmingGoal goal, FarmingConditions conditions)
    {
        if (goal.Blues.Count == 0 && goal.BlueMinStars == 0)
        {
            return 1;
        }

        var all = Enum.GetValues<StatKind>();
        var candidates = conditions.DesignatedBlue is { } designated ? [designated] : all;
        return candidates
            .Where(k => goal.Blues.Count == 0 || goal.Blues.Contains(k))
            .Sum(k => parameters.GetBlueStarRate(conditions.Stats.GetValueOrDefault(k), Math.Max(1, goal.BlueMinStars)))
            / candidates.Length;
    }

    private double GetRedRate(FarmingGoal goal, FarmingConditions conditions)
    {
        if (goal.Reds.Count == 0 && goal.RedMinStars == 0)
        {
            return 1;
        }

        // 指定できるのも A 以上の適性だけ。
        var candidates = conditions.HighAptitudes.Distinct()
            .Where(k => conditions.DesignatedRed is null || k == conditions.DesignatedRed)
            .ToArray();
        return candidates.Length == 0
            ? 0
            : (double)candidates.Count(k => goal.Reds.Count == 0 || goal.Reds.Contains(k)) / candidates.Length
                * parameters.GetRedStarRate(Math.Max(1, goal.RedMinStars));
    }

    private WhiteEstimate EstimateWhite(
        WhiteTarget target, FarmingConditions conditions, PedigreeNode pedigree,
        Dictionary<AptitudeKind, GeneForecast> genes)
    {
        var factor = factors.Get(target.FactorId);
        if (factor.Color != FactorColor.White)
        {
            throw new ArgumentException($"{factor.Name} は白因子ではありません。", nameof(target));
        }

        var holders = pedigree.GetLegacies().Count(x => x.Node.Factors.Any(f => f.Definition.Id == factor.Id));
        if (factor.Category == FactorCategory.Gene)
        {
            // 遺伝子は、継承元が同じ遺伝子を持っていても獲得率が上がらない。
            var chance = genes[(AptitudeKind)factor.RedFactorId!.Value].Outlook switch
            {
                GeneOutlook.Certain => 1,
                GeneOutlook.Chance => parameters.GeneChance,
                _ => 0,
            };
            return new(target, factor, chance * parameters.GetGeneStarRate(target.MinStars), holders, false);
        }

        var grade = factor.Category == FactorCategory.Skill ? target.Grade : SkillGrade.Normal;
        return new(
            target,
            factor,
            parameters.GetWhiteRate(grade, holders) * parameters.GetRankStarRate(conditions.Score, target.MinStars),
            holders,
            factor.Category is FactorCategory.Awakening or FactorCategory.Other);
    }
}
