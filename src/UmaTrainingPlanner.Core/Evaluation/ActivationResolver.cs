using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Evaluation;

/// <summary>評価するレースの条件。null の項目は、条件を満たすものとして扱う。</summary>
public sealed record RaceContext
{
    public required RunnerProfile Profile { get; init; }

    /// <summary>季節(1 春、2 夏、3 秋、4 冬、5 桜)。</summary>
    public int? Season { get; init; }

    /// <summary>天候(1 晴、2 曇、3 雨、4 雪)。</summary>
    public int? Weather { get; init; }

    public RaceCourse Course => Profile.Course;
}

/// <summary>1 つのパターンが発動しうる範囲。</summary>
/// <param name="Zone">発動しうる区間。空なら発動しない。</param>
/// <param name="RandomZone">中のどこかで発動する区間。無ければ空。</param>
/// <param name="ImmediateZone">条件を満たしていれば、始まるとすぐに発動する区間。無ければ空。</param>
/// <param name="Assumptions">満たすものとして扱った条件の名前。</param>
/// <param name="FollowsOther">同じスキルの別の効果が発動した後に発動するか。</param>
public sealed record ActivationRange(
    ActivationZone Zone, ActivationZone RandomZone, ActivationZone ImmediateZone, IReadOnlyList<string> Assumptions, bool FollowsOther)
{
    /// <summary>区間の中のどこかで発動するか。すぐに発動する条件が先に満たされるなら、どこかでは発動しない。</summary>
    public bool IsRandom => RandomZone.At(0) is { } random && (ImmediateZone.At(0) is not { } immediate || random < immediate);

    /// <summary>コースで満たしうる前提条件。</summary>
    public IReadOnlyList<IReadOnlyList<ConditionTerm>> Preconditions { get; init; } = [];

    /// <summary>コースで満たしうる条件。</summary>
    public IReadOnlyList<IReadOnlyList<ConditionTerm>> Conditions { get; init; } = [];

    public bool CanActivate => !Zone.IsEmpty;

    /// <summary>追い抜きなど、区間の中のいつ起きるか分からないことを待つか。</summary>
    public bool WaitsForEvent { get; init; }

    /// <summary>条件を満たしていても、発動する位置が決まらないか。</summary>
    public bool IsUncertain => IsRandom || WaitsForEvent;

    /// <summary>位置が 1 つに決まらないか。</summary>
    public bool HasVariation => IsRandom || Assumptions.Count > 0;

    /// <summary>発動する位置。指定の位置以降に発動できなければ null。</summary>
    /// <param name="ratio">区間の中の位置。0 が最速、1 が最遅。</param>
    /// <param name="from">この位置以降で発動する。</param>
    public double? GetPosition(double ratio, double from = 0)
    {
        if (!IsRandom)
        {
            return Zone.From(from).At(ratio);
        }

        // どこかで発動する前に、すぐに発動する条件が満たされれば、そこで発動する。
        var random = RandomZone.From(from).At(ratio);
        var immediate = ImmediateZone.From(from).At(0);
        return random is null || immediate < random ? immediate ?? random : random;
    }
}

/// <summary>コースで決まる条件を調べ、スキルが発動しうる区間を求める。</summary>
public sealed class ActivationResolver(RaceContext context)
{
    /// <summary>全開スパートの条件の名前。</summary>
    private const string FullSpeedTerm = "is_run_at_full_speed";

    private readonly RaceCourse _course = context.Course;
    private readonly Lazy<RaceResult> _baseline =
        new(() => RaceSimulator.Run(context.Profile, options: new() { TimeStep = 0.01, SampleInterval = 0.1 }));

    public ActivationRange Resolve(SkillPattern pattern)
    {
        var condition = Resolve(pattern.ParsedCondition);
        var precondition = Resolve(pattern.ParsedPrecondition);

        // 前提条件を満たした後でだけ発動する。
        ActivationZone Limit(ActivationZone zone) =>
            precondition.Zone.At(0) is { } start ? zone.From(start) : ActivationZone.Of([]);

        return new(
            Limit(condition.Zone),
            Limit(condition.RandomZone),
            Limit(condition.ImmediateZone),
            [.. condition.Assumptions.Concat(precondition.Assumptions).Distinct()],
            condition.FollowsOther || precondition.FollowsOther)
        {
            // 前提条件が区間の始まる前に終わっていれば、始まるとすぐに発動する。
            WaitsForEvent = condition.WaitsForEvent
                || (precondition.WaitsForEvent && precondition.Zone.Segments is [.., var last] && last.End > condition.Zone.At(0)),
            Preconditions = precondition.Conditions,
            Conditions = condition.Conditions,
        };
    }

    /// <summary>全開スパートが始まるのを待つか。始まるのは終盤の後なので、ほかのパターンが先に発動する。</summary>
    internal static bool WaitsForFullSpeed(SkillPattern pattern) =>
        pattern.ParsedCondition.Groups.Any(g => g.Any(t => t.Name == FullSpeedTerm));

    /// <summary>
    /// 満たすものとして扱う条件のうち、順位や差のように続く状態か。区間の始まりで満たしていれば、すぐに発動する。
    /// 追い抜き・ブロックなどは、区間の中のいつ起きるか分からない。
    /// </summary>
    private static bool IsState(string name) =>
        name is "order" or "hp_per" or "lastspurt" or "season" or "weather" or "is_tight_track" or "is_badstart" or "is_goodstart"
            or "temptation_count" or "popularity" or "post_number" or "grade" or "is_dirtgrade" or "time" or "fan_count"
            or "same_skill_horse_count" or "succession_skill_count"
        || new[] { "order_rate", "distance_diff_", "running_style_", "random_lot", "is_exist_" }.Any(name.StartsWith);

    private ActivationRange Resolve(SkillCondition condition)
    {
        var whole = ActivationZone.Of([new(0, _course.Distance)]);
        if (condition.Groups.Count == 0)
        {
            return new(whole, ActivationZone.Of([]), whole, [], false);
        }

        List<Segment> randoms = [], events = [], immediates = [];
        var groups = new List<IReadOnlyList<ConditionTerm>>();
        var assumptions = new HashSet<string>();
        var follows = false;
        foreach (var group in condition.Groups)
        {
            var zone = whole;
            var groupAssumptions = new List<string>();
            bool groupRandom = false, groupFollows = false;
            foreach (var term in group)
            {
                var result = Evaluate(term);
                if (result.Segments is { } limit)
                {
                    zone = Intersect(zone, limit);
                }

                groupRandom |= result.IsRandom;
                groupFollows |= term.Name == "is_activate_other_skill_detail";
                if (result.IsAssumed)
                {
                    groupAssumptions.Add(term.Name);
                }
            }

            if (zone.IsEmpty)
            {
                continue;
            }

            (groupRandom ? randoms : groupAssumptions.All(IsState) ? immediates : events).AddRange(zone.Segments);
            groups.Add(group);
            assumptions.UnionWith(groupAssumptions);
            follows |= groupFollows;
        }

        // どこかで発動する条件もあれば、いつ起きるか分からないことも合わせて、どこかで発動するものとする。
        var immediate = ActivationZone.Of(Merge(immediates));
        var unknown = ActivationZone.Of(Merge(randoms.Concat(events)));
        return new(
            ActivationZone.Of(Merge(randoms.Concat(events).Concat(immediates))),
            randoms.Count > 0 ? unknown : ActivationZone.Of([]),
            immediate,
            [.. assumptions],
            follows)
        {
            WaitsForEvent = randoms.Count == 0 && unknown.At(0) is { } start && !(immediate.At(0) <= start),
            Conditions = groups,
        };
    }

    private TermResult Evaluate(ConditionTerm term)
    {
        var course = _course;
        var profile = context.Profile;
        var stats = profile.Condition.Stats;
        return term.Name switch
        {
            // コースと出走条件だけで決まるもの
            "always" => TermResult.Always,
            "track_id" => Fixed(course.TrackId),
            "course_distance" => Fixed(course.Distance),
            "distance_type" => Fixed((int)course.Category + 1),
            "ground_type" => Fixed((int)course.Surface + 1),
            "rotation" => Fixed(course.Turn switch { Turn.Right => 1, Turn.Left => 2, _ => 4 }),
            "is_basis_distance" => Fixed(course.Distance % 400 == 0 ? 1 : 0),
            "is_abroad" => Fixed(course.TrackId >= 10200 ? 1 : 0),
            "is_tight_track" => Known(course.TightCorners is { } tight ? (tight ? 1 : 0) : null),
            "corner_count" => Fixed(course.Corners.Count),
            "ground_condition" => Fixed((int)profile.Ground + 1),
            "season" => Known(context.Season),
            "weather" => Known(context.Weather),
            "running_style" => Fixed(profile.Condition.Strategy switch
            {
                Strategy.Runaway or Strategy.FrontRunner => 1,
                Strategy.PaceChaser => 2,
                Strategy.LateSurger => 3,
                _ => 4,
            }),
            "motivation" => Fixed(5 - (int)profile.Condition.Mood),
            "base_speed" => Fixed(stats.Speed),
            "base_stamina" => Fixed(stats.Stamina),
            "base_power" => Fixed(stats.Power),
            "base_guts" => Fixed(stats.Guts),
            "base_wiz" => Fixed(stats.Wisdom),

            // 位置で決まるもの
            "phase" => Where(Enum.GetValues<RacePhase>(), p => (int)p, course.GetPhase),
            "distance_rate" => Positions(course.Distance * term.Value / 100, isDecreasing: false),
            "remain_distance" => Positions(course.Distance - term.Value, isDecreasing: true),
            "furlong" => Where(Enumerable.Range(0, (course.Distance + 199) / 200), f => f,
                f => new Segment(f * 200, Math.Min((f + 1) * 200, course.Distance))),
            "corner" => Corners(),
            "slope" => Slopes(),
            "is_finalcorner" => FinalCorner(),
            "is_finalcorner_laterhalf" => Flag(LaterHalf(Last(course.Corners))),
            "is_last_straight" or "is_last_straight_onetime" => Flag(Last(course.Straights)),
            "straight_front_type" => Where(course.Straights, StraightType, s => s),
            "is_lastspurt" => Flag([new(course.FinalStart, course.Distance)]),
            "lastspurt" => new([new(course.FinalStart, course.Distance)], IsAssumed: true),
            "phase_firsthalf" => PhasePart(0, 0.5),
            "phase_laterhalf" => PhasePart(0.5, 1),
            "phase_firstquarter" => PhasePart(0, 0.25),
            "accumulatetime" => new([new(PositionAt(term.Value), course.Distance)]),

            // 区間の中のどこかで発動するもの
            "phase_random" => PhasePart(0, 1, random: true),
            "phase_firsthalf_random" => PhasePart(0, 0.5, random: true),
            "phase_laterhalf_random" => PhasePart(0.5, 1, random: true),
            "phase_firstquarter_random" => PhasePart(0, 0.25, random: true),
            "phase_corner_random" => PhasePart(0, 1, random: true, course.Corners),
            "phase_straight_random" => PhasePart(0, 1, random: true, course.Straights),
            "phase_first_half_straight_random" => PhasePart(0, 0.5, random: true, course.Straights),
            "phase_latter_half_straight_random" => PhasePart(0.5, 1, random: true, course.Straights),
            "distance_rate_after_random" => new([new(course.Distance * term.Value / 100, course.Distance)], IsRandom: true),
            "all_corner_random" => Random(course.Corners),
            "corner_random" => Random([.. NumberedCorners().Where(c => c.Number == (int)term.Value).Select(c => c.Segment)]),
            "is_finalcorner_random" => Random(Last(course.Corners)),
            "straight_random" => Random(course.Straights),
            "last_straight_random" => Random(Last(course.Straights)),
            "up_slope_random" => Random([.. course.GetFeature(CourseFeature.Uphill)]),
            "up_slope_random_later_half" => Random([.. ActivationZone.Feature(course, CourseFeature.Uphill)
                .From(course.Distance / 2.0).Segments]),
            "down_slope_random" => Random([.. course.GetFeature(CourseFeature.Downhill)]),
            "run_at_full_speed_random" => _baseline.Value.SpurtReachedPosition is { } reached
                ? new([new(reached, course.Distance)], IsRandom: true)
                : new([]),

            // 全開スパートが始まったとき。スピードが足りなければ、始まらない。
            FullSpeedTerm => profile.FullThrottleAcceleration > 0 && _baseline.Value.FullSpeedPosition is { } full
                ? Flag([new(full, course.Distance)])
                : Flag([]),

            // 同じスキルの別の効果に続くもの。順序は評価の側で扱う。
            "is_activate_other_skill_detail" => TermResult.Always,

            // 掛かりや出遅れをしていないこと
            "temptation_count" or "is_temptation" or "is_badstart" when Compare(0) => TermResult.Always,

            // 他のウマ娘や展開に左右されるもの
            _ => new(null, IsAssumed: true),
        };

        bool Compare(double actual) => SkillConditionMath.Compare(actual, term.Operator, term.Value);

        TermResult Fixed(double actual) => Compare(actual) ? TermResult.Always : TermResult.Never;

        TermResult Known(int? actual) => actual is { } value ? Fixed(value) : new(null, IsAssumed: true);

        TermResult Flag(IReadOnlyList<Segment> segments) =>
            Compare(1) ? new(segments) : new(Complement(segments));

        TermResult Random(IReadOnlyList<Segment> segments) => new(segments, IsRandom: true);

        TermResult Where<T>(IEnumerable<T> items, Func<T, int> number, Func<T, Segment> segment) =>
            new([.. items.Where(i => Compare(number(i))).Select(segment)]);

        // 位置に対して値が増えていく条件。減っていく条件は、比較の向きを逆にして渡す。
        TermResult Positions(double position, bool isDecreasing)
        {
            var comparison = !isDecreasing ? term.Operator : term.Operator switch
            {
                ConditionOperator.Less => ConditionOperator.Greater,
                ConditionOperator.LessOrEqual => ConditionOperator.GreaterOrEqual,
                ConditionOperator.Greater => ConditionOperator.Less,
                ConditionOperator.GreaterOrEqual => ConditionOperator.LessOrEqual,
                var other => other,
            };
            var x = Math.Clamp(position, 0, course.Distance);
            return comparison switch
            {
                ConditionOperator.Equal => new([new(x, Math.Min(x + 1, course.Distance))]),
                ConditionOperator.NotEqual => TermResult.Always,
                ConditionOperator.Less or ConditionOperator.LessOrEqual => new([new(0, x)]),
                _ => new([new(x, course.Distance)]),
            };
        }

        TermResult Corners()
        {
            var segments = NumberedCorners().Where(c => Compare(c.Number)).Select(c => c.Segment);
            return new(Merge(Compare(0) ? segments.Concat(Complement(course.Corners)) : segments));
        }

        TermResult Slopes()
        {
            IEnumerable<Segment> segments = [];
            if (Compare(1))
            {
                segments = segments.Concat(course.GetFeature(CourseFeature.Uphill));
            }

            if (Compare(2))
            {
                segments = segments.Concat(course.GetFeature(CourseFeature.Downhill));
            }

            if (Compare(0))
            {
                segments = segments.Concat(Complement([.. course.Slopes.Select(s => s.Segment)]));
            }

            return new(Merge(segments));
        }

        TermResult FinalCorner() =>
            Last(course.Corners) is [var corner] ? Flag([new(corner.Start, course.Distance)]) : Flag([]);

        TermResult PhasePart(double from, double to, bool random = false, IReadOnlyList<Segment>? within = null)
        {
            var phase = course.GetPhase((RacePhase)(int)term.Value);
            var range = new Segment(phase.Start + phase.Length * from, phase.Start + phase.Length * to);
            return new(within is null ? [range] : ActivationZone.Of(within).Intersect(range).Segments, random);
        }
    }

    /// <summary>コーナーの番号。最後が 4 で、前へ 3、2、1、4 と戻る。</summary>
    private IEnumerable<(int Number, Segment Segment)> NumberedCorners()
    {
        var corners = _course.Corners.OrderBy(c => c.Start).ToArray();
        return corners.Select((c, i) => (4 - (corners.Length - 1 - i) % 4, c));
    }

    /// <summary>直線の種類。1 がスタンド前、2 が向正面。</summary>
    private int StraightType(Segment straight)
    {
        var next = NumberedCorners().Where(c => c.Segment.Start >= straight.Start).Select(c => c.Number).FirstOrDefault();
        return next is 3 or 4 ? 2 : 1;
    }

    private double PositionAt(double seconds)
    {
        foreach (var sample in _baseline.Value.Samples)
        {
            if (sample.Time >= seconds)
            {
                return Math.Max(sample.Position, 0);
            }
        }

        return _course.Distance;
    }

    private Segment[] Complement(IReadOnlyList<Segment> segments)
    {
        var result = new List<Segment>();
        var position = 0.0;
        foreach (var segment in Merge(segments))
        {
            if (segment.Start > position)
            {
                result.Add(new(position, segment.Start));
            }

            position = Math.Max(position, segment.End);
        }

        if (position < _course.Distance)
        {
            result.Add(new(position, _course.Distance));
        }

        return [.. result];
    }

    private static Segment[] Last(IReadOnlyList<Segment> segments) =>
        [.. segments.OrderByDescending(s => s.Start).Take(1)];

    private static Segment[] LaterHalf(IReadOnlyList<Segment> segments) =>
        [.. segments.Select(s => new Segment(s.Start + s.Length / 2, s.End))];

    private static ActivationZone Intersect(ActivationZone zone, IReadOnlyList<Segment> limit) =>
        ActivationZone.Of(Merge(limit.SelectMany(s => zone.Intersect(s).Segments)));

    private static List<Segment> Merge(IEnumerable<Segment> segments)
    {
        var result = new List<Segment>();
        foreach (var segment in segments.Where(s => s.Length > 0).OrderBy(s => s.Start))
        {
            if (result.Count > 0 && segment.Start <= result[^1].End)
            {
                result[^1] = new(result[^1].Start, Math.Max(result[^1].End, segment.End));
            }
            else
            {
                result.Add(segment);
            }
        }

        return result;
    }

    /// <summary>1 つの条件の結果。区間が null なら位置を絞らない。</summary>
    private readonly record struct TermResult(
        IReadOnlyList<Segment>? Segments, bool IsRandom = false, bool IsAssumed = false)
    {
        public static TermResult Always => new(null);

        public static TermResult Never => new([]);
    }
}

/// <summary>条件の比較。</summary>
internal static class SkillConditionMath
{
    public static bool Compare(double actual, ConditionOperator comparison, double expected) => comparison switch
    {
        ConditionOperator.Equal => actual == expected,
        ConditionOperator.NotEqual => actual != expected,
        ConditionOperator.Less => actual < expected,
        ConditionOperator.LessOrEqual => actual <= expected,
        ConditionOperator.Greater => actual > expected,
        _ => actual >= expected,
    };
}
