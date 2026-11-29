using UmaFactorPlanner.Core.Decks;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Core.Planning;

/// <summary>評価したスキルの収益と、因子周回で狙うか。</summary>
public sealed record SkillGain
{
    public required SkillEvaluation Evaluation { get; init; }

    /// <summary>必要スキルポイント。分からなければ null。</summary>
    public required int? SkillPoint { get; init; }

    /// <summary>必要スキルポイント 100 あたりのバ身。</summary>
    public required double PerSkillPoint { get; init; }

    /// <summary>収益。</summary>
    public required double Gain { get; init; }

    /// <summary>白因子で得られるか。</summary>
    public required bool HasFactor { get; init; }

    /// <summary>本育成での取得。</summary>
    public required SkillAvailability Main { get; init; }

    /// <summary>手で決めたか。決めていなければ null。</summary>
    public required bool? Override { get; init; }

    /// <summary>因子周回で狙うか。</summary>
    public required bool IsTarget { get; init; }

    public Skill Skill => Evaluation.Skill;
}

/// <summary>本育成で取得できないスキルから、因子周回で狙うスキルを決める。</summary>
public sealed class TargetSelector(FactorCatalog factors)
{
    /// <summary>
    /// 収益の高い順に並べ、狙うスキルを決める。本育成で確かに取得できるスキルは狙わない。
    /// 択一や結果しだいのスキルは狙う。手で決めたものは、それに従う。
    /// </summary>
    public IReadOnlyList<SkillGain> Select(
        IEnumerable<SkillEvaluation> evaluations, IReadOnlyDictionary<int, SkillAvailability> main, FactorPlan plan)
    {
        var rows = evaluations.Select(e => Create(e, main, plan)).OrderByDescending(r => r.Gain).ToArray();
        var automatic = rows
            .Where(r => r is { HasFactor: true, Gain: > 0, Override: null, Main.Kind: not AvailabilityKind.Certain })
            .Take(plan.TargetCount)
            .Select(r => r.Skill.Id)
            .ToHashSet();
        return [.. rows.Select(r => r with { IsTarget = r.HasFactor && (r.Override ?? automatic.Contains(r.Skill.Id)) })];
    }

    /// <summary>
    /// 狙うスキルの重み。収益の高いものほど大きい。
    /// 回復や妨害など収益の無いものは、収益のあるものの最小の重みにする。収益のあるものが無ければ 1 にする。
    /// </summary>
    public static IReadOnlyDictionary<int, double> GetWeights(IEnumerable<SkillGain> gains, FactorPlan plan)
    {
        var targets = gains.Where(g => g.IsTarget).ToArray();
        var minimum = targets.Where(g => g.Gain > 0).Select(GetWeight).DefaultIfEmpty(1).Min();
        return targets.ToDictionary(g => g.Skill.Id, g => g.Gain > 0 ? GetWeight(g) : minimum);

        double GetWeight(SkillGain gain) => Math.Pow(gain.Gain, plan.Emphasis);
    }

    private SkillGain Create(
        SkillEvaluation evaluation, IReadOnlyDictionary<int, SkillAvailability> main, FactorPlan plan)
    {
        var skill = evaluation.Skill;
        var bashin = evaluation.Bashin.Average;
        var perPoint = skill.NeedSkillPoint is > 0 and var point ? bashin / point * 100 : 0;
        return new()
        {
            Evaluation = evaluation,
            SkillPoint = skill.NeedSkillPoint,
            PerSkillPoint = perPoint,
            Gain = plan.Metric == GainMetric.Bashin ? bashin : perPoint,
            HasFactor = skill.Form == SkillForm.Common && factors.GetBySkill(skill.Id).Any(),
            Main = main.GetValueOrDefault(skill.Id) ?? SkillAvailability.None,
            Override = plan.Overrides.TryGetValue(skill.Id, out var value) ? value : null,
            IsTarget = false,
        };
    }
}
