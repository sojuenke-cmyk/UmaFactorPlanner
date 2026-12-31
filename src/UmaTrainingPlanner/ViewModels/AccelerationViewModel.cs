using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>
/// 終盤の加速の ViewModel。
/// 発動するスキルを並べ、同時に働く条件での、加速による収益と、現在速度の推移を出す。
/// </summary>
public sealed partial class AccelerationViewModel : ObservableObject
{
    private const double MinimumGain = 0.005;
    private const double MaximumSeconds = 60;

    private static readonly TimeSpan ConditionDelay = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan RowDelay = TimeSpan.FromMilliseconds(60);

    private readonly CourseCatalog _courses;
    private readonly SkillCatalog _skills;
    private readonly CharacterGainCalculator _characterGains;
    private readonly PlannerViewModel _planner;
    private readonly AccelerationRowViewModel _conservedPower;
    private readonly AccelerationRowViewModel _duel;
    private CancellationTokenSource? _source;
    private Course? _course;
    private AccelerationResult? _result;
    private IReadOnlyList<AccelerationCandidate> _candidates = [];
    private int? _characterCardId;
    private bool _needsRebuild = true;
    private bool _loading;

    public AccelerationViewModel(
        CourseCatalog courses, SkillCatalog skills, CharacterGainCalculator characterGains, CharacterChoices characters,
        RaceEventCatalog events, PlannerViewModel planner)
    {
        _courses = courses;
        _skills = skills;
        _characterGains = characterGains;
        _planner = planner;
        // 作り終えるまでは、行の設定が変わっても計算しない。
        _loading = true;
        _conservedPower = new(AccelerationRowKind.ConservedPower, 0, "システム", OnRowChanged);
        _duel = new(AccelerationRowKind.Duel, 0, "システム", OnRowChanged) { IsEnabled = false };
        Rows = [_conservedPower, _duel];
        Condition = new(courses, events);
        Character = new(characters, hasFilter: true);
        Condition.PropertyChanged += OnConditionChanged;
        Character.PropertyChanged += OnCharacterChanged;
        EffectGroups =
        [
            new(SkillEffectGroups.Acceleration, "加速", FilterCandidates), new(SkillEffectGroups.Speed, "速度", FilterCandidates),
            new(SkillEffectGroups.Green, "緑", FilterCandidates),
        ];
        _loading = false;
    }

    public ConditionViewModel Condition { get; }

    public CharacterPickerViewModel Character { get; }

    /// <summary>固有スキルの Lv。</summary>
    [ObservableProperty]
    public partial int UniqueLevel { get; set; } = FactorPlan.MaxUniqueLevel;

    /// <summary>タブを開いているか。初めて開いたときに、因子周回の条件を写す。</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>脚色十分の持続時間(秒)。</summary>
    [ObservableProperty]
    public partial double ConservedPowerDuration { get; set; } = 3;

    [ObservableProperty]
    public partial bool StaminaBattle { get; set; } = true;

    [ObservableProperty]
    public partial bool FullThrottle { get; set; } = true;

    /// <summary>計算に入れるもの。育成ウマ娘のスキル、手で加えたスキル、システムの効果の順。</summary>
    public ObservableCollection<AccelerationRowViewModel> Rows { get; }

    /// <summary>選んだ行。除いたときの走行を、グラフで比べる。</summary>
    [ObservableProperty]
    public partial AccelerationRowViewModel? SelectedRow { get; set; }

    /// <summary>有効なものすべての収益。</summary>
    [ObservableProperty]
    public partial string TotalText { get; private set; } = "";

    /// <summary>1 つずつの収益の合計との差。</summary>
    [ObservableProperty]
    public partial string OverlapText { get; private set; } = "";

    /// <summary>加速にかかる時間。</summary>
    [ObservableProperty]
    public partial string TimeText { get; private set; } = "";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>グラフ。計算していなければ null。</summary>
    [ObservableProperty]
    public partial RaceChartData? Chart { get; private set; }

    /// <summary>グラフにコース全体を出すか。出さなければ、終盤の加速だけ。</summary>
    [ObservableProperty]
    public partial bool ShowWholeCourse { get; set; }

    /// <summary>候補の、名前での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>候補の、効果での絞り込み。何も選ばなければすべて。</summary>
    public IReadOnlyList<FilterOption<SkillEffectGroups>> EffectGroups { get; }

    /// <summary>加えられるスキル。加えたときの収益の大きい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccelerationCandidate> Candidates { get; private set; } = [];

    [ObservableProperty]
    public partial AccelerationCandidate? SelectedCandidate { get; set; }

    /// <summary>裏で行っている計算。</summary>
    public Task Refreshing { get; private set; } = Task.CompletedTask;

    /// <summary>因子周回の条件と、本育成のウマ娘を写す。</summary>
    [RelayCommand]
    private void Import()
    {
        var plan = _planner.CreatePlan();
        _loading = true;
        Condition.Load(plan);
        UniqueLevel = plan.UniqueLevel;
        Character.Select(plan.CharacterCardId);
        _loading = false;
        Refresh(rebuild: true);
    }

    /// <summary>スキルを加える。加えてあれば、その行を選ぶ。</summary>
    [RelayCommand]
    private void Add(AccelerationCandidate? candidate)
    {
        if (candidate is null)
        {
            return;
        }

        var row = Rows.FirstOrDefault(r => r.Option?.Skill.Id == candidate.Skill.Id);
        if (row is null)
        {
            row = new(AccelerationRowKind.Added, candidate.Skill.Id, Labels.Get(candidate.Skill.Form), OnRowChanged);
            row.Update([new(candidate.Skill, candidate.Placement, 0)]);
            Rows.Insert(Rows.IndexOf(_conservedPower), row);
            FilterCandidates();
            Refresh();
        }

        SelectedRow = row;
    }

    [RelayCommand]
    private void Remove(AccelerationRowViewModel? row)
    {
        if (row is { CanRemove: true } && Rows.Remove(row))
        {
            FilterCandidates();
            Refresh();
        }
    }

    /// <summary>手で加えたスキルを、すべて外す。</summary>
    [RelayCommand]
    private void ClearAdded()
    {
        foreach (var row in Rows.Where(r => r.CanRemove).ToArray())
        {
            Rows.Remove(row);
        }

        FilterCandidates();
        Refresh();
    }

    /// <summary>グラフで比べるのをやめる。</summary>
    [RelayCommand]
    private void ClearSelection() => SelectedRow = null;

    partial void OnIsActiveChanged(bool value)
    {
        if (value && _result is null && Refreshing.IsCompleted)
        {
            Import();
        }
    }

    partial void OnUniqueLevelChanged(int value) => Refresh(rebuild: true);

    partial void OnConservedPowerDurationChanged(double value) => Refresh();

    partial void OnStaminaBattleChanged(bool value) => Refresh();

    partial void OnFullThrottleChanged(bool value) => Refresh();

    partial void OnSelectedRowChanged(AccelerationRowViewModel? value) => Refresh();

    partial void OnShowWholeCourseChanged(bool value) => UpdateChart();

    partial void OnSearchTextChanged(string value) => FilterCandidates();

    private void OnConditionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ConditionViewModel.Note) or nameof(ConditionViewModel.Track)
            or nameof(ConditionViewModel.TrackCourses) or nameof(ConditionViewModel.SelectedCourse)))
        {
            Refresh(rebuild: true, ConditionDelay);
        }
    }

    private void OnCharacterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CharacterPickerViewModel.Selected))
        {
            Refresh(rebuild: true);
        }
    }

    private void OnRowChanged() => Refresh(rebuild: false, RowDelay);

    /// <param name="rebuild">条件が変わり、スキルの発動を調べ直すか。</param>
    /// <param name="delay">続けて変わるのを待つ時間。</param>
    private void Refresh(bool rebuild = false, TimeSpan delay = default)
    {
        _needsRebuild |= rebuild;
        if (!_loading)
        {
            Refreshing = RefreshAsync(delay);
        }
    }

    /// <summary>計算し直す。新しい計算が始まったら、前のものはやめる。</summary>
    private async Task RefreshAsync(TimeSpan delay)
    {
        _source?.Cancel();
        var source = _source = new();
        var token = source.Token;
        if (Condition.GetError() is { Length: > 0 } error)
        {
            Message = error;
            return;
        }

        if (ConservedPowerDuration is not (>= 0 and <= MaximumSeconds))
        {
            Message = $"脚色十分の時間は 0～{MaximumSeconds} 秒で入力してください";
            return;
        }

        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
                if (token.IsCancellationRequested)
                {
                    return;
                }
            }

            if (_needsRebuild)
            {
                Message = "計算しています";
                await RebuildAsync(token);
                if (token.IsCancellationRequested)
                {
                    return;
                }
            }

            await CalculateAsync(_course!, token);
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            Message = $"計算できませんでした: {e.GetBaseException().Message}";
        }
    }

    /// <summary>条件に合わせて、スキルの発動を調べ直す。</summary>
    private async Task RebuildAsync(CancellationToken token)
    {
        var plan = Condition.Apply(new() { Id = Guid.Empty, Name = "", CourseId = 0, UniqueLevel = UniqueLevel });
        var card = Character.Selected?.Card;
        var added = Rows.Where(r => r.Kind == AccelerationRowKind.Added).Select(r => _skills.Get(r.Key)).ToArray();
        var course = await Task.Run(() => CreateCourse(plan, card, added));
        if (token.IsCancellationRequested)
        {
            return;
        }

        _course = course;
        _needsRebuild = false;
        _loading = true;
        if (_characterCardId != card?.Id)
        {
            foreach (var row in Rows.Where(r => r.Kind == AccelerationRowKind.Character).ToArray())
            {
                Rows.Remove(row);
            }

            for (var i = 0; i < course.Character.Count; i++)
            {
                var level = course.Character[i].Level;
                Rows.Insert(i, new(AccelerationRowKind.Character, level, level == 0 ? "固有" : $"覚醒 Lv{level}", OnRowChanged));
            }

            _characterCardId = card?.Id;
        }

        for (var i = 0; i < course.Character.Count; i++)
        {
            Rows[i].Update(course.Character[i].Options);
        }

        foreach (var row in Rows.Where(r => r.Kind == AccelerationRowKind.Added))
        {
            row.Update([course.Added[row.Key]]);
        }

        _duel.UpdateDuel(ActivationZone.FinalStraight(course.Context.Course).Segments);
        _loading = false;
    }

    private Course CreateCourse(FactorPlan plan, CharacterCard? card, IReadOnlyList<Skill> added)
    {
        var context = plan.CreateContext(_courses);
        var resolver = new ActivationResolver(context);
        var evaluator = new Lazy<SkillEvaluator>(() => new(context));
        var placements = new ConcurrentDictionary<int, SkillPlacement?>();
        SkillPlacement? Place(Skill skill) => placements.GetOrAdd(skill.Id, _ => SkillPlacement.Create(skill, resolver));

        (int, IReadOnlyList<AccelerationOption>)[] character = card is null ? [] :
        [
            .. _characterGains.GetSkills(card, s => evaluator.Value.Evaluate(s, plan.UniqueLevel) is { CanActivate: true } e ? e : null)
                .Select(g => (g.Adopted.AwakeningLevel ?? 0, (IReadOnlyList<AccelerationOption>)
                    [.. g.All.Select(s => new AccelerationOption(s.Skill, Place(s.Skill), s.Bashin))])),
        ];
        return new(
            context,
            character,
            added.ToDictionary(s => s.Id, s => new AccelerationOption(s, Place(s), 0)),
            [
                .. _skills.Skills
                    .Where(s => s.Form is SkillForm.Common or SkillForm.Rare or SkillForm.ScenarioEvolved || s.IsInherited)
                    .Where(s => !s.IsSpecial)
                    .Where(s => (s.EffectGroups & (SkillEffectGroups.Acceleration | SkillEffectGroups.Speed | SkillEffectGroups.Green)) != 0)
                    .Select(s => (s, Place(s)))
                    .Where(x => x.Item2 is not null)
                    .Select(x => new AccelerationCandidate(x.s, x.Item2!, _planner.GetInheritedOwner(x.s), 0)),
            ]);
    }

    private async Task CalculateAsync(Course course, CancellationToken token)
    {
        var options = new AccelerationOptions
        {
            ConservedPowerDuration = ConservedPowerDuration, StaminaBattle = StaminaBattle, FullThrottle = FullThrottle,
        };
        var (rows, inactive) = (new List<AccelerationRowViewModel>(), new List<AccelerationRowViewModel>());
        var sources = new List<AccelerationSource>();
        foreach (var row in Rows)
        {
            if (row.CreateSource(UniqueLevel) is { } item)
            {
                rows.Add(row);
                sources.Add(item);
            }
            else
            {
                inactive.Add(row);
            }
        }

        var selected = SelectedRow is null ? -1 : rows.IndexOf(SelectedRow);
        var calculator = new AccelerationCalculator(course.Context, options);
        var result = await RunAsync(() => calculator.Calculate(sources, selected < 0 ? null : selected, token));
        if (result is null || token.IsCancellationRequested)
        {
            return;
        }

        _result = result;
        foreach (var (row, gain) in rows.Zip(result.Gains))
        {
            row.Gain = gain;
        }

        inactive.ForEach(r => r.Gain = null);
        Message = "";
        UpdateSummary(result);
        UpdateChart();

        var candidates = course.Candidates;
        var additions = await RunAsync(() => calculator.CalculateAdditions(
            sources, [.. candidates.Select(c => AccelerationSource.Skill(c.Placement, AccelerationSource.GetDefaultPositions(c.Placement)))], token));
        if (additions is not null && !token.IsCancellationRequested)
        {
            _candidates = [.. candidates.Zip(additions, (c, gain) => c with { Gain = gain }).OrderByDescending(c => c.Gain)];
            FilterCandidates();
        }
    }

    /// <summary>裏で計算する。中止したら null で、後は新しい計算に任せる。</summary>
    private static Task<T?> RunAsync<T>(Func<T> calculate)
        where T : class => Task.Run(() =>
    {
        try
        {
            return calculate();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    });

    private void UpdateSummary(AccelerationResult result)
    {
        var alone = Rows.Where(r => r is { IsEnabled: true, Gain: not null }).Sum(r => r.Gain!.Alone);
        TotalText = $"{result.Total:F2} バ身";
        OverlapText = $"単体の合計 {alone:F2} バ身 → 重なりで {result.Total - alone:+0.00;-0.00;0.00}、上限 {result.Limit:F2} バ身(残り {result.Limit - result.Total:F2})";
        TimeText = $"加速にかかる時間 {GetText(result.Bare)} → {GetText(result.Full)}";

        static string GetText(RaceResult run) => run is { FullSpeedTime: { } time, FullSpeedPosition: { } position }
            ? $"{time:F2} 秒({position:F0}m まで)" : "届かない";
    }

    private void UpdateChart()
    {
        if (_result is not { } result || _course is not { } built)
        {
            return;
        }

        var course = built.Context.Course;
        var reached = result.Bare.FullSpeedPosition ?? course.Distance;
        Segment range = ShowWholeCourse ? new(0, course.Distance)
            : new(course.FinalStart - course.SectionLength * 2, Math.Min(reached + course.SectionLength * 2, course.Distance));
        var series = new List<RaceChartSeries> { new(RaceChartRole.Bare, "効果なし", result.Bare.Samples) };
        if (result.Compared is { } compared && SelectedRow is { } row)
        {
            series.Add(new(RaceChartRole.Compared, $"「{row.Name}」{(row.IsEnabled ? "なし" : "あり")}", compared.Samples));
        }

        series.Add(new(RaceChartRole.Full, "有効なものすべて", result.Full.Samples));
        Chart = new(
            course,
            range,
            result.SpurtSpeed,
            series,
            [
                .. Rows.Where(r => r is { IsEnabled: true, Gain: not null })
                    .Select(r => new RaceChartBar(
                        r.Name,
                        [.. r.Gain!.Activations.Select(a => new Segment(Math.Max(a.StartPosition, 0), a.EndPosition ?? course.Distance))],
                        r == SelectedRow))
                    .Where(b => b.Segments.Any(s => s.Start < range.End && s.End > range.Start)),
            ]);
    }

    private void FilterCandidates()
    {
        var groups = EffectGroups.Where(o => o.IsOn).Aggregate(SkillEffectGroups.None, (sum, o) => sum | o.Value);
        var used = Rows.Select(r => r.Option?.Skill.Id).ToHashSet();
        var text = SearchText.Trim();
        Candidates =
        [
            .. _candidates
                .Where(c => !used.Contains(c.Skill.Id) && (groups == SkillEffectGroups.None || (c.Skill.EffectGroups & groups) != 0))
                .Where(c => text.Length == 0 ? c.Gain >= MinimumGain
                    : c.Name.Contains(text, StringComparison.OrdinalIgnoreCase) || c.Owner?.Name.Contains(text, StringComparison.OrdinalIgnoreCase) == true),
        ];
    }

    /// <summary>条件に合わせて調べたもの。</summary>
    /// <param name="Character">育成ウマ娘のスキル。覚醒 Lv(固有は 0)と、選べるもの。</param>
    /// <param name="Added">手で加えたスキル。</param>
    /// <param name="Candidates">加えられるスキル。</param>
    private sealed record Course(
        RaceContext Context,
        IReadOnlyList<(int Level, IReadOnlyList<AccelerationOption> Options)> Character,
        IReadOnlyDictionary<int, AccelerationOption> Added,
        IReadOnlyList<AccelerationCandidate> Candidates);
}
