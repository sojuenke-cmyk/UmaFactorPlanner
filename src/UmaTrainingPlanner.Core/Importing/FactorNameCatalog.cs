using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Core.Importing;

/// <summary>白因子の名前 1 つ。</summary>
/// <param name="SkillId">スキルの因子なら、そのスキル。レースやシナリオなどの因子なら null。</param>
public sealed record FactorName(string Name, int? SkillId);

/// <summary>白因子の名前の一覧。スキルの因子はスキルのデータから、他は同梱の一覧から作る。</summary>
public sealed class FactorNameCatalog(IReadOnlyList<FactorName> names)
{
    public IReadOnlyList<FactorName> Names { get; } = names;

    public static FactorNameCatalog Create(SkillCatalog skills)
    {
        FactorName[] fromSkills = [.. skills.Skills.Where(s => s.HasFactor).Select(s => new FactorName(s.Name, s.Id))];
        var known = fromSkills.Select(n => n.Name).ToHashSet();
        return new([.. fromSkills, .. CoreJson.ReadBuiltIn<string[]>("factor-names.json").Where(known.Add).Select(n => new FactorName(n, null))]);
    }
}
