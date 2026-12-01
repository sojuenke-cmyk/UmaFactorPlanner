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
    private const int SampleCount = 8;

    /// <summary>区間を等分した中央の位置。0 が最速、1 が最遅。</summary>
    private static IReadOnlyList<double> SampleRatios { get; } = [.. Enumerable.Range(0, SampleCount).Select(i => (i + 0.5) / SampleCount)];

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
        if (SkillPlacement.Create(skill, _resolver) is not { } placement)
        {
            return new() { Skill = skill, CanActivate = false };
        }

        var chain = placement.Links;
        var profile = ApplyPassives(placement.Passives);
        var values = GetRatios(chain[0].Range).Select(r => GetBashin(placement, profile, r, uniqueLevel)).ToArray();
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
            Recovery = effects.Where(e => e is { IsSelf: true, Type: SkillEffect.Types.Recovery }).Sum(e => e.ActualValue),
            HasOtherEffects = effects.Any(e => !e.IsSelf || !IsSupported(e.Type)),
        };
    }

    private static double[] GetRatios(ActivationRange range) =>
        // 最速、区間を等分した中央、最遅の順。平均は等分した中央だけで求める。
        range.HasVariation ? [0, .. SampleRatios, 1] : [0];

    private RunnerProfile ApplyPassives(RunnerStats passives) => passives == default ? _profile : RunnerProfile.Create(
        _profile.Condition with { GreenSkillBonus = _profile.Condition.GreenSkillBonus + passives },
        _context.Course, _profile.Ground, _profile.Parameters);

    private double GetBashin(SkillPlacement placement, RunnerProfile profile, double ratio, int uniqueLevel)
    {
        var positions = placement.GetPositions(r => r.HasVariation ? ratio : 0);
        var effects = placement.CreateEffects(_profile, positions, uniqueLevel);
        if (effects.Count == 0 && ReferenceEquals(profile, _profile))
        {
            return 0;
        }

        var time = RaceSimulator.Run(profile, [.. _preconditions, .. effects], _options).Time;
        return RaceFormulas.ToBashin(_baseTime - time, _profile.SpurtSpeed);
    }

    private static bool IsSupported(int type) => type is
        SkillEffect.Types.Speed or SkillEffect.Types.Stamina or SkillEffect.Types.Power
        or SkillEffect.Types.Guts or SkillEffect.Types.Wisdom or SkillEffect.Types.Recovery
        or SkillEffect.Types.CurrentSpeed or SkillEffect.Types.TargetSpeed
        or SkillEffect.Types.Acceleration or SkillEffect.Types.FullThrottle;
}
