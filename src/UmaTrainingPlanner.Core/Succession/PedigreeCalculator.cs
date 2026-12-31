using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core.Succession;

/// <summary>継承の数値。有志の検証値で、公式の裏付けはない。</summary>
/// <param name="AptitudeStars">開始時に適性が 1 段階ずつ上がる、赤因子の星の合計。</param>
/// <param name="GeneChanceStars">遺伝子が付くことがある、継承元 6 人の赤因子の星の合計。</param>
/// <param name="GeneCertainStars">遺伝子が必ず付く、継承元 6 人の赤因子の星の合計。</param>
public sealed record SuccessionParameters(IReadOnlyList<int> AptitudeStars, int GeneChanceStars, int GeneCertainStars)
{
    /// <summary>同梱データを読み込む。</summary>
    public static SuccessionParameters LoadDefault() => CoreJson.ReadData<SuccessionParameters>("succession.json");
}

/// <summary>選べない組み合わせ。</summary>
public enum PedigreeProblem
{
    /// <summary>親が、その子と同じ。</summary>
    ParentIsChild,

    /// <summary>親同士が同じ。</summary>
    SameParents,
}

/// <summary>遺伝子の見込み。</summary>
public enum GeneOutlook
{
    /// <summary>付かない。</summary>
    None,

    /// <summary>付くことがある。</summary>
    Chance,

    /// <summary>必ず付く。</summary>
    Certain,
}

/// <summary>ある個体の、育成を始めたときの適性。</summary>
/// <param name="Base">元の適性。ウマ娘が決まっていなければ null。</param>
/// <param name="Result">継承した後の適性。</param>
/// <param name="Stars">継承元 6 人の赤因子の星の合計。</param>
public sealed record NodeAptitude(AptitudeKind Kind, Aptitude? Base, Aptitude? Result, int Stars, GeneOutlook Gene)
{
    /// <summary>継承で上がったか。</summary>
    public bool IsRaised => Result < Base;
}

/// <summary>設計図から、適性・遺伝子・相性を計算する。</summary>
public sealed class PedigreeCalculator(
    CardCatalog cards, AffinityCalculator affinity, SuccessionParameters parameters)
{
    /// <summary>その個体の、育成を始めたときの適性と、遺伝子の見込み。</summary>
    public IReadOnlyList<NodeAptitude> GetAptitudes(PedigreeNode node)
    {
        var card = node.CharacterCardId is { } id ? cards.GetCharacter(id) : null;
        var reds = node.GetLegacies().Select(n => n.Red).OfType<RedFactor>().ToLookup(r => r.Kind, r => r.Stars);
        return [.. Enum.GetValues<AptitudeKind>().Select(kind =>
        {
            var stars = reds[kind].Sum();
            var initial = card?.Aptitudes.Get(kind);
            return new NodeAptitude(
                kind,
                initial,
                initial is { } value ? Raise(value, parameters.AptitudeStars.Count(s => stars >= s)) : null,
                stars,
                stars >= parameters.GeneCertainStars ? GeneOutlook.Certain
                : stars >= parameters.GeneChanceStars ? GeneOutlook.Chance
                : GeneOutlook.None);
        })];
    }

    /// <summary>相性。決まっていない枠は 0 点として計算する。その個体が決まっていなければ null。</summary>
    public AffinityResult? GetAffinity(PedigreeNode node) => GetCharacterId(node) is { } id
        ? affinity.Calculate(id, ToAffinityParent(node.Parent1), ToAffinityParent(node.Parent2))
        : null;

    /// <summary>2 人の相性。</summary>
    public int GetPair(int cardId, int otherCardId) =>
        affinity.GetPoint(cards.GetCharacter(cardId).CharacterId, cards.GetCharacter(otherCardId).CharacterId);

    /// <summary>その個体と親での、選べない組み合わせ。</summary>
    public IEnumerable<PedigreeProblem> GetProblems(PedigreeNode node)
    {
        var self = GetCharacterId(node);
        var (parent1, parent2) = (GetCharacterId(node.Parent1), GetCharacterId(node.Parent2));
        if (self is not null && (self == parent1 || self == parent2))
        {
            yield return PedigreeProblem.ParentIsChild;
        }

        if (parent1 is not null && parent1 == parent2)
        {
            yield return PedigreeProblem.SameParents;
        }
    }

    /// <summary>開始時の継承では A までしか上がらない。</summary>
    private static Aptitude Raise(Aptitude initial, int steps) =>
        initial <= Aptitude.A ? initial : (Aptitude)Math.Max((int)Aptitude.A, (int)initial - steps);

    private int? GetCharacterId(PedigreeNode? node) =>
        node?.CharacterCardId is { } id ? cards.GetCharacter(id).CharacterId : null;

    private AffinityParent ToAffinityParent(PedigreeNode? node) =>
        new(GetCharacterId(node), GetCharacterId(node?.Parent1), GetCharacterId(node?.Parent2));
}
