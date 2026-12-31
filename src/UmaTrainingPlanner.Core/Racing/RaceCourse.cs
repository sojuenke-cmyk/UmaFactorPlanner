namespace UmaTrainingPlanner.Core.Racing;

/// <summary>コース上の区間(m)。</summary>
public readonly record struct Segment(double Start, double End)
{
    public double Length => End - Start;

    public bool Contains(double position) => Start <= position && position < End;
}

/// <summary>坂。勾配(%)は上りが正、下りが負。</summary>
public readonly record struct Slope(double Start, double End, double Grade)
{
    public Segment Segment => new(Start, End);
}

/// <summary>レースコース。位置はスタートを 0 とした距離(m)。</summary>
public sealed record RaceCourse
{
    public required int Id { get; init; }

    /// <summary>スキルの条件 track_id と対応する競馬場の ID。</summary>
    public required int TrackId { get; init; }

    public required string Track { get; init; }

    public required Surface Surface { get; init; }

    public required int Distance { get; init; }

    /// <summary>内・外などの区別。無ければ null。</summary>
    public string? Layout { get; init; }

    public required Turn Turn { get; init; }

    /// <summary>コース補正の対象になる能力。</summary>
    public IReadOnlyList<StatKind> StatBonuses { get; init; } = [];

    public IReadOnlyList<Segment> Corners { get; init; } = [];

    public IReadOnlyList<Segment> Straights { get; init; } = [];

    public IReadOnlyList<Slope> Slopes { get; init; } = [];

    /// <summary>スタート前の助走(m)。</summary>
    public double RunUp { get; init; }

    /// <summary>小回りか。情報源が食い違うコースは null。</summary>
    public bool? TightCorners { get; init; }

    /// <summary>データの裏付けが取れているか。</summary>
    public bool IsVerified { get; init; } = true;

    public string Name => Track + ShortName;

    /// <summary>レース場を除いた名前。</summary>
    public string ShortName =>
        $"{(Surface == Surface.Turf ? "芝" : "ダート")}{Distance}m{(Layout is null ? "" : $"({Layout})")}";

    public DistanceCategory Category => Distance switch
    {
        <= 1400 => DistanceCategory.Sprint,
        <= 1800 => DistanceCategory.Mile,
        <= 2400 => DistanceCategory.Medium,
        _ => DistanceCategory.Long,
    };

    public double MiddleStart => Distance / 6.0;

    public double FinalStart => Distance * 2 / 3.0;

    public double LastSpurtStart => Distance * 5 / 6.0;

    /// <summary>1/24 セクションの長さ。</summary>
    public double SectionLength => Distance / 24.0;

    public Segment GetPhase(RacePhase phase) => phase switch
    {
        RacePhase.Opening => new(0, MiddleStart),
        RacePhase.Middle => new(MiddleStart, FinalStart),
        RacePhase.Final => new(FinalStart, LastSpurtStart),
        RacePhase.LastSpurt => new(LastSpurtStart, Distance),
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    public RacePhase GetPhaseAt(double position) =>
        position < MiddleStart ? RacePhase.Opening
        : position < FinalStart ? RacePhase.Middle
        : position < LastSpurtStart ? RacePhase.Final
        : RacePhase.LastSpurt;

    public IEnumerable<Segment> GetFeature(CourseFeature feature) => feature switch
    {
        CourseFeature.Corner => Corners,
        CourseFeature.Straight => Straights,
        CourseFeature.Uphill => Slopes.Where(s => s.Grade > 0).Select(s => s.Segment),
        CourseFeature.Downhill => Slopes.Where(s => s.Grade < 0).Select(s => s.Segment),
        _ => throw new ArgumentOutOfRangeException(nameof(feature)),
    };

    /// <summary>その位置の上り勾配(%)。上りでなければ 0。</summary>
    public double GetUphillGrade(double position)
    {
        foreach (var slope in Slopes)
        {
            if (slope.Grade > 0 && slope.Segment.Contains(position))
            {
                return slope.Grade;
            }
        }

        return 0;
    }
}
