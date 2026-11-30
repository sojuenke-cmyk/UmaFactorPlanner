using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Core.Planning;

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

/// <summary>育成ウマ娘の、固有スキルと進化スキルの収益。</summary>
/// <param name="Groups">スキルの組。バ身の大きい順。</param>
public sealed record CharacterGain(int CardId, IReadOnlyList<CharacterSkillGroup> Groups)
{
    /// <summary>1 つずつ発動したときのバ身の合計。</summary>
    public double Total { get; } = Groups.Sum(g => g.Adopted.Bashin);
}

/// <summary>
/// 育成ウマ娘の固有スキルと進化スキルの収益を求める。
/// 1 つの覚醒スキルに進化先が複数あるときは、バ身の大きいものを採用する。
/// どの進化先もコースで発動しなければ、進化元の覚醒スキルを採用する。進化元も発動しなければ 0 とする。
/// </summary>
public sealed class CharacterGainCalculator(SkillCatalog skills, CardCatalog cards)
{
    /// <summary>対象の、固有スキルと進化スキル。進化元の覚醒スキルは含まない。</summary>
    public IReadOnlyList<Skill> OwnSkills { get; } =
    [
        .. cards.Characters
            .SelectMany(c => c.AwakeningSkills.SelectMany(a => skills.GetEvolutions(a.SkillId, c.Id)).Prepend(GetUnique(c, skills)))
            .DistinctBy(s => s.Id),
    ];

    /// <summary>すべての育成ウマ娘の収益。</summary>
    /// <param name="evaluations">固有・進化・覚醒のスキルごとの評価。発動しないものは含まない。</param>
    public IReadOnlyDictionary<int, CharacterGain> CalculateAll(IReadOnlyDictionary<int, SkillEvaluation> evaluations) =>
        cards.Characters.ToDictionary(c => c.Id, c => Calculate(c, evaluations));

    public CharacterGain Calculate(CharacterCard card, IReadOnlyDictionary<int, SkillEvaluation> evaluations)
    {
        CharacterSkill Create(Skill skill, int? level) => new(skill, level, evaluations.GetValueOrDefault(skill.Id));

        var groups = card.AwakeningSkills
            .Select(a => (
                Base: Create(skills.Get(a.SkillId), a.Level),
                Evolved: skills.GetEvolutions(a.SkillId, card.Id).Select(s => Create(s, a.Level))
                    .OrderByDescending(s => s.Evaluation is not null).ThenByDescending(s => s.Bashin).ToArray()))
            .Where(x => x.Evolved.Length > 0)
            .Select(x => x.Evolved[0].Evaluation is null && x.Base.Evaluation is not null
                ? new CharacterSkillGroup(x.Base, x.Evolved)
                : new CharacterSkillGroup(x.Evolved[0], x.Evolved[1..]))
            .Prepend(new(Create(GetUnique(card, skills), null), []));
        return new(card.Id, [.. groups.OrderByDescending(g => g.Adopted.Bashin)]);
    }

    /// <summary>固有スキル。星 1・2 の版があるものは、星 3 以上の版。</summary>
    private static Skill GetUnique(CharacterCard card, SkillCatalog skills) => skills.Get(card.UniqueSkillIds[^1]);
}
