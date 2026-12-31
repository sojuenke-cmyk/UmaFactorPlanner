using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>サポートカードで得るスキル 1 つ。</summary>
/// <param name="source">ヒントか、イベント名。</param>
/// <param name="isCounted">合計に数えるか。</param>
public sealed class SupportSkillRow(SupportSkill skill, string source, bool isCounted)
{
    public string Name => skill.Skill.Name;

    /// <summary>ヒントか、イベント名。</summary>
    public string Source => source;

    /// <summary>このスキルの後に取れる ◎。無ければ null。</summary>
    public SupportSkillRow? Upper { get; } = skill.Upper is { } upper ? new(upper, source, false) : null;

    /// <summary>今の条件で発動するか。</summary>
    public bool IsActive => skill.Evaluation is not null;

    /// <summary>金(レア)か。</summary>
    public bool IsRare => skill.Skill.Form == SkillForm.Rare;

    /// <summary>合計に数えるか。</summary>
    public bool IsCounted => isCounted;

    public double Bashin => skill.Bashin;

    public string BashinText => IsActive ? $"{Bashin:F2}" : "発動しない";

    public int? SkillPoint => skill.Skill.NeedSkillPoint;

    /// <summary>ヒントの Lv。イベントで得るものだけ。</summary>
    public string HintText => (skill.HintLevel > 0 ? $"Lv{skill.HintLevel}" : "") + (skill.IsCertain ? "" : "?");

    public string Marks => skill.Evaluation is { } evaluation ? Labels.GetMarks(evaluation) : "";

    public string ToolTip => $"{Name}({source})\n{skill.Skill.Description}"
        + (skill.Evaluation is { } evaluation ? Labels.GetDetail(evaluation) : "\nこの条件では発動しません")
        + (skill.IsCertain ? "" : "\n結果しだいで、得られないことがあります");
}

/// <summary>イベントの選択肢。</summary>
/// <param name="IsAdopted">合計に数えるか。</param>
public sealed record SupportChoiceRow(string Text, IReadOnlyList<SupportSkillRow> Skills, bool IsAdopted);

/// <summary>スキルを得るイベント。</summary>
public sealed record SupportEventRow(string Title, IReadOnlyList<SupportChoiceRow> Choices);

/// <summary>サポートカードの収益と、得るスキル。</summary>
public sealed class SupportGainViewModel(SupportSkillSet set)
{
    private IReadOnlyList<SupportSkillRow>? _hints;
    private IReadOnlyList<SupportEventRow>? _events;

    /// <summary>バ身の合計。</summary>
    public double Total => set.Total;

    public string Text => $"{Total:F2}";

    /// <summary>トレーニングのヒント。バ身の大きい順。発動しないものは後。</summary>
    public IReadOnlyList<SupportSkillRow> Hints => _hints ??=
        [.. set.Hints.Select(s => Create(s, "ヒント", true)).OrderByDescending(r => r.IsActive).ThenByDescending(r => r.Bashin)];

    /// <summary>スキルを得るイベント。</summary>
    public IReadOnlyList<SupportEventRow> Events => _events ??=
        [.. set.Events.Select(e => new SupportEventRow(e.Event.Title, [.. e.Choices.Select(c => new SupportChoiceRow(
            c.Text, [.. c.Skills.Select(s => Create(s, $"「{e.Event.Title}」", c.IsAdopted))], c.IsAdopted))]))];

    /// <summary>1 行ずつの内訳。イベントが先で、数えない選択肢も含む。</summary>
    public IReadOnlyList<SupportSkillRow> Rows =>
        [.. Events.SelectMany(e => e.Choices).OrderByDescending(c => c.IsAdopted).SelectMany(c => c.Skills), .. Hints];

    private SupportSkillRow Create(SupportSkill skill, string source, bool isAdopted) =>
        new(skill, source, isAdopted && set.Counted.Contains(skill.Skill.Id));
}
