namespace UmaFactorPlanner.Core.Farming;

/// <summary>スキル因子の元になるスキルの状態。</summary>
public enum SkillGrade
{
    /// <summary>通常。スキル以外の白因子もこれを使う。</summary>
    Normal,

    /// <summary>◎。</summary>
    DoubleCircle,

    /// <summary>金(レア)。</summary>
    Gold,
}

/// <summary>ある値以上のときの星の確率。</summary>
/// <param name="Min">この値以上で使う。</param>
/// <param name="Rates">星 1〜3 の確率。</param>
public sealed record StarRates(int Min, IReadOnlyList<double> Rates);

/// <summary>因子の獲得率。有志の検証値で、公式の裏付けはない。</summary>
public sealed record FarmingParameters
{
    /// <summary>青因子の星。基礎能力の値で決まる。</summary>
    public required IReadOnlyList<StarRates> BlueStars { get; init; }

    /// <summary>赤因子の星。</summary>
    public required IReadOnlyList<double> RedStars { get; init; }

    /// <summary>緑因子と白因子の星。評価点で決まる。</summary>
    public required IReadOnlyList<StarRates> RankStars { get; init; }

    /// <summary>遺伝子の星。対応する適性が A 以上のときの値。</summary>
    public required IReadOnlyList<double> GeneStars { get; init; }

    /// <summary>白因子の、継承元が 1 人も持たないときの獲得率。</summary>
    public required IReadOnlyDictionary<SkillGrade, double> WhiteRates { get; init; }

    /// <summary>白因子を持つ継承元 1 人ごとに掛かる倍率。</summary>
    public required double WhiteHolderFactor { get; init; }

    /// <summary>遺伝子が付くことがあるときの獲得率。</summary>
    public required double GeneChance { get; init; }

    /// <summary>同梱データを読み込む。</summary>
    public static FarmingParameters LoadDefault() => CoreJson.ReadEmbedded<FarmingParameters>("farming.json");

    /// <summary>白因子の獲得率(0〜1)。</summary>
    /// <param name="holders">同じ因子を持つ継承元の人数。</param>
    public double GetWhiteRate(SkillGrade grade, int holders) =>
        Math.Min(1, WhiteRates[grade] * Math.Pow(WhiteHolderFactor, holders));

    /// <summary>青因子の星が指定以上になる確率。</summary>
    public double GetBlueStarRate(int stat, int minStars) => AtLeast(Find(BlueStars, stat), minStars);

    public double GetRedStarRate(int minStars) => AtLeast(RedStars, minStars);

    /// <summary>緑因子と白因子の星が指定以上になる確率。</summary>
    public double GetRankStarRate(int score, int minStars) => AtLeast(Find(RankStars, score), minStars);

    public double GetGeneStarRate(int minStars) => AtLeast(GeneStars, minStars);

    private static IReadOnlyList<double> Find(IReadOnlyList<StarRates> table, int value) =>
        table.Last(r => value >= r.Min).Rates;

    private static double AtLeast(IReadOnlyList<double> rates, int minStars)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minStars, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minStars, 3);
        return rates.Skip(minStars - 1).Sum();
    }
}
