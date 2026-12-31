using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core.Planning;

/// <summary>スキルの収益の測り方。</summary>
public enum GainMetric
{
    /// <summary>必要スキルポイント 100 あたりのバ身。</summary>
    PerSkillPoint,

    /// <summary>バ身。</summary>
    Bashin,
}

/// <summary>狙うスキルの優先度。</summary>
public enum TargetPriority
{
    Low,
    Middle,
    High,
}

/// <summary>因子周回の計画。レースの条件、本育成の編成、因子周回の編成。</summary>
public sealed record FactorPlan
{
    /// <summary>編成の枚数。</summary>
    public const int DeckSize = 6;

    /// <summary>固有スキルの Lv の上限。</summary>
    public const int MaxUniqueLevel = 6;

    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required int CourseId { get; init; }

    public GroundCondition Ground { get; init; } = GroundCondition.Firm;

    /// <summary>季節(1 春、2 夏、3 秋、4 冬、5 桜)。決めなければ null。</summary>
    public int? Season { get; init; }

    /// <summary>天候(1 晴、2 曇、3 雨、4 雪)。決めなければ null。</summary>
    public int? Weather { get; init; }

    public Strategy Strategy { get; init; } = Strategy.PaceChaser;

    public RunnerStats Stats { get; init; } = new(1600, 1200, 1200, 1200, 1200);

    public Aptitude DistanceAptitude { get; init; } = Aptitude.S;

    public Aptitude SurfaceAptitude { get; init; } = Aptitude.A;

    public Mood Mood { get; init; } = Mood.Great;

    /// <summary>本育成のウマ娘。決めなければ null。</summary>
    public int? CharacterCardId { get; init; }

    /// <summary>本育成のウマ娘の固有スキルの Lv。</summary>
    public int UniqueLevel { get; init; } = MaxUniqueLevel;

    /// <summary>本育成の育成シナリオ。決めなければ null。</summary>
    public int? MainScenarioId { get; init; }

    /// <summary>因子周回の育成シナリオ。決めなければ null。</summary>
    public int? FarmScenarioId { get; init; }

    /// <summary>本育成のサポートカード。</summary>
    public IReadOnlyList<int> MainDeck { get; init; } = [];

    /// <summary>因子周回のサポートカード。</summary>
    public IReadOnlyList<int> FarmDeck { get; init; } = [];

    public GainMetric Metric { get; init; } = GainMetric.Bashin;

    /// <summary>重みの強さ。収益をこの数だけ累乗する。</summary>
    public double Emphasis { get; init; } = 1;

    /// <summary>狙うスキルの数。収益の高い順に、この数までを自動で狙う。0 なら、手で選んだものだけを狙う。</summary>
    public int TargetCount { get; init; }

    /// <summary>手で決めたスキル。true なら狙い、false なら除く。</summary>
    public IReadOnlyDictionary<int, bool> Overrides { get; init; } = new Dictionary<int, bool>();

    /// <summary>狙うスキルの優先度。無いものは <see cref="TargetPriority.Middle"/> とする。狙わない間も残す。</summary>
    public IReadOnlyDictionary<int, TargetPriority> Priorities { get; init; } = new Dictionary<int, TargetPriority>();

    /// <summary>評価の条件を作る。</summary>
    public RaceContext CreateContext(CourseCatalog courses) => new()
    {
        Profile = RunnerProfile.Create(
            new()
            {
                Stats = Stats,
                DistanceAptitude = DistanceAptitude,
                SurfaceAptitude = SurfaceAptitude,
                Mood = Mood,
                Strategy = Strategy,
            },
            courses.Get(CourseId),
            Ground),
        Season = Season,
        Weather = Weather,
    };
}
