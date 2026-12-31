using UmaTrainingPlanner.Core.Cards;

namespace UmaTrainingPlanner.Core.Decks;

/// <summary>サポートカードで狙えるスキル。</summary>
/// <param name="IsEvent">ヒントでは得られず、イベントで得るか。</param>
/// <param name="Rate">数えた割合。イベントの結果しだいのものは 1 より小さい。</param>
public sealed record ScoredSkill(int SkillId, double Weight, bool IsEvent, double Rate)
{
    public double Points => Weight * Rate;
}

/// <summary>サポートカードの点数。</summary>
/// <param name="Skills">数えたスキル。点の高い順。</param>
/// <param name="HintCount">ヒントの種類の数。</param>
/// <param name="HintTargets">そのうち狙うスキルの数。</param>
public sealed record SupportScore(SupportCard Card, IReadOnlyList<ScoredSkill> Skills, int HintCount, int HintTargets)
{
    public double Points => Skills.Sum(s => s.Points);

    /// <summary>ヒントが狙うスキルになる割合。ヒントが無ければ 0。</summary>
    public double HintRate => HintCount == 0 ? 0 : (double)HintTargets / HintCount;
}

/// <summary>狙うスキルの重みから、サポートカードに点を付ける。</summary>
public sealed class SupportScorer(CardCatalog cards, DeckAnalyzer analyzer)
{
    /// <summary>点のあるサポートカード。点の高い順。</summary>
    /// <param name="weights">狙うスキルの重み。</param>
    public IReadOnlyList<SupportScore> Rank(IReadOnlyDictionary<int, double> weights) =>
        [.. cards.Supports.Select(c => Score(c, weights))
            .Where(s => s.Points > 0)
            .OrderByDescending(s => s.Points)
            .ThenByDescending(s => s.HintRate)
            .ThenBy(s => s.Card.Id)];

    public SupportScore Score(SupportCard card, IReadOnlyDictionary<int, double> weights)
    {
        var counted = new HashSet<int>();
        var skills = new List<ScoredSkill>();
        foreach (var skill in card.HintSkillIds.SelectMany(analyzer.GetCovered).Distinct())
        {
            Add(skill, false, 1);
        }

        // 1 つのイベントで選べるのは 1 つの選択肢なので、最も点の高い選択肢だけを数える。
        foreach (var supportEvent in card.Events)
        {
            var best = analyzer.GetOutcomes(supportEvent)
                .Where(c => c.Count > 0)
                .Select(choice => choice.SelectMany(r => r).Distinct()
                    .Where(s => weights.ContainsKey(s) && !counted.Contains(s))
                    .Select(s => (SkillId: s, Rate: (double)choice.Count(r => r.Contains(s)) / choice.Count))
                    .ToArray())
                .MaxBy(c => c.Sum(s => weights[s.SkillId] * s.Rate));
            foreach (var (skill, rate) in best ?? [])
            {
                Add(skill, true, rate);
            }
        }

        return new(
            card,
            [.. skills.OrderByDescending(s => s.Points)],
            card.HintSkillIds.Count,
            card.HintSkillIds.Count(h => analyzer.GetCovered(h).Any(weights.ContainsKey)));

        void Add(int skill, bool isEvent, double rate)
        {
            if (weights.TryGetValue(skill, out var weight) && counted.Add(skill))
            {
                skills.Add(new(skill, weight, isEvent, rate));
            }
        }
    }
}

/// <summary>因子周回の編成が、狙うスキルをどれだけ含むか。</summary>
/// <param name="Total">狙うスキルの重みの合計。</param>
/// <param name="Certain">確かに取得できるものの重みの合計。</param>
/// <param name="Possible">択一や結果しだいのものの重みの合計。</param>
/// <param name="Skills">狙うスキルごとの取得。重みの大きい順。</param>
public sealed record DeckCoverage(
    double Total, double Certain, double Possible, IReadOnlyList<(int SkillId, double Weight, SkillAvailability Availability)> Skills)
{
    /// <summary>確かに取得できる割合(0〜1)。</summary>
    public double CertainRate => Total == 0 ? 0 : Certain / Total;

    /// <summary>択一や結果しだいのものも含めた割合(0〜1)。</summary>
    public double PossibleRate => Total == 0 ? 0 : (Certain + Possible) / Total;

    public static DeckCoverage Create(
        IReadOnlyDictionary<int, double> weights, IReadOnlyDictionary<int, SkillAvailability> deck)
    {
        (int SkillId, double Weight, SkillAvailability Availability)[] rows = [.. weights
            .OrderByDescending(w => w.Value)
            .Select(w => (w.Key, w.Value, deck.GetValueOrDefault(w.Key) ?? SkillAvailability.None))];
        return new(
            rows.Sum(r => r.Weight),
            rows.Where(r => r.Availability.Kind == AvailabilityKind.Certain).Sum(r => r.Weight),
            rows.Where(r => r.Availability.Kind is AvailabilityKind.Choice or AvailabilityKind.Uncertain).Sum(r => r.Weight),
            rows);
    }
}
