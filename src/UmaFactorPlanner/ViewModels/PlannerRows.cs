using CommunityToolkit.Mvvm.ComponentModel;
using UmaFactorPlanner.Core.Decks;
using UmaFactorPlanner.Core.Planning;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.ViewModels;

/// <summary>スキル 1 つの行。</summary>
public sealed partial class SkillRowViewModel : ObservableObject
{
    private readonly Action<SkillRowViewModel, bool> _toggle;
    private bool _isTarget;

    public SkillRowViewModel(SkillGain gain, string mainText, string farmText, string scenarioText, Action<SkillRowViewModel, bool> toggle)
    {
        _toggle = toggle;
        ScenarioText = scenarioText;
        EffectGroups = gain.Skill.EffectGroups;
        Gain = gain;
        MainText = mainText;
        FarmText = farmText;
        _isTarget = gain.IsTarget;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Average), nameof(PerSkillPoint), nameof(MainKind), nameof(IsOverridden), nameof(Marks), nameof(ToolTip))]
    public partial SkillGain Gain { get; private set; }

    /// <summary>新しい結果にする。手で決めたことにはならない。</summary>
    public void Update(SkillGain gain, string mainText, string farmText)
    {
        Gain = gain;
        MainText = mainText;
        FarmText = farmText;
        SetProperty(ref _isTarget, gain.IsTarget, nameof(IsTarget));
    }

    public Skill Skill => Gain.Skill;

    public string Name => Skill.Name;

    /// <summary>効果の分類。</summary>
    public SkillEffectGroups EffectGroups { get; }

    public string Form => Labels.Get(Skill.Form);

    public double Average => Gain.Evaluation.Bashin.Average;

    public int? SkillPoint => Gain.SkillPoint;

    public double? PerSkillPoint => Gain.SkillPoint is null ? null : Gain.PerSkillPoint;

    /// <summary>本育成での取得。</summary>
    [ObservableProperty]
    public partial string MainText { get; private set; }

    public AvailabilityKind MainKind => Gain.Main.Kind;

    /// <summary>因子周回の編成での取得。</summary>
    [ObservableProperty]
    public partial string FarmText { get; private set; }

    /// <summary>取れる育成シナリオの名前。無ければ空。</summary>
    public string ScenarioText { get; }

    /// <summary>白因子で得られるか(狙えるか)。</summary>
    public bool CanTarget => Gain.HasFactor;

    /// <summary>手で決めたか。</summary>
    public bool IsOverridden => Gain.Override is not null;

    /// <summary>因子周回で狙うか。変えると、手で決めたことになる。</summary>
    public bool IsTarget
    {
        get => _isTarget;
        set
        {
            if (SetProperty(ref _isTarget, value))
            {
                _toggle(this, value);
            }
        }
    }

    /// <summary>注意の印。ラ=区間の中のどこか、展=展開などに左右される、他=バ身に入らない効果、推=条件が推定。</summary>
    public string Marks => string.Concat(
        Gain.Evaluation.IsRandom ? "ラ" : "",
        Gain.Evaluation.Assumptions.Count > 0 ? "展" : "",
        Gain.Evaluation.HasOtherEffects ? "他" : "",
        Skill.ConditionSource == ConditionSource.Restored ? "推" : "");

    public string ToolTip => Skill.Description
        + (Gain.Evaluation.Zone.Count == 0 ? "" : $"\n発動区間 {Gain.Evaluation.Zone[0].Start:F0}〜{Gain.Evaluation.Zone[^1].End:F0}m")
        + $"\n最速 {Gain.Evaluation.Bashin.Earliest:F2} / 最遅 {Gain.Evaluation.Bashin.Latest:F2} / 最大 {Gain.Evaluation.Bashin.Best:F2}"
        + (Gain.Evaluation.Assumptions.Count == 0 ? "" : $"\n満たす前提の条件 {string.Join("、", Gain.Evaluation.Assumptions)}")
        + (ScenarioText.Length == 0 ? "" : $"\n取れるシナリオ {ScenarioText}");
}

/// <summary>候補のカードのスキル 1 つ。</summary>
public sealed record CandidateSkill(string Name, double Points, double Bashin, int? SkillPoint, string Source, bool IsCovered);

/// <summary>因子周回の候補のカード。</summary>
/// <param name="Points">点数。</param>
/// <param name="AllPoints">編成に関わらない点数。</param>
/// <param name="HintText">ヒントのうち狙うスキルの割合。</param>
public sealed record CandidateViewModel(
    SupportChoice Choice, double Points, double AllPoints, string HintText, IReadOnlyList<CandidateSkill> Skills);

/// <summary>因子周回の編成での、狙うスキル 1 つ。</summary>
public sealed record CoverageRow(int SkillId, string Name, double Weight, AvailabilityKind Kind, string Cards);

/// <summary>逆引きした、スキルを得られるサポートカード。</summary>
/// <param name="Kind">得やすさ。</param>
/// <param name="SourceText">入手先。</param>
/// <param name="ToolTip">カード名とイベント名。</param>
/// <param name="DeckText">入れている編成。無ければ空。</param>
public sealed record SkillSupport(
    SupportChoice Choice, AvailabilityKind Kind, string SourceText, string ToolTip, string DeckText);

/// <summary>逆引きした、スキルを得られる育成シナリオ。</summary>
/// <param name="ToolTip">イベントと条件。</param>
public sealed record SkillScenario(string Name, string ToolTip);
