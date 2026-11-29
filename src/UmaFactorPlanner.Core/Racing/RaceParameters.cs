namespace UmaFactorPlanner.Core.Racing;

/// <summary>賢さ依存のスキル補正の区間。From は 1200 を超えた量。</summary>
public sealed record WisdomBand(double From, double Rate, double Unit);

/// <summary>しきい値以上のときに使う値。</summary>
public sealed record Threshold(double From, double Value);

/// <summary>固有スキルの Lv 別倍率(添字 0 が Lv1)。</summary>
public sealed record UniqueLevelScale(double[] TargetSpeed, double[] Acceleration, double[] CurrentSpeed);

/// <summary>計算に使う係数表。有志の検証値を含むため、データとして差し替えられる。</summary>
public sealed record RaceParameters
{
    private static readonly Lazy<RaceParameters> DefaultValue =
        new(() => CoreJson.ReadEmbedded<RaceParameters>("race-parameters.json"));

    public static RaceParameters Default => DefaultValue.Value;

    /// <summary>脚質ごとの速度係数(序盤・中盤・終盤)。</summary>
    public required Dictionary<Strategy, double[]> StrategySpeed { get; init; }

    /// <summary>脚質ごとの加速係数(序盤・中盤・終盤)。</summary>
    public required Dictionary<Strategy, double[]> StrategyAcceleration { get; init; }

    public required Dictionary<Strategy, double> StrategyHp { get; init; }

    public required Dictionary<Aptitude, double> DistanceSpeed { get; init; }

    public required Dictionary<Aptitude, double> DistanceAcceleration { get; init; }

    public required Dictionary<Aptitude, double> SurfaceAcceleration { get; init; }

    public required Dictionary<Mood, double> MoodFactor { get; init; }

    public required Dictionary<Surface, Dictionary<GroundCondition, double>> GroundSpeed { get; init; }

    public required Dictionary<Surface, Dictionary<GroundCondition, double>> GroundPower { get; init; }

    public required Dictionary<Surface, Dictionary<GroundCondition, double>> GroundHp { get; init; }

    /// <summary>位置取り争い中の HP 消費係数。</summary>
    public required Dictionary<Strategy, double> LeadCompetitionHp { get; init; }

    /// <summary>位置取り争いと掛かりが重なったときの HP 消費係数。</summary>
    public required Dictionary<Strategy, double> RushedLeadCompetitionHp { get; init; }

    public required double RushedHp { get; init; }

    public required double PaceDownHp { get; init; }

    public required Dictionary<Strategy, double> SecureLead { get; init; }

    public required Dictionary<Strategy, double> SecureLeadSolo { get; init; }

    public required Dictionary<Strategy, double> PositionAdjustment { get; init; }

    public required Dictionary<Strategy, double> PositionAdjustmentSolo { get; init; }

    public required WisdomBand[] WisdomBands { get; init; }

    /// <summary>脚質ごとの賢さ依存スキル補正(序盤・中盤・終盤・最終盤)。</summary>
    public required Dictionary<Strategy, double[]> WisdomPhaseRate { get; init; }

    public required UniqueLevelScale UniqueLevel { get; init; }

    /// <summary>スタミナ勝負の距離係数。</summary>
    public required Threshold[] StaminaBattle { get; init; }

    public required double MinimumSkillActivationRate { get; init; }
}
