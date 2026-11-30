using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Core.Evaluation;

/// <summary>バ身の幅。</summary>
/// <param name="Earliest">最も早く発動したとき。</param>
/// <param name="Average">区間の中で均等に発動したときの平均。</param>
/// <param name="Latest">最も遅く発動したとき。</param>
/// <param name="Best">最も効果が大きいとき。</param>
public readonly record struct BashinRange(double Earliest, double Average, double Latest, double Best);

/// <summary>働く効果の量。</summary>
/// <param name="Value">効果量。</param>
/// <param name="Duration">1000m あたりの持続時間(秒)。常時なら null。</param>
public readonly record struct EffectValue(double Value, double? Duration);

/// <summary>1 つのスキルの評価。</summary>
public sealed record SkillEvaluation
{
    public required Skill Skill { get; init; }

    /// <summary>コースの条件で発動しうるか。</summary>
    public required bool CanActivate { get; init; }

    /// <summary>このコースで働くパターン。発動する順。</summary>
    public IReadOnlyList<SkillPattern> Patterns { get; init; } = [];

    /// <summary>順位の条件。前提条件、条件の順に、働くパターンの順に並べる。</summary>
    public IReadOnlyList<RankCondition> RankConditions { get; init; } = [];

    /// <summary>発動しうる区間(最初の効果)。</summary>
    public IReadOnlyList<Segment> Zone { get; init; } = [];

    /// <summary>区間の中のどこかで発動するか。</summary>
    public bool IsRandom { get; init; }

    /// <summary>満たすものとして扱った条件。空でなければ、展開などに左右される。</summary>
    public IReadOnlyList<string> Assumptions { get; init; } = [];

    public BashinRange Bashin { get; init; }

    /// <summary>自分の持久力の回復量(割合)。</summary>
    public double Recovery { get; init; }

    /// <summary>速度・加速・能力・回復のほかの効果を持つか(バ身には含まない)。</summary>
    public bool HasOtherEffects { get; init; }

    /// <summary>自分への効果の量。パターンごとに 1 つ。発動する順。</summary>
    /// <param name="type">効果の種類。</param>
    public IReadOnlyList<EffectValue> GetEffects(int type) =>
    [
        .. Patterns
            .Select(p => (Pattern: p, Effects: p.Effects.Where(e => e.IsSelf && e.Type == type).ToArray()))
            .Where(x => x.Effects.Length > 0)
            .Select(x => new EffectValue(x.Effects.Sum(e => e.ActualValue), x.Pattern.DurationSeconds)),
    ];
}

/// <summary>スキルを、そのコースでのバ身差で評価する。順位などの条件は満たすものとして扱う。</summary>
public sealed class SkillEvaluator
{
    private const int SelfTarget = 1;
    private const int SampleCount = 8;

    private readonly RaceContext _context;
    private readonly RunnerProfile _profile;
    private readonly ActivationResolver _resolver;
    private readonly SimulationOptions _options;
    private readonly RaceEffect[] _preconditions;
    private readonly double _baseTime;

    public SkillEvaluator(
        RaceContext context, SimulationOptions? options = null, IEnumerable<RaceEffect>? preconditions = null)
    {
        _context = context;
        _profile = context.Profile;
        _resolver = new(context);
        _options = options ?? new() { TimeStep = 0.005 };
        _preconditions = [.. preconditions ?? []];
        _baseTime = RaceSimulator.Run(_profile, _preconditions, _options).Time;
    }

    /// <summary>まとめて評価し、平均のバ身が大きい順に並べる。発動しないものは含まない。</summary>
    public IReadOnlyList<SkillEvaluation> EvaluateAll(IEnumerable<Skill> skills, CancellationToken cancellationToken = default) =>
        [.. skills.AsParallel().AsOrdered().WithCancellation(cancellationToken)
            .Select(s => Evaluate(s)).Where(e => e.CanActivate)
            .AsSequential().OrderByDescending(e => e.Bashin.Average)];

    /// <param name="skill">評価するスキル。</param>
    /// <param name="uniqueLevel">固有スキルの Lv。</param>
    public SkillEvaluation Evaluate(Skill skill, int uniqueLevel = 1)
    {
        var chain = SelectPatterns(skill);
        if (chain.Count == 0)
        {
            return new() { Skill = skill, CanActivate = false };
        }

        var profile = ApplyPassives(chain);
        var values = GetRatios(chain[0].Range).Select(r => GetBashin(skill, chain, profile, r, uniqueLevel)).ToArray();
        var effects = chain.SelectMany(c => c.Pattern.Effects).ToArray();
        return new()
        {
            Skill = skill,
            CanActivate = true,
            Patterns = [.. chain.Select(c => c.Pattern)],
            RankConditions = [.. chain.SelectMany(c => new RankCondition[] { new(c.Range.Preconditions), new(c.Range.Conditions) })],
            Zone = chain[0].Range.Zone.Segments,
            IsRandom = chain[0].Range.IsRandom,
            Assumptions = [.. chain.SelectMany(c => c.Range.Assumptions).Distinct()],
            Bashin = new(values[0], values.Length > 2 ? values[1..^1].Average() : values[0], values[^1], values.Max()),
            Recovery = effects.Where(e => e is { Target: SelfTarget, Type: SkillEffect.Types.Recovery }).Sum(e => e.ActualValue),
            HasOtherEffects = effects.Any(e => e.Target != SelfTarget || !IsSupported(e.Type)),
        };
    }

    /// <summary>
    /// 働くパターンを選ぶ。条件の厳しいものから順に並んでいるので、最初に発動しうるものと、それに続くものを使う。
    /// </summary>
    private List<(SkillPattern Pattern, ActivationRange Range)> SelectPatterns(Skill skill)
    {
        var result = new List<(SkillPattern, ActivationRange)>();
        foreach (var pattern in skill.Patterns)
        {
            var range = _resolver.Resolve(pattern);
            if (!range.CanActivate || range.FollowsOther != result.Count > 0)
            {
                continue;
            }

            result.Add((pattern, range));
        }

        return result;
    }

    private static double[] GetRatios(ActivationRange range)
    {
        if (!range.HasVariation)
        {
            return [0];
        }

        // 最速、区間を等分した中央、最遅の順。平均は等分した中央だけで求める。
        return [0, .. Enumerable.Range(0, SampleCount).Select(i => (i + 0.5) / SampleCount), 1];
    }

    private RunnerProfile ApplyPassives(List<(SkillPattern Pattern, ActivationRange Range)> chain)
    {
        var bonus = _profile.Condition.GreenSkillBonus;
        var passives = chain.Where(c => c.Pattern.DurationSeconds is null)
            .SelectMany(c => c.Pattern.Effects).Where(e => e.Target == SelfTarget).ToArray();
        if (passives.Length == 0)
        {
            return _profile;
        }

        double Sum(int type) => passives.Where(e => e.Type == type).Sum(e => e.ActualValue);
        var condition = _profile.Condition with
        {
            GreenSkillBonus = new(
                bonus.Speed + Sum(SkillEffect.Types.Speed),
                bonus.Stamina + Sum(SkillEffect.Types.Stamina),
                bonus.Power + Sum(SkillEffect.Types.Power),
                bonus.Guts + Sum(SkillEffect.Types.Guts),
                bonus.Wisdom + Sum(SkillEffect.Types.Wisdom)),
        };
        return RunnerProfile.Create(condition, _context.Course, _profile.Ground, _profile.Parameters);
    }

    private double GetBashin(
        Skill skill,
        List<(SkillPattern Pattern, ActivationRange Range)> chain,
        RunnerProfile profile,
        double ratio,
        int uniqueLevel)
    {
        var effects = new List<RaceEffect>();
        var previous = 0.0;
        for (var i = 0; i < chain.Count; i++)
        {
            var (pattern, range) = chain[i];
            var zone = i == 0 ? range.Zone : range.Zone.From(previous);
            if (zone.At(range.HasVariation ? ratio : 0) is not { } position)
            {
                break;
            }

            previous = position;
            if (pattern.DurationSeconds is { } duration && CreateEffect(skill, pattern, duration, position, uniqueLevel) is { } effect)
            {
                effects.Add(effect);
            }
        }

        if (effects.Count == 0 && ReferenceEquals(profile, _profile))
        {
            return 0;
        }

        var time = RaceSimulator.Run(profile, [.. _preconditions, .. effects], _options).Time;
        return RaceFormulas.ToBashin(_baseTime - time, _profile.SpurtSpeed);
    }

    private RaceEffect? CreateEffect(Skill skill, SkillPattern pattern, double duration, double position, int uniqueLevel)
    {
        var scale = _profile.Parameters.UniqueLevel;
        var isUnique = skill.Kind == SkillKind.Unique;
        double Sum(int type, double[] levels) =>
            pattern.Effects.Where(e => e.Target == SelfTarget && e.Type == type).Sum(e => e.ActualValue)
            * (isUnique ? levels[uniqueLevel - 1] : 1);

        var definition = new SkillDefinition
        {
            Name = skill.Name,
            Kind = skill.Kind,
            Level = isUnique ? uniqueLevel : 1,
            BaseDuration = duration,
            TargetSpeed = Sum(SkillEffect.Types.TargetSpeed, scale.TargetSpeed),
            Acceleration = Sum(SkillEffect.Types.Acceleration, scale.Acceleration),
            CurrentSpeed = Sum(SkillEffect.Types.CurrentSpeed, scale.CurrentSpeed),
            FullThrottle = pattern.Effects
                .Where(e => e is { Target: SelfTarget, Type: SkillEffect.Types.FullThrottle }).Sum(e => e.ActualValue),
        };
        return definition is { TargetSpeed: 0, Acceleration: 0, CurrentSpeed: 0, FullThrottle: 0 }
            ? null
            : definition.ToEffect(new(position), _profile);
    }

    private static bool IsSupported(int type) => type is
        SkillEffect.Types.Speed or SkillEffect.Types.Stamina or SkillEffect.Types.Power
        or SkillEffect.Types.Guts or SkillEffect.Types.Wisdom or SkillEffect.Types.Recovery
        or SkillEffect.Types.CurrentSpeed or SkillEffect.Types.TargetSpeed
        or SkillEffect.Types.Acceleration or SkillEffect.Types.FullThrottle;
}
