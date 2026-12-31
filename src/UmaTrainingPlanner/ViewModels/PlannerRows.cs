using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>1 種類の効果の量と時間。効果が続けて働くときは、順に並べる。</summary>
public sealed class EffectCell(IReadOnlyList<EffectValue> values)
{
    /// <summary>効果量の合計。並べ替えに使う。</summary>
    public double? Value { get; } = values.Count == 0 ? null : values.Sum(v => v.Value);

    /// <summary>最も長い時間。並べ替えに使う。常時は最も長いものとする。</summary>
    public double? Duration { get; } = values.Count == 0 ? null : values.Max(v => v.Duration ?? double.MaxValue);

    public string ValueText { get; } = string.Join("→", values.Select(v => v.Value.ToString("0.###")));

    /// <summary>1000m あたりの秒数。</summary>
    public string DurationText { get; } = string.Join("→", values.Select(v => v.Duration?.ToString("0.0##") ?? "常時"));
}

/// <summary>発動できる順位。順位の条件が続くときは、順に並べる。</summary>
public sealed class RankCell
{
    public RankCell(IReadOnlyList<RankCondition> conditions, int runners)
    {
        RankRange[] ranges = [.. conditions.Select(c => c.Get(runners)).OfType<RankRange>()];
        Text = string.Join("→", ranges.Select(GetText).Distinct());
        SortKey = ranges.Length == 0 ? null
            : ranges[0].Ranks.Count == 0 ? int.MaxValue
            : ranges[0].Ranks[0] * 100 + ranges[0].Ranks[^1];
    }

    /// <summary>順位。順位を問わなければ空。</summary>
    public string Text { get; }

    /// <summary>並べ替えに使う値。順位を問わなければ null。</summary>
    public int? SortKey { get; }

    private static string GetText(RankRange range)
    {
        var parts = new List<string>();
        for (int i = 0, start = 0; i < range.Ranks.Count; i++)
        {
            if (i + 1 == range.Ranks.Count || range.Ranks[i + 1] != range.Ranks[i] + 1)
            {
                parts.Add(i == start ? $"{range.Ranks[i]}" : $"{range.Ranks[start]}～{range.Ranks[i]}");
                start = i + 1;
            }
        }

        return (parts.Count == 0 ? "不可" : string.Join("、", parts)) + (range.IsKept ? "維持" : "");
    }
}

/// <summary>スキル 1 つの行。</summary>
public sealed partial class SkillRowViewModel : ObservableObject
{
    private readonly Action<SkillRowViewModel, bool> _toggle;
    private readonly Action<SkillRowViewModel, TargetPriority> _prioritize;
    private bool _isTarget;

    public SkillRowViewModel(SkillGain gain, string mainText, string farmText, string scenarioText, CharacterChoice? owner,
        Action<SkillRowViewModel, bool> toggle, Action<SkillRowViewModel, TargetPriority> prioritize)
    {
        _toggle = toggle;
        _prioritize = prioritize;
        Priority = gain.Priority;
        Owner = owner;
        ScenarioText = scenarioText;
        EffectGroups = gain.Skill.EffectGroups;
        Gain = gain;
        MainText = mainText;
        FarmText = farmText;
        _isTarget = gain.IsTarget;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Average), nameof(PerSkillPoint), nameof(MainKind), nameof(IsOverridden), nameof(Marks), nameof(ToolTip))]
    [NotifyPropertyChangedFor(nameof(TargetSpeed), nameof(CurrentSpeed), nameof(Acceleration), nameof(ChampionsMeetingRank), nameof(LeagueOfHeroesRank))]
    public partial SkillGain Gain { get; private set; }

    /// <summary>新しい結果にする。手で決めたことにはならない。</summary>
    public void Update(SkillGain gain, string mainText, string farmText)
    {
        Gain = gain;
        MainText = mainText;
        FarmText = farmText;
        if (SetProperty(ref _isTarget, gain.IsTarget, nameof(IsTarget)))
        {
            OnPropertyChanged(nameof(PriorityKey));
        }

        Priority = gain.Priority;
    }

    public Skill Skill => Gain.Skill;

    public string Name => Skill.Name;

    /// <summary>継承固有の持ち主。継承固有でなければ null。</summary>
    public CharacterChoice? Owner { get; }

    /// <summary>継承固有の進化の印。進化でなければ空。名前は進化元と同じ。</summary>
    public string EvolvedMark => Skill.Form == SkillForm.InheritedEvolved ? "進化" : "";

    /// <summary>効果の分類。</summary>
    public SkillEffectGroups EffectGroups { get; }

    public string Form => Labels.Get(Skill.Form);

    public double Average => Gain.Evaluation.Bashin.Average;

    public int? SkillPoint => Gain.SkillPoint;

    public double? PerSkillPoint => Gain.SkillPoint is null ? null : Gain.PerSkillPoint;

    public EffectCell TargetSpeed => new(Gain.Evaluation.GetEffects(SkillEffect.Types.TargetSpeed));

    public EffectCell CurrentSpeed => new(Gain.Evaluation.GetEffects(SkillEffect.Types.CurrentSpeed));

    public EffectCell Acceleration => new(Gain.Evaluation.GetEffects(SkillEffect.Types.Acceleration));

    /// <summary>チャンピオンズミーティングで発動できる順位。</summary>
    public RankCell ChampionsMeetingRank => new(Gain.Evaluation.RankConditions, RankCondition.ChampionsMeetingRunners);

    /// <summary>リーグ オブ ヒーローズで発動できる順位。</summary>
    public RankCell LeagueOfHeroesRank => new(Gain.Evaluation.RankConditions, RankCondition.LeagueOfHeroesRunners);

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
                OnPropertyChanged(nameof(PriorityKey));
                _toggle(this, value);
            }
        }
    }

    /// <summary>狙うときの優先度。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PriorityKey))]
    public partial TargetPriority Priority { get; private set; }

    /// <summary>優先度の並べ替えに使う値。狙わなければ null。</summary>
    public TargetPriority? PriorityKey => IsTarget ? Priority : null;

    /// <summary>優先度を、中・高・低の順に切り替える。</summary>
    [RelayCommand]
    private void SwitchPriority()
    {
        Priority = Priority switch
        {
            TargetPriority.Middle => TargetPriority.High,
            TargetPriority.High => TargetPriority.Low,
            _ => TargetPriority.Middle,
        };
        _prioritize(this, Priority);
    }

    /// <summary>注意の印。ラ=区間の中のどこか、展=展開などに左右される、他=バ身に入らない効果、推=条件が推定。</summary>
    public string Marks => Labels.GetMarks(Gain.Evaluation);

    public string ToolTip => (Owner is null ? "" : $"{Owner.Name} の{Form}\n")
        + Skill.Description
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

    /// <summary>指定した脚質の中で、収益の最も大きいものを採用する。指定が無いか、得意でなければ、そのまま。</summary>
    public CharacterGainViewModel Prefer(IReadOnlyCollection<Strategy> strategies) =>
        strategies.Contains(_gain.Strategy) || !gains.Any(g => strategies.Contains(g.Strategy)) ? this
        : new([.. gains.OrderByDescending(g => strategies.Contains(g.Strategy))]);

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
public sealed record CoverageRow(
    int SkillId, string Name, double Weight, AvailabilityKind Kind, string Cards, TargetPriority Priority);

/// <summary>因子周回で狙うスキル 1 つ。</summary>
public sealed record TargetSkill(int SkillId, string Name, TargetPriority Priority);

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
