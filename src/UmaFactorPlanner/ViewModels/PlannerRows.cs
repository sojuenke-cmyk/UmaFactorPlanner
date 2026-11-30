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
    public string Marks => Labels.GetMarks(Gain.Evaluation);

    public string ToolTip => Skill.Description
        + Labels.GetDetail(Gain.Evaluation)
        + (ScenarioText.Length == 0 ? "" : $"\n取れるシナリオ {ScenarioText}");
}

/// <summary>育成ウマ娘の収益の内訳の 1 行。</summary>
/// <param name="skill">スキル。</param>
/// <param name="isAdopted">合計に数えるか。</param>
/// <param name="hasOptions">採用しなかった進化先があるか。</param>
public sealed class CharacterSkillRow(CharacterSkill skill, bool isAdopted, bool hasOptions)
{
    public string Name => skill.Skill.Name;

    /// <summary>固有か、進化か、進化元の覚醒。</summary>
    public string Source => skill.AwakeningLevel is not { } level ? "固有"
        : skill.Skill.Form == SkillForm.Evolved ? $"進化 Lv{level}" : $"覚醒 Lv{level}";

    /// <summary>バ身。発動しなければ 0。</summary>
    public double Bashin => skill.Bashin;

    public string BashinText => skill.Evaluation is null ? "発動しない" : $"{Bashin:F2}";

    /// <summary>合計に数えるか。</summary>
    public bool IsAdopted => isAdopted;

    /// <summary>進化先が複数あるか、発動しないときの、採用したものの印。</summary>
    public string AdoptedMark => isAdopted && hasOptions ? "採用" : "";

    public string Marks => skill.Evaluation is { } evaluation ? Labels.GetMarks(evaluation) : "";

    public string ToolTip => skill.Skill.Description
        + (skill.Evaluation is { } evaluation ? Labels.GetDetail(evaluation) : "\nこの条件では発動しません")
        + (skill.Skill.Evolution is { } evolution
            ? string.Concat(evolution.ConditionGroups.Select(g => "\n進化条件: " + string.Join(" または ", g.Select(c => c.Text))))
            : "")
        + (skill is { AwakeningLevel: not null, Skill.Form: not SkillForm.Evolved } ? "\n進化スキルが発動しないので、進化元で数えます" : "");
}

/// <summary>育成ウマ娘の収益と内訳。</summary>
/// <param name="gains">得意な脚質ごとの収益。先頭を採用する。</param>
public sealed class CharacterGainViewModel(IReadOnlyList<CharacterGain> gains)
{
    private readonly CharacterGain _gain = gains[0];
    private IReadOnlyList<CharacterSkillRow>? _rows;

    /// <summary>バ身の合計。</summary>
    public double Total => _gain.Total;

    /// <summary>採用した脚質と、バ身の合計。</summary>
    public string Text => GetText(_gain);

    /// <summary>採用しなかった、得意な脚質の収益。無ければ空。</summary>
    public string OthersText => gains.Count == 1 ? "" : $"ほかの得意な脚質: {string.Join("、", gains.Skip(1).Select(GetText))}";

    /// <summary>内訳。ほかの進化先は、採用したものの後に続く。</summary>
    public IReadOnlyList<CharacterSkillRow> Rows => _rows ??=
        [.. _gain.Groups.SelectMany(g => g.All.Select(s => new CharacterSkillRow(s, s == g.Adopted, g.Others.Count > 0)))];

    /// <summary>合計に数えるものだけの、短い内訳。</summary>
    public string Summary => string.Join('\n', Rows
        .Where(r => r is { IsAdopted: true, Bashin: not 0 })
        .Select(r => $"{r.BashinText}  {r.Name}({r.Source})")
        .Prepend($"{Text} バ身"));

    private static string GetText(CharacterGain gain) => $"{Labels.GetName(Labels.Strategies, gain.Strategy)} {gain.Total:F2}";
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
