using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core.Succession;

/// <summary>因子設計図から継承を計算する。共通 G1 のボーナスは含まない。</summary>
public sealed class InheritanceCalculator(
    CardCatalog cards, AffinityCalculator affinity, InheritanceParameters parameters)
{
    /// <summary>育成ウマ娘の継承を計算する。育成ウマ娘は決まっている必要がある。</summary>
    public InheritanceResult Calculate(PedigreeNode trainee)
    {
        var cardId = trainee.CharacterCardId
            ?? throw new ArgumentException("育成ウマ娘が決まっていません。", nameof(trainee));
        var card = cards.GetCharacter(cardId);
        var affinities = affinity.Calculate(
            card.CharacterId, ToAffinityParent(trainee.Parent1), ToAffinityParent(trainee.Parent2));
        var factors = trainee.GetLegacies()
            .SelectMany(x => x.Node.Factors.Select(f => (x.Slot, Factor: f)))
            .ToArray();
        var blues = factors.Where(x => x.Factor.Definition.Category == FactorCategory.Blue)
            .ToLookup(x => (StatKind)(x.Factor.Definition.Id - 1), x => x.Factor.Stars - 1);
        var stats = Enum.GetValues<StatKind>();

        return new()
        {
            Problems = [.. GetProblems(trainee)],
            Affinity = affinities,
            StartStats = stats.ToDictionary(k => k, k => blues[k].Sum(i => parameters.StartStat[i])),
            StartStatLimits = stats.ToDictionary(k => k, k => blues[k].Sum(i => parameters.StartStatLimit[i])),
            StartAptitudes = [.. Enum.GetValues<AptitudeKind>().Select(k => GetStartAptitude(card, trainee, k))],
            StartSkillIds = [.. factors
                .Where(x => x.Slot is LegacySlot.Parent1 or LegacySlot.Parent2)
                .Where(x => x.Factor.Definition.Category == FactorCategory.Green)
                .Select(x => x.Factor.Definition.SkillId!.Value)
                .Distinct()],
            Activations = GetActivations(factors, affinities),
        };
    }

    /// <summary>その個体を育成したときに、遺伝子が付く見込み。</summary>
    public IReadOnlyList<GeneForecast> GetGeneForecasts(PedigreeNode node) =>
        [.. Enum.GetValues<AptitudeKind>().Select(kind =>
        {
            var stars = SumRedStars(node, kind);
            return new GeneForecast(
                kind,
                stars,
                stars >= parameters.GeneCertainStars ? GeneOutlook.Certain
                : stars >= parameters.GeneChanceStars ? GeneOutlook.Chance
                : GeneOutlook.None);
        })];

    /// <summary>選べない組み合わせを調べる。</summary>
    public IEnumerable<PedigreeProblem> GetProblems(PedigreeNode trainee)
    {
        var main = GetCharacterId(trainee);
        var sides = new[] { ToAffinityParent(trainee.Parent1), ToAffinityParent(trainee.Parent2) };

        if (sides.Any(s => IsSame(s.Parent, main)))
        {
            yield return PedigreeProblem.ParentIsTrainee;
        }

        if (IsSame(sides[0].Parent, sides[1].Parent))
        {
            yield return PedigreeProblem.SameParents;
        }

        if (sides.Any(s => IsSame(s.Parent, s.Grandparent1) || IsSame(s.Parent, s.Grandparent2)))
        {
            yield return PedigreeProblem.GrandparentIsParent;
        }

        if (sides.Any(s => IsSame(s.Grandparent1, s.Grandparent2)))
        {
            yield return PedigreeProblem.SameGrandparents;
        }
    }

    private static bool IsSame(int? a, int? b) => a is not null && a == b;

    private static int SumRedStars(PedigreeNode node, AptitudeKind kind) =>
        node.GetLegacies().SelectMany(x => x.Node.Factors).Where(f => f.Definition.Id == (int)kind).Sum(f => f.Stars);

    private int? GetCharacterId(PedigreeNode? node) =>
        node?.CharacterCardId is { } id ? cards.GetCharacter(id).CharacterId : null;

    private AffinityParent ToAffinityParent(PedigreeNode? node) =>
        new(GetCharacterId(node), GetCharacterId(node?.Parent1), GetCharacterId(node?.Parent2));

    private StartAptitude GetStartAptitude(CharacterCard card, PedigreeNode trainee, AptitudeKind kind)
    {
        var initial = card.Aptitudes.Get(kind);
        var stars = SumRedStars(trainee, kind);
        var steps = parameters.StartAptitudeStars.Count(s => stars >= s);

        // 開始時の継承では A までしか上がらない。
        var result = initial <= Aptitude.A ? initial : (Aptitude)Math.Max((int)Aptitude.A, (int)initial - steps);
        return new(kind, initial, stars, result);
    }

    private FactorActivation[] GetActivations(
        IEnumerable<(LegacySlot Slot, Factor Factor)> factors, AffinityResult affinities)
    {
        var groups = factors
            .GroupBy(x => x.Factor.Definition)
            .Select(g => (Factor: g.Key, Sources: g.Select(x => ToSource(x.Slot, x.Factor, affinities)).ToArray()))
            .ToArray();

        return [.. groups.Select(g =>
        {
            var counts = CountDistribution(g.Sources.Select(s => s.Rate));
            if (parameters.EventLimits.TryGetValue(g.Factor.Category, out var limit))
            {
                var others = groups.Where(o => o.Factor.Category == g.Factor.Category && o.Factor != g.Factor);
                counts = ApplyLimit(
                    counts, CountDistribution(others.SelectMany(o => o.Sources).Select(s => s.Rate)), limit);
            }

            return new FactorActivation(
                g.Factor,
                g.Sources,
                1 - counts[0],
                1 - Math.Pow(counts[0], parameters.EventCount),
                counts.Select((p, n) => p * n).Sum() * parameters.EventCount);
        })];
    }

    private FactorSource ToSource(LegacySlot slot, Factor factor, AffinityResult affinities)
    {
        var value = affinities.GetIndividual(slot);
        return new(
            slot, factor.Stars, value, parameters.GetRate(factor.Definition.Category, factor.Stars, value));
    }

    /// <summary>独立に発動する数の分布。</summary>
    private static double[] CountDistribution(IEnumerable<double> rates)
    {
        double[] result = [1];
        foreach (var rate in rates)
        {
            var next = new double[result.Length + 1];
            for (var i = 0; i < result.Length; i++)
            {
                next[i] += result[i] * (1 - rate);
                next[i + 1] += result[i] * rate;
            }

            result = next;
        }

        return result;
    }

    /// <summary>合計が上限を超えたら、上限の数だけ均等に選ばれるとしたときの分布。</summary>
    private static double[] ApplyLimit(double[] own, double[] others, int limit)
    {
        var result = new double[own.Length];
        for (var a = 0; a < own.Length; a++)
        {
            for (var b = 0; b < others.Length; b++)
            {
                var p = own[a] * others[b];
                if (a + b <= limit)
                {
                    result[a] += p;
                    continue;
                }

                for (var k = Math.Max(0, limit - b); k <= Math.Min(a, limit); k++)
                {
                    result[k] += p * Choose(a, k) * Choose(b, limit - k) / Choose(a + b, limit);
                }
            }
        }

        return result;
    }

    private static double Choose(int n, int k)
    {
        var value = 1.0;
        for (var i = 1; i <= k; i++)
        {
            value = value * (n - k + i) / i;
        }

        return value;
    }
}
