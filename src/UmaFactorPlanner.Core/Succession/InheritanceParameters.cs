using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.Core.Succession;

/// <summary>継承の数値。有志の検証値で、公式の裏付けはない。星ごとの値は星 1 から順に並ぶ。</summary>
public sealed record InheritanceParameters
{
    /// <summary>開始時に青因子 1 つで上がる基礎能力。</summary>
    public required IReadOnlyList<int> StartStat { get; init; }

    /// <summary>開始時に青因子 1 つで上がる基礎能力の上限。</summary>
    public required IReadOnlyList<int> StartStatLimit { get; init; }

    /// <summary>開始時に適性が 1 段階ずつ上がる、赤因子の星の合計。</summary>
    public required IReadOnlyList<int> StartAptitudeStars { get; init; }

    /// <summary>育成中の継承の回数。</summary>
    public required int EventCount { get; init; }

    /// <summary>育成中の継承での、相性 0 のときの発動率。</summary>
    public required IReadOnlyDictionary<FactorCategory, double[]> Rates { get; init; }

    /// <summary>1 回の継承で発動する数の上限。無い種類は上限なし。</summary>
    public required IReadOnlyDictionary<FactorCategory, int> EventLimits { get; init; }

    /// <summary>遺伝子が付くことがある、継承元 6 人の赤因子の星の合計。</summary>
    public required int GeneChanceStars { get; init; }

    /// <summary>遺伝子が必ず付く、継承元 6 人の赤因子の星の合計。</summary>
    public required int GeneCertainStars { get; init; }

    /// <summary>同梱データを読み込む。</summary>
    public static InheritanceParameters LoadDefault() =>
        CoreJson.ReadEmbedded<InheritanceParameters>("inheritance.json");

    /// <summary>1 回の継承での発動率(0〜1)。</summary>
    /// <param name="affinity">その継承元の個別の相性。</param>
    public double GetRate(FactorCategory category, int stars, int affinity) =>
        Math.Min(1, Rates[category][stars - 1] * (100 + affinity) / 100);
}
