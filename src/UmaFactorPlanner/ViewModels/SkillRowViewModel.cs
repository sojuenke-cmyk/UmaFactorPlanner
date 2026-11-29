using CommunityToolkit.Mvvm.ComponentModel;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.ViewModels;

/// <summary>入手先の 1 種類。</summary>
public sealed record SkillSourceGroup(string Name, IReadOnlyList<string> Cards);

/// <summary>評価したスキル 1 つの行。</summary>
public sealed partial class SkillRowViewModel : ObservableObject
{
    public SkillRowViewModel(
        SkillEvaluation evaluation, FactorDefinition? factor, IReadOnlyList<SkillSource> sources, CardCatalog cards, bool isWanted)
    {
        Evaluation = evaluation;
        Factor = factor;
        Sources = sources;
        Cards = cards;
        IsWanted = isWanted;
    }

    public SkillEvaluation Evaluation { get; }

    /// <summary>得られる因子。無ければ null。</summary>
    public FactorDefinition? Factor { get; }

    public IReadOnlyList<SkillSource> Sources { get; }

    private CardCatalog Cards { get; }

    public Skill Skill => Evaluation.Skill;

    public string Name => Skill.Name;

    public string Form => Labels.Get(Skill.Form);

    public double Average => Evaluation.Bashin.Average;

    public double Earliest => Evaluation.Bashin.Earliest;

    public double Latest => Evaluation.Bashin.Latest;

    public double Best => Evaluation.Bashin.Best;

    /// <summary>回復量(%)。無ければ null。</summary>
    public double? Recovery => Evaluation.Recovery == 0 ? null : Evaluation.Recovery * 100;

    /// <summary>発動しうる区間。</summary>
    public string Zone => Evaluation.Zone.Count == 0
        ? ""
        : $"{Evaluation.Zone[0].Start:F0}〜{Evaluation.Zone[^1].End:F0}m";

    /// <summary>注意の印。ラ=区間の中のどこか、展=展開などに左右される、他=バ身に入らない効果、推=条件が推定。</summary>
    public string Marks => string.Concat(
        Evaluation.IsRandom ? "ラ" : "",
        Evaluation.Assumptions.Count > 0 ? "展" : "",
        Evaluation.HasOtherEffects ? "他" : "",
        Skill.ConditionSource == ConditionSource.Restored ? "推" : "");

    public string Assumptions => string.Join("、", Evaluation.Assumptions);

    public bool CanWant => Factor is not null;

    [ObservableProperty]
    public partial bool IsWanted { get; set; }

    /// <summary>入手先の種類ごとのカード。</summary>
    public IReadOnlyList<SkillSourceGroup> SourceGroups =>
        [.. Sources.GroupBy(s => s.Kind).OrderBy(g => g.Key).Select(g => new SkillSourceGroup(
            Labels.Get(g.Key), [.. g.Select(GetName).Where(n => n.Length > 0).Distinct()]))];

    private string GetName(SkillSource source) => (source.Kind, source.CardId) switch
    {
        (_, null) => "",
        (SkillSourceKind.SupportHint or SkillSourceKind.SupportEvent, { } id) => GetSupport(Cards.GetSupport(id)),
        (_, { } id) => GetCharacter(Cards.GetCharacter(id), source.Level),
    };

    private static string GetSupport(SupportCard card) => $"{card.Rarity} {card.Title} {card.Name}";

    private static string GetCharacter(CharacterCard card, int level) =>
        $"{card.Title} {card.CharacterName}" + (level > 0 ? $"(Lv{level})" : "");
}
