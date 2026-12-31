using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Decks;

/// <summary>サポートカードで得るスキル。</summary>
/// <param name="Evaluation">今の条件での評価。発動しなければ null。</param>
/// <param name="HintLevel">イベントで得るヒントの Lv。トレーニングのヒントなら 0。</param>
/// <param name="IsCertain">選んだときに、必ず得るか。</param>
/// <param name="Upper">トレーニングのヒントの ○ を取った後に取れる ◎。無ければ null。合計には数えない。</param>
public sealed record SupportSkill(Skill Skill, SkillEvaluation? Evaluation, int HintLevel, bool IsCertain, SupportSkill? Upper = null)
{
    /// <summary>バ身。発動しなければ 0。</summary>
    public double Bashin => Evaluation?.Bashin.Average ?? 0;
}

/// <summary>イベントの選択肢。</summary>
/// <param name="IsAdopted">合計に数えるか。1 つのイベントで 1 つまで。</param>
public sealed record SupportSkillChoice(string Text, IReadOnlyList<SupportSkill> Skills, bool IsAdopted);

/// <summary>スキルを得るイベント。</summary>
/// <param name="Choices">スキルを得る選択肢だけ。</param>
public sealed record SupportSkillEvent(SupportEvent Event, IReadOnlyList<SupportSkillChoice> Choices);

/// <summary>サポートカード 1 枚で得るスキルと収益。</summary>
/// <param name="Hints">トレーニングのヒント。</param>
/// <param name="Counted">合計に数えたスキル。同じ系統(○ と金など)では、最もバ身の大きいものだけ。</param>
/// <param name="Total">数えたスキルのバ身の合計。</param>
public sealed record SupportSkillSet(
    SupportCard Card, IReadOnlyList<SupportSkill> Hints, IReadOnlyList<SupportSkillEvent> Events, IReadOnlySet<int> Counted, double Total);

/// <summary>サポートカードで得るスキルと、その収益を調べる。</summary>
public sealed class SupportSkillCalculator(CardCatalog cards, SkillCatalog skills)
{
    /// <param name="evaluations">今の条件で発動しうるスキルの評価。</param>
    public IReadOnlyDictionary<int, SupportSkillSet> CalculateAll(IReadOnlyDictionary<int, SkillEvaluation> evaluations) =>
        cards.Supports.ToDictionary(c => c.Id, c => Calculate(c, evaluations));

    public SupportSkillSet Calculate(SupportCard card, IReadOnlyDictionary<int, SkillEvaluation> evaluations)
    {
        SupportSkill[] hints = [.. card.HintSkillIds.Distinct().Select(CreateHint).OfType<SupportSkill>()];
        var adopted = hints.ToList();
        var events = new List<SupportSkillEvent>();
        foreach (var supportEvent in card.Events)
        {
            var choices = supportEvent.Choices
                .Select(c => new SupportSkillChoice(c.Text, GetSkills(c), false))
                .Where(c => c.Skills.Count > 0)
                .ToArray();
            if (choices.Length == 0)
            {
                continue;
            }

            // 選べるのは 1 つなので、合計が最も増える選択肢を数える。増えなければ、どれも選ばない。
            // 得るものが 1 通りなら、選ぶまでもない。
            var best = choices.MaxBy(c => Count(adopted.Concat(c.Skills)).Total)!;
            var isAdopted = supportEvent.Choices.Count == 1
                || Count(adopted.Concat(best.Skills)).Total > Count(adopted).Total;
            events.Add(new(supportEvent, [.. choices.Select(c => c with { IsAdopted = isAdopted && ReferenceEquals(c, best) })]));
            if (isAdopted)
            {
                adopted.AddRange(best.Skills);
            }
        }

        var (counted, total) = Count(adopted);
        return new(card, hints, events, counted, total);

        SupportSkill? Create(int id, int level, bool isCertain) =>
            skills.Find(id) is { } skill ? new(skill, evaluations.GetValueOrDefault(id), level, isCertain) : null;

        SupportSkill? CreateHint(int id) => Create(id, 0, true) is { } hint
            ? hint with
            {
                Upper = skills.GetGroup(hint.Skill.GroupId)
                    .FirstOrDefault(s => s.Form == SkillForm.Common && s.GroupRate > hint.Skill.GroupRate && hint.Skill.GroupRate > 0) is { } upper
                    ? Create(upper.Id, 0, true) : null,
            }
            : null;

        IReadOnlyList<SupportSkill> GetSkills(EventChoice choice) =>
        [
            .. choice.Results
                .SelectMany(r => r.Effects)
                .Where(e => e.SkillId is not null)
                .GroupBy(e => e.SkillId!.Value)
                .Select(g => Create(
                    g.Key, g.Max(e => e.Value), choice.Results.All(r => r.Effects.Any(e => e.SkillId == g.Key))))
                .OfType<SupportSkill>(),
        ];
    }

    /// <summary>同じ系統では、最もバ身の大きいものだけを数える。</summary>
    private static (HashSet<int> Ids, double Total) Count(IEnumerable<SupportSkill> all)
    {
        SupportSkill[] best = [.. all.Where(s => s.Bashin > 0).GroupBy(s => s.Skill.GroupId).Select(g => g.MaxBy(s => s.Bashin)!)];
        return ([.. best.Select(s => s.Skill.Id)], best.Sum(s => s.Bashin));
    }
}
