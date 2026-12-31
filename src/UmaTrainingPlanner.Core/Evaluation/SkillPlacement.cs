using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Evaluation;

/// <summary>コースで働くパターンと、発動しうる範囲。</summary>
public sealed record SkillLink(SkillPattern Pattern, ActivationRange Range);

/// <summary>コースで発動しうるスキル。発動する位置を決めて、走行中の効果にする。</summary>
public sealed class SkillPlacement
{
    private SkillPlacement(Skill skill, IReadOnlyList<SkillLink> links)
    {
        Skill = skill;
        Links = links;
    }

    public Skill Skill { get; }

    /// <summary>働くパターン。発動する順。</summary>
    public IReadOnlyList<SkillLink> Links { get; }

    /// <summary>区間の中のどこかで発動するパターンがあるか。</summary>
    public bool IsRandom => Links.Any(l => l.Range.IsRandom);

    /// <summary>自分の加速を上げるか。</summary>
    internal bool HasAcceleration => Links.Any(l => l.Pattern.DurationSeconds is not null
        && l.Pattern.Effects.Any(e => e is { IsSelf: true, Type: SkillEffect.Types.Acceleration }));

    /// <summary>常時働く、自分の能力の上昇。</summary>
    public RunnerStats Passives => new(
        SumPassives(SkillEffect.Types.Speed),
        SumPassives(SkillEffect.Types.Stamina),
        SumPassives(SkillEffect.Types.Power),
        SumPassives(SkillEffect.Types.Guts),
        SumPassives(SkillEffect.Types.Wisdom));

    /// <summary>
    /// 働くパターンを選ぶ。条件の厳しいものから順に並んでいるので、最初に発動しうるものと、それに続くものを使う。
    /// 発動しなければ null。
    /// </summary>
    public static SkillPlacement? Create(Skill skill, ActivationResolver resolver)
    {
        var links = new List<SkillLink>();
        foreach (var pattern in skill.Patterns.OrderBy(ActivationResolver.WaitsForFullSpeed))
        {
            var range = resolver.Resolve(pattern);
            if (range.CanActivate && range.FollowsOther == links.Count > 0)
            {
                links.Add(new(pattern, range));
            }
        }

        return links.Count == 0 ? null : new(skill, links);
    }

    /// <summary>発動する位置。続くパターンは、前のパターンの後になる。発動できないところからは含まない。</summary>
    /// <param name="getRatio">区間の中の位置。0 が最速、1 が最遅。</param>
    public IReadOnlyList<double> GetPositions(Func<ActivationRange, double> getRatio)
    {
        var result = new List<double>();
        foreach (var (_, range) in Links)
        {
            if (range.GetPosition(getRatio(range), result.Count == 0 ? 0 : result[^1]) is not { } position)
            {
                break;
            }

            result.Add(position);
        }

        return result;
    }

    /// <summary>走行中の効果。</summary>
    /// <param name="profile">走行の条件。</param>
    /// <param name="positions">パターンごとの発動する位置。足りないパターンは発動しない。</param>
    /// <param name="uniqueLevel">固有スキルの Lv。</param>
    public IReadOnlyList<RaceEffect> CreateEffects(RunnerProfile profile, IReadOnlyList<double> positions, int uniqueLevel) =>
        [.. Links.Zip(positions, (l, p) => CreateEffect(l.Pattern, p, profile, uniqueLevel)).OfType<RaceEffect>()];

    private RaceEffect? CreateEffect(SkillPattern pattern, double position, RunnerProfile profile, int uniqueLevel)
    {
        if (pattern.DurationSeconds is not { } duration)
        {
            return null;
        }

        var scale = profile.Parameters.UniqueLevel;
        var isUnique = Skill.Kind == SkillKind.Unique;
        double Sum(int type, double[] levels) =>
            pattern.Effects.Where(e => e.IsSelf && e.Type == type).Sum(e => e.ActualValue)
            * (isUnique ? levels[uniqueLevel - 1] : 1);

        var definition = new SkillDefinition
        {
            Name = Skill.Name,
            Kind = Skill.Kind,
            Level = isUnique ? uniqueLevel : 1,
            BaseDuration = duration,
            TargetSpeed = Sum(SkillEffect.Types.TargetSpeed, scale.TargetSpeed),
            Acceleration = Sum(SkillEffect.Types.Acceleration, scale.Acceleration),
            CurrentSpeed = Sum(SkillEffect.Types.CurrentSpeed, scale.CurrentSpeed),
            FullThrottle = pattern.Effects
                .Where(e => e.IsSelf && e.Type == SkillEffect.Types.FullThrottle).Sum(e => e.ActualValue),
        };
        return definition is { TargetSpeed: 0, Acceleration: 0, CurrentSpeed: 0, FullThrottle: 0 }
            ? null
            : definition.ToEffect(new(position), profile);
    }

    private double SumPassives(int type) => Links.Where(l => l.Pattern.DurationSeconds is null)
        .SelectMany(l => l.Pattern.Effects).Where(e => e.IsSelf && e.Type == type).Sum(e => e.ActualValue);
}
