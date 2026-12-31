using System.Collections.Concurrent;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Planning;

/// <summary>育成ウマ娘の、固有スキルか進化スキルの 1 つ。進化スキルが発動しないときは、進化元の覚醒スキル。</summary>
/// <param name="AwakeningLevel">覚醒 Lv。固有スキルなら null。</param>
/// <param name="Evaluation">評価。コースで発動しなければ null。</param>
public sealed record CharacterSkill(Skill Skill, int? AwakeningLevel, SkillEvaluation? Evaluation)
{
    /// <summary>バ身。発動しなければ 0。</summary>
    public double Bashin => Evaluation?.Bashin.Average ?? 0;
}

/// <summary>固有スキルか、1 つの覚醒スキルの進化先の組。</summary>
/// <param name="Adopted">合計に数えるもの。最もバ身の大きい進化先。どの進化先も発動しなければ、発動する進化元。</param>
/// <param name="Others">採用しなかった進化先。バ身の大きい順。</param>
public sealed record CharacterSkillGroup(CharacterSkill Adopted, IReadOnlyList<CharacterSkill> Others)
{
    /// <summary>採用したもの、ほかの進化先の順。</summary>
    public IEnumerable<CharacterSkill> All => Others.Prepend(Adopted);
}

/// <summary>育成ウマ娘の、1 つの脚質で走るときの、固有スキルと進化スキルの収益。</summary>
/// <param name="Groups">スキルの組。バ身の大きい順。</param>
public sealed record CharacterGain(int CardId, Strategy Strategy, IReadOnlyList<CharacterSkillGroup> Groups)
{
    /// <summary>1 つずつ発動したときのバ身の合計。</summary>
    public double Total { get; } = Groups.Sum(g => g.Adopted.Bashin);
}

/// <summary>
/// 育成ウマ娘の固有スキルと進化スキルの収益を、そのウマ娘の得意な脚質で求める。
/// 1 つの覚醒スキルに進化先が複数あるときは、バ身の大きいものを採用する。
/// どの進化先もコースで発動しなければ、進化元の覚醒スキルを採用する。進化元も発動しなければ 0 とする。
/// </summary>
public sealed class CharacterGainCalculator(SkillCatalog skills, CardCatalog cards)
{
    /// <summary>計算する脚質。大逃げは、逃げとして計算する。</summary>
    public static IReadOnlyList<Strategy> Strategies { get; } =
        [Strategy.FrontRunner, Strategy.PaceChaser, Strategy.LateSurger, Strategy.EndCloser];

    /// <summary>
    /// すべての育成ウマ娘の、得意な脚質ごとの収益。バ身の大きい順で、先頭を採用する。
    /// 計画の脚質は使わない。ほかの条件は計画に従う。
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<CharacterGain>> CalculateAll(
        FactorPlan plan, CourseCatalog courses, CancellationToken cancellationToken = default)
    {
        var evaluators = Strategies.ToDictionary(
            s => s, s => new Lazy<SkillEvaluator>(() => new((plan with { Strategy = s }).CreateContext(courses))));
        var cache = new ConcurrentDictionary<(Strategy, int), Lazy<SkillEvaluation?>>();
        return cards.Characters
            .AsParallel().WithCancellation(cancellationToken).WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 2))
            .Select(c => (c.Id, Gains: CalculateAll(c, Evaluate)))
            .ToDictionary(x => x.Id, x => x.Gains);

        SkillEvaluation? Evaluate(Strategy strategy, Skill skill) => cache.GetOrAdd((strategy, skill.Id), _ => new(() =>
            evaluators[strategy].Value.Evaluate(skill, plan.UniqueLevel) is { CanActivate: true } evaluation ? evaluation : null)).Value;
    }

    /// <summary>得意な脚質ごとの収益。バ身の大きい順。同じなら、適性の高い順、前の脚質の順。</summary>
    /// <param name="evaluate">脚質ごとのスキルの評価。発動しなければ null。</param>
    public IReadOnlyList<CharacterGain> CalculateAll(CharacterCard card, Func<Strategy, Skill, SkillEvaluation?> evaluate) =>
    [
        .. GetStrategies(card)
            .Select(s => Calculate(card, s, skill => evaluate(s, skill)))
            .OrderByDescending(g => g.Total)
            .ThenBy(g => card.Aptitudes.Get(g.Strategy)),
    ];

    /// <summary>得意な脚質。初期の適性が A 以上のもの。無ければ、最も高いもの。</summary>
    public static IReadOnlyList<Strategy> GetStrategies(CharacterCard card)
    {
        var limit = Strategies.Select(card.Aptitudes.Get).Append(Aptitude.G).Min();
        return [.. Strategies.Where(s => card.Aptitudes.Get(s) <= (limit > Aptitude.A ? limit : Aptitude.A))];
    }

    /// <summary>
    /// 固有スキルと、すべての覚醒スキル。覚醒スキルは、進化先と進化元を 1 つの組にする。
    /// 発動するもののうち、バ身の最も大きい進化先、進化元の順に採用する。
    /// </summary>
    /// <param name="card">育成ウマ娘。</param>
    /// <param name="evaluate">スキルの評価。発動しなければ null。</param>
    public IReadOnlyList<CharacterSkillGroup> GetSkills(CharacterCard card, Func<Skill, SkillEvaluation?> evaluate) =>
    [
        new(new(GetUnique(card, skills), null, evaluate(GetUnique(card, skills))), []),
        .. card.AwakeningSkills.Select(a =>
        {
            CharacterSkill Create(Skill skill) => new(skill, a.Level, evaluate(skill));
            CharacterSkill[] options =
            [
                .. skills.GetEvolutions(a.SkillId, card.Id).Select(Create).OrderByDescending(s => s.Bashin),
                Create(skills.Get(a.SkillId)),
            ];
            CharacterSkill[] sorted = [.. options.OrderByDescending(s => s.Evaluation is not null)];
            return new CharacterSkillGroup(sorted[0], sorted[1..]);
        }),
    ];

    private CharacterGain Calculate(CharacterCard card, Strategy strategy, Func<Skill, SkillEvaluation?> evaluate)
    {
        CharacterSkill Create(Skill skill, int? level) => new(skill, level, evaluate(skill));

        // 進化元は、どの進化先も発動しないときだけ評価する。
        var groups = card.AwakeningSkills
            .Select(a => (
                Awakening: a,
                Evolved: skills.GetEvolutions(a.SkillId, card.Id).Select(s => Create(s, a.Level))
                    .OrderByDescending(s => s.Evaluation is not null).ThenByDescending(s => s.Bashin).ToArray()))
            .Where(x => x.Evolved.Length > 0)
            .Select(x => x.Evolved[0].Evaluation is null
                && Create(skills.Get(x.Awakening.SkillId), x.Awakening.Level) is { Evaluation: not null } awakening
                    ? new CharacterSkillGroup(awakening, x.Evolved)
                    : new CharacterSkillGroup(x.Evolved[0], x.Evolved[1..]))
            .Prepend(new(Create(GetUnique(card, skills), null), []));
        return new(card.Id, strategy, [.. groups.OrderByDescending(g => g.Adopted.Bashin)]);
    }

    /// <summary>固有スキル。星 1・2 の版があるものは、星 3 以上の版。</summary>
    private static Skill GetUnique(CharacterCard card, SkillCatalog skills) => skills.Get(card.UniqueSkillIds[^1]);
}
