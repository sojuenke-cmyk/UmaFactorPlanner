using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Core.Farming;

/// <summary>狙う白因子。</summary>
/// <param name="Grade">スキル因子なら、育成で取るスキルの状態。</param>
public sealed record WhiteTarget(int FactorId, int MinStars = 1, SkillGrade Grade = SkillGrade.Normal);

/// <summary>周回で狙う因子。決めていない色は何でもよい。</summary>
public sealed record FarmingGoal
{
    /// <summary>狙う青因子。どれか 1 つが付けばよい。空なら種類を問わない。</summary>
    public IReadOnlyList<StatKind> Blues { get; init; } = [];

    /// <summary>青因子の星。0 なら問わない。</summary>
    public int BlueMinStars { get; init; }

    /// <summary>狙う赤因子。どれか 1 つが付けばよい。空なら種類を問わない。</summary>
    public IReadOnlyList<AptitudeKind> Reds { get; init; } = [];

    /// <summary>赤因子の星。0 なら問わない。</summary>
    public int RedMinStars { get; init; }

    /// <summary>緑因子の星。0 なら問わない。</summary>
    public int GreenMinStars { get; init; }

    /// <summary>必ず欲しい白因子。</summary>
    public IReadOnlyList<WhiteTarget> RequiredWhites { get; init; } = [];

    /// <summary>このうち <see cref="OptionalWhiteCount"/> 個以上欲しい白因子。</summary>
    public IReadOnlyList<WhiteTarget> OptionalWhites { get; init; } = [];

    public int OptionalWhiteCount { get; init; }

    /// <summary>付いた因子が目標を満たすか。</summary>
    public bool IsAchieved(IReadOnlyCollection<Factor> factors)
    {
        return Matches(FactorCategory.Blue, [.. Blues.Select(b => (int)b + 1)], BlueMinStars)
            && Matches(FactorCategory.Red, [.. Reds.Select(r => (int)r)], RedMinStars)
            && Matches(FactorCategory.Green, [], GreenMinStars)
            && RequiredWhites.All(Has)
            && OptionalWhites.Count(Has) >= OptionalWhiteCount;

        bool Has(WhiteTarget target) =>
            factors.Any(f => f.Definition.Id == target.FactorId && f.Stars >= target.MinStars);

        bool Matches(FactorCategory category, int[] ids, int minStars) =>
            (ids.Length == 0 && minStars == 0) || factors.Any(f =>
                f.Definition.Category == category
                && (ids.Length == 0 || ids.Contains(f.Definition.Id))
                && f.Stars >= minStars);
    }
}

/// <summary>育成終了時の想定。</summary>
public sealed record FarmingConditions
{
    /// <summary>育成終了時の基礎能力。無いものは 0 とする。</summary>
    public IReadOnlyDictionary<StatKind, int> Stats { get; init; } = new Dictionary<StatKind, int>();

    /// <summary>育成終了時に A 以上の適性。</summary>
    public IReadOnlyList<AptitudeKind> HighAptitudes { get; init; } = [];

    /// <summary>評価点。</summary>
    public int Score { get; init; }

    /// <summary>緑因子が付くか(才能開花で星 3 以上)。</summary>
    public bool HasGreen { get; init; } = true;

    /// <summary>因子指定で決める青因子。</summary>
    public StatKind? DesignatedBlue { get; init; }

    /// <summary>因子指定で決める赤因子。青と同時には指定できない。</summary>
    public AptitudeKind? DesignatedRed { get; init; }

    /// <summary>1 周で再獲得を行う回数の上限。</summary>
    public int MaxRedraws { get; init; }
}

/// <summary>周回の計画。</summary>
public sealed record FarmingPlan
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    /// <summary>育成ウマ娘を根とする因子設計図。</summary>
    public required PedigreeNode Pedigree { get; init; }

    public required FarmingGoal Goal { get; init; }

    public required FarmingConditions Conditions { get; init; }
}
