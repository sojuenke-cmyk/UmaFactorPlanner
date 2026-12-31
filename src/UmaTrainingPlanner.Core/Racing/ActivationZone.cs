namespace UmaTrainingPlanner.Core.Racing;

/// <summary>スキルが発動しうる区間の集まり。離れた区間は、間を除いてつなげて扱う。</summary>
public sealed class ActivationZone
{
    private ActivationZone(IEnumerable<Segment> segments) =>
        Segments = [.. segments.Where(s => s.Length > 0).OrderBy(s => s.Start)];

    public IReadOnlyList<Segment> Segments { get; }

    public bool IsEmpty => Segments.Count == 0;

    public static ActivationZone Of(IEnumerable<Segment> segments) => new(segments);

    /// <summary>地形の区間すべて。</summary>
    public static ActivationZone Feature(RaceCourse course, CourseFeature feature) => new(course.GetFeature(feature));

    /// <summary>n 番目(1 から)の地形。無ければ空。</summary>
    public static ActivationZone Nth(RaceCourse course, CourseFeature feature, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return new(course.GetFeature(feature).OrderBy(s => s.Start).Skip(number - 1).Take(1));
    }

    public static ActivationZone Phase(RaceCourse course, RacePhase phase) => new([course.GetPhase(phase)]);

    public static ActivationZone SecondHalf(RaceCourse course) => new([new(course.Distance / 2.0, course.Distance)]);

    /// <summary>セクション(1〜24)。</summary>
    public static ActivationZone Section(RaceCourse course, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 24);
        return new([new((number - 1) * course.SectionLength, number * course.SectionLength)]);
    }

    /// <summary>最終第 3 コーナー(最後から 2 つ目のコーナー)。</summary>
    public static ActivationZone FinalThirdCorner(RaceCourse course) =>
        new(course.Corners.OrderByDescending(c => c.Start).Skip(1).Take(1));

    public static ActivationZone FinalCorner(RaceCourse course) =>
        new(course.Corners.OrderByDescending(c => c.Start).Take(1));

    public static ActivationZone FinalStraight(RaceCourse course) =>
        new(course.Straights.OrderByDescending(s => s.Start).Take(1));

    /// <summary>終盤以降のコーナー。</summary>
    public static ActivationZone LateCorners(RaceCourse course) =>
        Feature(course, CourseFeature.Corner).From(course.FinalStart);

    /// <summary>終盤以降の直線。</summary>
    public static ActivationZone LateStraights(RaceCourse course) =>
        Feature(course, CourseFeature.Straight).From(course.FinalStart);

    /// <summary>指定の範囲と重なる部分だけにする。</summary>
    public ActivationZone Intersect(Segment range) =>
        new(Segments.Select(s => new Segment(Math.Max(s.Start, range.Start), Math.Min(s.End, range.End))));

    /// <summary>指定の位置以降だけにする(「以降の直線」などの最速発動)。</summary>
    public ActivationZone From(double position) => Intersect(new(position, double.PositiveInfinity));

    /// <summary>区間内の位置。0 が最速、1 が最遅。区間が無ければ null。</summary>
    public double? At(double ratio)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ratio, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ratio, 1);
        if (IsEmpty)
        {
            return null;
        }

        var rest = Segments.Sum(s => s.Length) * ratio;
        foreach (var segment in Segments)
        {
            if (rest < segment.Length)
            {
                return segment.Start + rest;
            }

            rest -= segment.Length;
        }

        return Segments[^1].End;
    }
}
