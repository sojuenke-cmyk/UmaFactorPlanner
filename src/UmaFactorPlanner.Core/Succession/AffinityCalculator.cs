namespace UmaFactorPlanner.Core.Succession;

/// <summary>相性の計算に使う、片方の親とその親(祖父母)。ウマ娘の ID で表し、決めていない枠は null。</summary>
public sealed record AffinityParent(int? Parent, int? Grandparent1 = null, int? Grandparent2 = null);

/// <summary>片方の親の側の相性。</summary>
/// <param name="Parent">育成ウマ娘と親。</param>
/// <param name="Grandparent1">育成ウマ娘・親・祖父母 1 の 3 人。</param>
/// <param name="Grandparent2">育成ウマ娘・親・祖父母 2 の 3 人。</param>
public sealed record ParentAffinity(int Parent, int Grandparent1, int Grandparent2)
{
    public int Total => Parent + Grandparent1 + Grandparent2;
}

/// <summary>相性の内訳。共通 G1 のボーナスは含まない。</summary>
/// <param name="Parent1">親 1 の側。</param>
/// <param name="Parent2">親 2 の側。</param>
/// <param name="BetweenParents">親同士。</param>
public sealed record AffinityResult(ParentAffinity Parent1, ParentAffinity Parent2, int BetweenParents)
{
    /// <summary>◎になる合計。</summary>
    public const int DoubleCircle = 151;

    /// <summary>○になる合計。</summary>
    public const int Circle = 51;

    public int Total => Parent1.Total + Parent2.Total + BetweenParents;

    /// <summary>継承元ごとの相性。発動率に使う。親は親同士と祖父母の分も含み、祖父母は自分の組だけ。</summary>
    public int GetIndividual(LegacySlot slot) => slot switch
    {
        LegacySlot.Parent1 => Parent1.Total + BetweenParents,
        LegacySlot.Grandparent11 => Parent1.Grandparent1,
        LegacySlot.Grandparent12 => Parent1.Grandparent2,
        LegacySlot.Parent2 => Parent2.Total + BetweenParents,
        LegacySlot.Grandparent21 => Parent2.Grandparent1,
        LegacySlot.Grandparent22 => Parent2.Grandparent2,
        _ => throw new ArgumentOutOfRangeException(nameof(slot)),
    };
}

/// <summary>関係性グループから相性を計算する。</summary>
public sealed class AffinityCalculator
{
    private readonly Dictionary<int, HashSet<SuccessionRelation>> _byCharacter = [];

    public AffinityCalculator(IReadOnlyList<SuccessionRelation> relations)
    {
        Relations = relations;
        foreach (var relation in relations)
        {
            foreach (var id in relation.CharacterIds)
            {
                if (!_byCharacter.TryGetValue(id, out var set))
                {
                    _byCharacter[id] = set = new(ReferenceEqualityComparer.Instance);
                }

                set.Add(relation);
            }
        }
    }

    public IReadOnlyList<SuccessionRelation> Relations { get; }

    /// <summary>同梱データを読み込む。</summary>
    public static AffinityCalculator LoadDefault() =>
        new(CoreJson.ReadEmbedded<SuccessionRelation[]>("succession-relations.json"));

    /// <summary>全員が属する関係性グループ。同じウマ娘が重なる組では成立しない。</summary>
    public IEnumerable<SuccessionRelation> GetShared(params int[] characterIds)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(characterIds.Length, 2);
        if (characterIds.Distinct().Count() != characterIds.Length)
        {
            return [];
        }

        var sets = characterIds.Select(id => _byCharacter.GetValueOrDefault(id) ?? []).OrderBy(s => s.Count).ToArray();
        return sets[0].Where(r => sets.Skip(1).All(s => s.Contains(r)));
    }

    /// <summary>2 人または 3 人の相性。</summary>
    public int GetPoint(params int[] characterIds) => GetShared(characterIds).Sum(r => r.Point);

    /// <summary>育成ウマ娘と、親 2 人・祖父母 4 人の相性。決めていない枠は 0 点。</summary>
    public AffinityResult Calculate(int trainee, AffinityParent parent1, AffinityParent parent2) => new(
        CalculateSide(trainee, parent1),
        CalculateSide(trainee, parent2),
        parent1.Parent is { } a && parent2.Parent is { } b ? GetPoint(a, b) : 0);

    private ParentAffinity CalculateSide(int trainee, AffinityParent side)
    {
        if (side.Parent is not { } parent)
        {
            return new(0, 0, 0);
        }

        return new(GetPoint(trainee, parent), WithGrandparent(side.Grandparent1), WithGrandparent(side.Grandparent2));

        int WithGrandparent(int? grandparent) => grandparent is { } id ? GetPoint(trainee, parent, id) : 0;
    }
}
