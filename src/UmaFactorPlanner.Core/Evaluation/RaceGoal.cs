using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core.Evaluation;

/// <summary>目標のレースと、走るウマ娘の想定。</summary>
public sealed record RaceGoal
{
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

    public Aptitude DistanceAptitude { get; init; } = Aptitude.A;

    public Aptitude SurfaceAptitude { get; init; } = Aptitude.A;

    public Mood Mood { get; init; } = Mood.Great;

    /// <summary>走る育成ウマ娘。固有と進化の評価に使う。決めなければ null。</summary>
    public int? CharacterCardId { get; init; }

    /// <summary>固有スキルの Lv(1〜6)。</summary>
    public int UniqueLevel { get; init; } = 6;

    /// <summary>欲しい因子(緑と白)。</summary>
    public IReadOnlyList<int> WantedFactorIds { get; init; } = [];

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
