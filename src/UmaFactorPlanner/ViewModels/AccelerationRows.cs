using CommunityToolkit.Mvvm.ComponentModel;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.ViewModels;

/// <summary>加速の行の種類。</summary>
public enum AccelerationRowKind
{
    /// <summary>育成ウマ娘の固有・覚醒・進化スキル。</summary>
    Character,

    /// <summary>手で加えたスキル。</summary>
    Added,

    /// <summary>脚色十分。</summary>
    ConservedPower,

    /// <summary>追い比べ。</summary>
    Duel,
}

/// <summary>行で選べるスキル。</summary>
/// <param name="Placement">コースでの発動。発動しなければ null。</param>
/// <param name="Bashin">1 つだけ発動したときのバ身。手で加えたスキルでは 0。</param>
public sealed record AccelerationOption(Skill Skill, SkillPlacement? Placement, double Bashin)
{
    public string Text => Skill.Name
        + (Skill.Form == SkillForm.Evolved ? "" : Skill.Form == SkillForm.Unique ? "" : $"({Labels.Get(Skill.Form)})")
        + (Placement is null ? " 発動しない" : "");
}

/// <summary>1 回の発動の位置。</summary>
public sealed partial class AccelerationLinkViewModel(
    string label, IReadOnlyList<Segment> zone, bool isAdjustable, double position, Action changed) : ObservableObject
{
    private double _position = position;

    /// <summary>何回目の発動か。1 回だけなら空。</summary>
    public string Label { get; } = label;

    public double Minimum { get; } = zone[0].Start;

    public double Maximum { get; } = zone[^1].End;

    /// <summary>位置を変えられるか。決まっていれば変えられない。</summary>
    public bool IsAdjustable { get; } = isAdjustable;

    /// <summary>手で位置を変えたか。</summary>
    public bool IsAdjusted { get; private set; }

    /// <summary>発動する位置(m)。区間の外を指定すると、最も近い区間の中にする。</summary>
    public double Position
    {
        get => _position;
        set
        {
            var next = Snap(value);
            if (next == _position || !IsAdjustable)
            {
                // 入力した値を、今の位置に戻す。
                OnPropertyChanged();
                return;
            }

            _position = next;
            IsAdjusted = true;
            OnPropertyChanged();
            changed();
        }
    }

    public string ToolTip => IsAdjustable
        ? $"発動しうる区間 {string.Join("、", zone.Select(s => $"{s.Start:F0}～{s.End:F0}m"))}"
        : "発動する位置は決まっています";

    /// <summary>前の位置を引き継ぐ。区間の外なら引き継がない。</summary>
    public void Inherit(AccelerationLinkViewModel previous)
    {
        if (IsAdjustable && previous.IsAdjusted && Snap(previous.Position) == previous.Position)
        {
            _position = previous.Position;
            IsAdjusted = true;
        }
    }

    private double Snap(double value)
    {
        if (!double.IsFinite(value))
        {
            return _position;
        }

        return zone.Select(s => Math.Clamp(value, s.Start, s.End)).MinBy(p => Math.Abs(p - value));
    }
}

/// <summary>加速の計算に入れるもの 1 つ。</summary>
public sealed partial class AccelerationRowViewModel : ObservableObject
{
    private readonly Action _changed;
    private AccelerationOption? _option;
    private bool _isChosen;

    /// <param name="kind">種類。</param>
    /// <param name="key">育成ウマ娘のスキルでは覚醒 Lv(固有は 0)、手で加えたものではスキルの ID。</param>
    /// <param name="source">入手先などの名前。</param>
    /// <param name="changed">設定が変わったときの処理。</param>
    public AccelerationRowViewModel(AccelerationRowKind kind, int key, string source, Action changed)
    {
        _changed = changed;
        Kind = kind;
        Key = key;
        Source = source;
    }

    public AccelerationRowKind Kind { get; }

    public int Key { get; }

    public string Source { get; }

    /// <summary>手で外せるか。</summary>
    public bool CanRemove => Kind == AccelerationRowKind.Added;

    public string Name => Kind switch
    {
        AccelerationRowKind.ConservedPower => "脚色十分",
        AccelerationRowKind.Duel => "追い比べ",
        _ => Option?.Skill.Name ?? "",
    };

    public string ToolTip => Kind switch
    {
        AccelerationRowKind.ConservedPower => "終盤開始から、パワーが 1200 を超えた分だけ加速力が上がります",
        AccelerationRowKind.Duel => "最終直線で競り合うと、根性に応じて加速力と目標速度が上がります。加速力の分だけを数えます",
        _ => Option is null ? "" : Option.Skill.Description + (Option.Placement is null ? "\nこの条件では発動しません" : ""),
    };

    /// <summary>選べるスキル。先頭が、自動で選ぶもの。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOptions))]
    public partial IReadOnlyList<AccelerationOption> Options { get; private set; } = [];

    public bool HasOptions => Options.Count > 1;

    /// <summary>選んだスキル。システムの効果では null。</summary>
    public AccelerationOption? Option
    {
        get => _option;
        set
        {
            if (value is null || value == _option || !Options.Contains(value))
            {
                return;
            }

            _isChosen = true;
            SetOption(value, []);
            _changed();
        }
    }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; } = true;

    /// <summary>コースで発動しうるか。</summary>
    public bool CanActivate => Kind is AccelerationRowKind.ConservedPower or AccelerationRowKind.Duel ? CanActivateSystem : Option?.Placement is not null;

    /// <summary>発動の位置。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccelerationLinkViewModel> Links { get; private set; } = [];

    /// <summary>収益。計算していないか、発動しなければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Alone), nameof(Combined), nameof(Expected), nameof(RangeText), nameof(LossText))]
    public partial AccelerationGain? Gain { get; set; }

    /// <summary>ほかに何も働いていないときのバ身。</summary>
    public double? Alone => Gain?.Alone;

    /// <summary>有効なほかのものと同時に働くときのバ身。</summary>
    public double? Combined => Gain?.Combined;

    /// <summary>区間の中で均等に発動したときのバ身の平均。</summary>
    public double? Expected => Gain?.Expected;

    /// <summary>重なりで減った割合。</summary>
    public string LossText => Gain is { Alone: > 0.005 } gain ? $"{gain.Combined / gain.Alone - 1:+0%;-0%;0%}" : "";

    /// <summary>効果の働く区間。</summary>
    public string RangeText => !CanActivate ? "発動しない"
        : Gain is null || !IsEnabled ? ""
        : string.Join("\n", Gain.Activations.Select(a => $"{Math.Max(a.StartPosition, 0):F0}～{(a.EndPosition is { } end ? $"{end:F0}m" : "ゴール")}"));

    /// <summary>コースで、システムの効果が発動しうるか。</summary>
    private bool CanActivateSystem { get; set; } = true;

    /// <summary>条件に合わせて作り直す。手で選んだスキルと、動かした位置は、できる限り引き継ぐ。</summary>
    public void Update(IReadOnlyList<AccelerationOption> options)
    {
        var previous = Links;
        var id = _isChosen ? _option?.Skill.Id : null;
        var isSame = _option is not null;
        Options = options;
        var next = options.FirstOrDefault(o => o.Skill.Id == id) ?? options[0];
        isSame &= _option?.Skill.Id == next.Skill.Id;
        SetOption(next, isSame ? previous : []);
    }

    /// <summary>追い比べの位置を、コースに合わせる。</summary>
    public void UpdateDuel(IReadOnlyList<Segment> straight)
    {
        var previous = Links;
        CanActivateSystem = straight.Count > 0;
        Links = straight.Count == 0 ? [] : [new("", straight, true, straight[0].Start, _changed)];
        Inherit(previous);
        OnPropertyChanged(nameof(CanActivate));
    }

    /// <summary>計算に渡す形。発動しなければ null。</summary>
    public AccelerationSource? CreateSource(int uniqueLevel) => !CanActivate ? null : Kind switch
    {
        AccelerationRowKind.ConservedPower => AccelerationSource.ConservedPower(IsEnabled),
        AccelerationRowKind.Duel => AccelerationSource.Duel(Links[0].Position, IsEnabled),
        _ => AccelerationSource.Skill(Option!.Placement!, GetPositions(), uniqueLevel, IsEnabled),
    };

    /// <summary>続く発動が、前の発動より先にならないようにする。</summary>
    private IReadOnlyList<double> GetPositions()
    {
        var result = new List<double>();
        foreach (var link in Links)
        {
            result.Add(Math.Max(link.Position, result.Count == 0 ? 0 : result[^1]));
        }

        return result;
    }

    private void SetOption(AccelerationOption option, IReadOnlyList<AccelerationLinkViewModel> previous)
    {
        _option = option;
        if (option.Placement is { } placement)
        {
            var positions = AccelerationSource.GetDefaultPositions(placement);
            Links =
            [
                .. placement.Links.Zip(positions, (l, p) => (l.Range, Position: p)).Select((x, i) => new AccelerationLinkViewModel(
                    positions.Count == 1 ? "" : $"{(char)('①' + i)}", x.Range.Zone.Segments, x.Range.HasVariation, x.Position, _changed)),
            ];
        }
        else
        {
            Links = [];
        }

        Inherit(previous);
        OnPropertyChanged(nameof(Option));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(ToolTip));
        OnPropertyChanged(nameof(CanActivate));
        OnPropertyChanged(nameof(RangeText));
    }

    private void Inherit(IReadOnlyList<AccelerationLinkViewModel> previous)
    {
        foreach (var (link, before) in Links.Zip(previous))
        {
            link.Inherit(before);
        }
    }

    partial void OnIsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(RangeText));
        _changed();
    }
}

/// <summary>加えられるスキル 1 つ。</summary>
/// <param name="Owner">継承固有の持ち主。継承固有でなければ null。</param>
/// <param name="Gain">今の組み合わせに加えたときのバ身。</param>
public sealed record AccelerationCandidate(Skill Skill, SkillPlacement Placement, CharacterChoice? Owner, double Gain)
{
    public string Name => Skill.Name;

    public string Form => Labels.Get(Skill.Form);

    public string Detail => Owner is null ? Form : $"{Form} {Owner.Name}";

    public bool IsRandom => Placement.Links[0].Range.IsRandom;

    /// <summary>注意の印。</summary>
    public string Marks => (IsRandom ? "ラ" : "") + (Placement.Links.Any(l => l.Range.Assumptions.Count > 0) ? "展" : "");

    public string ToolTip => $"{Detail}\n{Skill.Description}\nダブルクリックで追加します";
}

/// <summary>グラフの線の役割。色を決める。</summary>
public enum RaceChartRole
{
    /// <summary>有効なものすべて。</summary>
    Full,

    /// <summary>何も働いていない走行。</summary>
    Bare,

    /// <summary>選んだものを除いた、または加えた走行。</summary>
    Compared,
}

/// <summary>グラフの線。</summary>
public sealed record RaceChartSeries(RaceChartRole Role, string Name, IReadOnlyList<RaceSample> Samples);

/// <summary>グラフの下に並べる、効果の働く区間。</summary>
public sealed record RaceChartBar(string Name, IReadOnlyList<Segment> Segments, bool IsSelected);

/// <summary>現在速度のグラフ。</summary>
/// <param name="Range">表示する範囲(m)。</param>
public sealed record RaceChartData(
    RaceCourse Course, Segment Range, double SpurtSpeed, IReadOnlyList<RaceChartSeries> Series, IReadOnlyList<RaceChartBar> Bars);
