using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core.Succession;

/// <summary>継承元の枠。</summary>
public enum LegacySlot { Parent1, Grandparent11, Grandparent12, Parent2, Grandparent21, Grandparent22 }

/// <summary>選べない組み合わせ。</summary>
public enum PedigreeProblem
{
    /// <summary>親が育成ウマ娘と同じ。</summary>
    ParentIsTrainee,

    /// <summary>親同士が同じ。</summary>
    SameParents,

    /// <summary>祖父母が、その子である親と同じ。</summary>
    GrandparentIsParent,

    /// <summary>同じ親の祖父母同士が同じ。</summary>
    SameGrandparents,
}

/// <summary>遺伝子の見込み。</summary>
public enum GeneOutlook
{
    /// <summary>付かない。</summary>
    None,

    /// <summary>付くことがある。</summary>
    Chance,

    /// <summary>必ず付く。</summary>
    Certain,
}

/// <summary>ある適性の、継承元 6 人の赤因子の星の合計と遺伝子の見込み。</summary>
public sealed record GeneForecast(AptitudeKind Kind, int Stars, GeneOutlook Outlook);

/// <summary>開始時の適性。</summary>
/// <param name="Stars">継承元 6 人の赤因子の星の合計。</param>
public sealed record StartAptitude(AptitudeKind Kind, Aptitude Base, int Stars, Aptitude Result);

/// <summary>因子の発動元。</summary>
/// <param name="Affinity">その継承元の個別の相性。</param>
/// <param name="Rate">1 回の継承での発動率(0〜1)。</param>
public sealed record FactorSource(LegacySlot Slot, int Stars, int Affinity, double Rate);

/// <summary>育成中の継承での、ある因子の発動。</summary>
/// <param name="EventRate">1 回の継承で 1 つ以上発動する確率。</param>
/// <param name="CareerRate">育成中のすべての継承で 1 つ以上発動する確率。</param>
/// <param name="ExpectedCount">育成中に発動する数の期待値。</param>
public sealed record FactorActivation(
    FactorDefinition Factor, IReadOnlyList<FactorSource> Sources, double EventRate, double CareerRate, double ExpectedCount);

/// <summary>継承の計算結果。</summary>
public sealed record InheritanceResult
{
    public required IReadOnlyList<PedigreeProblem> Problems { get; init; }

    public required AffinityResult Affinity { get; init; }

    /// <summary>開始時に上がる基礎能力。</summary>
    public required IReadOnlyDictionary<StatKind, int> StartStats { get; init; }

    /// <summary>開始時に上がる基礎能力の上限。</summary>
    public required IReadOnlyDictionary<StatKind, int> StartStatLimits { get; init; }

    public required IReadOnlyList<StartAptitude> StartAptitudes { get; init; }

    /// <summary>開始時に得る継承固有スキル(親 2 人の緑因子)。</summary>
    public required IReadOnlyList<int> StartSkillIds { get; init; }

    public required IReadOnlyList<FactorActivation> Activations { get; init; }
}
