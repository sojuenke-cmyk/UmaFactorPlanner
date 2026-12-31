using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>
/// 因子周回の計画の ViewModel。
/// 条件からスキルの収益を出し、本育成で取れないものを狙い、因子周回のサポートカードを選ぶ。
/// </summary>
public sealed partial class PlannerViewModel : ObservableObject
{
    private const string EvaluatingMessage = "評価しています";

    private static readonly TimeSpan EvaluationDelay = TimeSpan.FromMilliseconds(400);

    private readonly PlanStore _store;
    private readonly CourseCatalog _courses;
    private readonly SkillCatalog _skills;
    private readonly DeckAnalyzer _analyzer;
    private readonly SupportScorer _scorer;
    private readonly TargetSelector _selector;
    private readonly CharacterGainCalculator _characterGains;
    private readonly SupportSkillCalculator _supportSkills;
    private readonly SupportChoices _supports;
    private readonly CharacterChoices _characters;
    private readonly Dictionary<int, CharacterChoice> _inheritedOwners;
    private readonly ScenarioCatalog _scenarios;
    private readonly IDialogService _dialogs;
    private Dictionary<int, bool> _overrides = [];
    private Dictionary<int, TargetPriority> _priorities = [];
    private IReadOnlyList<SkillEvaluation> _evaluations = [];
    private IReadOnlyList<SkillRowViewModel> _rows = [];
    private Dictionary<int, SkillRowViewModel> _rowById = [];
    private IReadOnlyDictionary<int, double> _weights = new Dictionary<int, double>();
    private CancellationTokenSource? _evaluation;
    private CancellationTokenSource? _characterEvaluation;
    private Guid _id = Guid.NewGuid();
    private int _refreshVersion;
    private bool _loading;
    private bool _isFirst = true;

    public PlannerViewModel(
        PlanStore store, CourseCatalog courses, SkillCatalog skills, DeckAnalyzer analyzer, SupportScorer scorer,
        TargetSelector selector, CharacterGainCalculator characterGains, SupportSkillCalculator supportSkills,
        SupportChoices supports, CharacterChoices characters,
        ScenarioCatalog scenarios, RaceEventCatalog events, IDialogService dialogs)
    {
        _store = store;
        _courses = courses;
        _skills = skills;
        _analyzer = analyzer;
        _scorer = scorer;
        _selector = selector;
        _characterGains = characterGains;
        _supportSkills = supportSkills;
        _supports = supports;
        _characters = characters;
        _inheritedOwners = characters.All
            .SelectMany(c => c.Card.UniqueSkillIds.Select(id => (Choice: c, skills.Get(id).InheritedSkillId)))
            .Where(x => x.InheritedSkillId is not null)
            .DistinctBy(x => x.InheritedSkillId)
            .ToDictionary(x => x.InheritedSkillId!.Value, x => x.Choice);
        _scenarios = scenarios;
        _dialogs = dialogs;
        Condition = new(courses, events);
        Character = new(characters, hasGain: true);
        MainDeck = new("本育成", supports);
        FarmDeck = new("因子周回", supports);
        _loading = true;
        MainScenario = GetScenario(MainScenarios, null);
        FarmScenario = GetScenario(FarmScenarios, null);
        _loading = false;
        Condition.PropertyChanged += OnConditionChanged;
        Character.PropertyChanged += OnCharacterChanged;
        MainDeck.Changed += (_, _) => RefreshTargets();
        FarmDeck.Changed += (_, _) => RefreshTargets();
        EffectGroups =
        [
            new(SkillEffectGroups.Green, "緑", Filter), new(SkillEffectGroups.Speed, "速度", Filter),
            new(SkillEffectGroups.Acceleration, "加速", Filter), new(SkillEffectGroups.Recovery, "回復", Filter),
            new(SkillEffectGroups.Hindrance, "妨害", Filter), new(SkillEffectGroups.Other, "その他", Filter),
        ];
        CandidateFilter.Changed += (_, _) => RefreshTargets();
        LookupFilter.Changed += (_, _) => RefreshLookup();
        store.Changed += (_, _) => RefreshPlans();
    }

    public ConditionViewModel Condition { get; }

    /// <summary>本育成のウマ娘。</summary>
    public CharacterPickerViewModel Character { get; }

    public DeckViewModel MainDeck { get; }

    public DeckViewModel FarmDeck { get; }

    /// <summary>今の条件での、サポートカードの収益と得るスキル。評価の前は空。</summary>
    [ObservableProperty]
    public partial IReadOnlyDictionary<int, SupportGainViewModel> SupportGains { get; private set; } = new Dictionary<int, SupportGainViewModel>();

    /// <summary>因子周回で狙うスキル。優先度と重みの大きい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TargetSkill> Targets { get; private set; } = [];

    /// <summary>本育成で選べる育成シナリオ。新しい順。</summary>
    public IReadOnlyList<Scenario> MainScenarios => _scenarios.Selectable;

    /// <summary>因子周回で選べる育成シナリオ。新しい順。</summary>
    public IReadOnlyList<Scenario> FarmScenarios => _scenarios.Scenarios;

    /// <summary>本育成の育成シナリオ。</summary>
    [ObservableProperty]
    public partial Scenario MainScenario { get; set; }

    /// <summary>因子周回の育成シナリオ。</summary>
    [ObservableProperty]
    public partial Scenario FarmScenario { get; set; }

    public static IReadOnlyList<Choice<GainMetric>> Metrics { get; } =
        [new(GainMetric.Bashin, "バ身"), new(GainMetric.PerSkillPoint, "バ身 ÷ SP100")];

    public static IReadOnlyList<Choice<double>> Emphases { get; } = [new(1, "標準"), new(1.5, "強め"), new(2, "かなり強め")];

    [ObservableProperty]
    public partial IReadOnlyList<FactorPlan> Plans { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial FactorPlan? SelectedPlan { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "新しい計画";

    [ObservableProperty]
    public partial GainMetric Metric { get; set; } = GainMetric.Bashin;

    [ObservableProperty]
    public partial double Emphasis { get; set; } = 1;

    /// <summary>自動で狙うスキルの数。0 なら、手で選んだものだけを狙う。</summary>
    [ObservableProperty]
    public partial int TargetCount { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>効果の分類での絞り込み。複数選べる。何も選ばなければ絞り込まない。</summary>
    public IReadOnlyList<FilterOption<SkillEffectGroups>> EffectGroups { get; }

    /// <summary>シナリオスキルだけを出すか。効果の分類と重ねて絞り込む。</summary>
    [ObservableProperty]
    public partial bool OnlyScenario { get; set; }

    /// <summary>継承固有と、その進化だけを出すか。シナリオスキルとは、どちらかに当たるものを出す。</summary>
    [ObservableProperty]
    public partial bool OnlyInherited { get; set; }

    /// <summary>本育成で取得できるスキルも出すか。</summary>
    [ObservableProperty]
    public partial bool ShowObtainable { get; set; }

    /// <summary>継承固有と、その進化も出すか。</summary>
    [ObservableProperty]
    public partial bool ShowInherited { get; set; }

    /// <summary>レアスキルも出すか。</summary>
    [ObservableProperty]
    public partial bool ShowRare { get; set; }

    /// <summary>展開などに左右されるものを出さないか。</summary>
    [ObservableProperty]
    public partial bool HideUncertain { get; set; }

    /// <summary>スキルの一覧。バ身の大きい順。</summary>
    [ObservableProperty]
    public partial ObservableCollection<SkillRowViewModel> Rows { get; private set; } = [];

    /// <summary>編成に足りないスキルだけで点を付けるか。</summary>
    [ObservableProperty]
    public partial bool OnlyMissing { get; set; } = true;

    /// <summary>候補の絞り込み。</summary>
    public SupportFilter CandidateFilter { get; } = new();

    /// <summary>因子周回の候補。点の高い順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CandidateViewModel> Candidates { get; private set; } = [];

    [ObservableProperty]
    public partial CandidateViewModel? SelectedCandidate { get; set; }

    /// <summary>一覧で選んだスキル。サポートカードを逆引きする。</summary>
    [ObservableProperty]
    public partial SkillRowViewModel? SelectedRow { get; set; }

    /// <summary>カバーの一覧で選んだスキル。サポートカードを逆引きする。</summary>
    [ObservableProperty]
    public partial CoverageRow? SelectedCoverage { get; set; }

    /// <summary>逆引きしているスキル。無ければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LookupDetail))]
    public partial Skill? LookupSkill { get; private set; }

    /// <summary>逆引きしているスキルの説明と評価。一覧の説明と同じもの。無ければ空。</summary>
    public string LookupDetail => LookupSkill is not { } skill ? ""
        : _rowById.TryGetValue(skill.Id, out var row) ? row.ToolTip
        : $"{skill.Description}\nこの条件では発動しません";

    /// <summary>逆引きの絞り込み。</summary>
    public SupportFilter LookupFilter { get; } = new();

    /// <summary>逆引きしたサポートカード。得やすい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SkillSupport> SkillSupports { get; private set; } = [];

    /// <summary>逆引きした育成シナリオ。新しい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SkillScenario> SkillScenarios { get; private set; } = [];

    /// <summary>狙うスキルのカバー。足りないものが先。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CoverageRow> Coverage { get; private set; } = [];

    [ObservableProperty]
    public partial string CoverageText { get; private set; } = "";

    [ObservableProperty]
    public partial double CertainRate { get; private set; }

    [ObservableProperty]
    public partial double PossibleRate { get; private set; }

    [ObservableProperty]
    public partial string TargetText { get; private set; } = "";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>裏で行っている、狙うスキルと候補の計算。</summary>
    public Task Refreshing { get; private set; } = Task.CompletedTask;

    /// <summary>裏で行っている、育成ウマ娘の収益の計算。</summary>
    public Task EvaluatingCharacters { get; private set; } = Task.CompletedTask;

    /// <summary>保存データを読み込み、評価を始める。</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            await _store.LoadAsync();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存データを読み込めませんでした。変更は保存できません: {e.Message}";
        }

        // 計画を開いていれば、その中で評価している。
        if (SelectedPlan is null)
        {
            await EvaluateAsync();
        }
    }

    /// <summary>今の条件でスキルを評価する。新しい評価が始まったら、前のものはやめる。</summary>
    public async Task EvaluateAsync(TimeSpan delay = default)
    {
        _evaluation?.Cancel();
        _characterEvaluation?.Cancel();
        var source = _evaluation = new();
        if (Condition.GetError() is { Length: > 0 } error)
        {
            Message = error;
            Character.GainMessage = error;
            return;
        }

        var plan = CreatePlan();
        Character.GainMessage = EvaluatingMessage;
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, source.Token);
            }

            Message = EvaluatingMessage;
            var (evaluations, supportGains) = await Task.Run(() =>
            {
                var result = Evaluate(plan, source.Token);
                return (result, _supportSkills.CalculateAll(result.ToDictionary(e => e.Skill.Id))
                    .ToDictionary(s => s.Key, s => new SupportGainViewModel(s.Value)));
            });
            if (source.IsCancellationRequested)
            {
                return;
            }

            _evaluations = evaluations;
            SupportGains = supportGains;
            MainDeck.SetGains(supportGains);
            FarmDeck.SetGains(supportGains);
            Message = "";
            RefreshTargets();
            await Refreshing;
            if (!source.IsCancellationRequested)
            {
                EvaluateCharacters();
            }
        }
        catch (OperationCanceledException)
        {
            // 新しい条件での評価に任せる。
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            Message = $"評価できませんでした: {e.GetBaseException().Message}";
            Character.GainMessage = Message;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Condition.GetError() is { Length: > 0 } error)
        {
            Message = error;
            return;
        }

        var plan = CreatePlan();
        if (await UpdateAsync(d => d with { Plans = [.. d.Plans.Where(p => p.Id != plan.Id), plan] }))
        {
            Select(plan.Id);
            Message = "計画を保存しました";
        }
    }

    /// <summary>今の内容のまま、別の計画にする。</summary>
    [RelayCommand]
    private void Copy()
    {
        _id = Guid.NewGuid();
        Name += " のコピー";
        Select(null);
    }

    [RelayCommand]
    private Task NewAsync()
    {
        Select(null);
        return LoadPlanAsync(new() { Id = Guid.NewGuid(), Name = "新しい計画", CourseId = Condition.Course.Id });
    }

    private bool HasPlan() => SelectedPlan is not null;

    [RelayCommand(CanExecute = nameof(HasPlan))]
    private async Task DeleteAsync()
    {
        var plan = SelectedPlan!;
        if (_dialogs.Confirm($"計画「{plan.Name}」を削除します。元に戻せません。")
            && await UpdateAsync(d => d with { Plans = [.. d.Plans.Where(p => p.Id != plan.Id)] }))
        {
            await NewAsync();
        }
    }

    /// <summary>手で決めた狙う・除くを、すべて自動に戻す。</summary>
    [RelayCommand]
    private void ResetOverrides()
    {
        _overrides = [];
        RefreshTargets();
    }

    /// <summary>候補や逆引きのカードを、因子周回の編成に入れる。</summary>
    [RelayCommand]
    private void AddToFarm(SupportChoice? choice)
    {
        if (choice is null)
        {
            return;
        }

        Message = FarmDeck.Cards.Contains(choice) ? "そのカードは、因子周回の編成に入っています"
            : !FarmDeck.CanAdd ? "因子周回の編成に空きがありません"
            : FarmDeck.Conflicts(choice.Card) ? "同じウマ娘のカードが、因子周回の編成に入っています"
            : "";
        if (Message.Length == 0)
        {
            FarmDeck.AddCommand.Execute(choice);
        }
    }

    /// <summary>逆引きをやめる。</summary>
    [RelayCommand]
    private void CloseLookup()
    {
        SelectedRow = null;
        SelectedCoverage = null;
        LookupSkill = null;
    }

    /// <summary>足りないスキルの点が最も高いカードを、編成が埋まるまで入れる。</summary>
    [RelayCommand]
    private async Task FillFarmDeckAsync()
    {
        await Refreshing;
        var (deck, weights, scenario) = (FarmDeck.Ids.ToList(), _weights, FarmScenario.Id);
        await Task.Run(() =>
        {
            while (deck.Count < FactorPlan.DeckSize
                && _scorer.Rank(GetMissing(weights, _analyzer.Analyze(deck, scenarioId: scenario))).FirstOrDefault(s => IsAllowed(s.Card, deck)) is { } best)
            {
                deck.Add(best.Card.Id);
            }
        });
        FarmDeck.Load(deck);
        await Refreshing;
    }

    async partial void OnSelectedPlanChanged(FactorPlan? value)
    {
        if (!_loading && value is not null)
        {
            await LoadPlanAsync(value);
        }
    }

    partial void OnMetricChanged(GainMetric value) => RefreshTargets();

    partial void OnEmphasisChanged(double value) => RefreshTargets();

    partial void OnTargetCountChanged(int value) => RefreshTargets();

    partial void OnMainScenarioChanged(Scenario value) => RefreshTargets();

    partial void OnFarmScenarioChanged(Scenario value) => RefreshTargets();

    partial void OnSelectedRowChanged(SkillRowViewModel? value)
    {
        if (value is not null)
        {
            SelectedCoverage = null;
            LookupSkill = value.Skill;
        }
    }

    partial void OnSelectedCoverageChanged(CoverageRow? value)
    {
        if (value is not null)
        {
            SelectedRow = null;
            LookupSkill = _skills.Get(value.SkillId);
        }
    }

    partial void OnLookupSkillChanged(Skill? value)
    {
        SkillScenarios = value is null ? [] :
            [.. _analyzer.FindScenarios(value.Id).GroupBy(s => s.Scenario).Select(g => new SkillScenario(
                g.Key.Name, string.Join('\n', g.Select(s => GetScenarioText(s, value.Id)).Distinct())))];
        RefreshLookup();
    }

    partial void OnOnlyMissingChanged(bool value) => RefreshTargets();

    partial void OnSearchTextChanged(string value) => Filter();

    partial void OnOnlyScenarioChanged(bool value) => Filter();

    partial void OnOnlyInheritedChanged(bool value) => Filter();

    partial void OnShowObtainableChanged(bool value) => Filter();

    partial void OnShowInheritedChanged(bool value) => Filter();

    partial void OnShowRareChanged(bool value) => Filter();

    partial void OnHideUncertainChanged(bool value) => Filter();

    private async void OnConditionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_loading && e.PropertyName is not (nameof(ConditionViewModel.Note) or nameof(ConditionViewModel.Track)
            or nameof(ConditionViewModel.TrackCourses) or nameof(ConditionViewModel.SelectedCourse)))
        {
            await EvaluateAsync(EvaluationDelay);
        }
    }

    private void OnCharacterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CharacterPickerViewModel.Selected))
        {
            RefreshTargets();
        }
        else if (e.PropertyName == nameof(CharacterPickerViewModel.UniqueLevel)
            && !_loading && Condition.GetError().Length == 0 && _evaluations.Count > 0)
        {
            EvaluateCharacters();
        }
    }

    /// <summary>一覧にある育成シナリオ。無ければ、最も新しいもの。</summary>
    private static Scenario GetScenario(IReadOnlyList<Scenario> scenarios, int? id) =>
        scenarios.FirstOrDefault(s => s.Id == id) ?? scenarios[0];

    /// <summary>今の内容の計画。</summary>
    public FactorPlan CreatePlan() => Condition.Apply(new()
    {
        Id = _id,
        Name = string.IsNullOrWhiteSpace(Name) ? "名前なし" : Name.Trim(),
        CourseId = 0,
        CharacterCardId = Character.Selected?.Card.Id,
        UniqueLevel = Character.UniqueLevel,
        MainScenarioId = MainScenario.Id,
        FarmScenarioId = FarmScenario.Id,
        MainDeck = MainDeck.Ids,
        FarmDeck = FarmDeck.Ids,
        Metric = Metric,
        Emphasis = Emphasis,
        TargetCount = Math.Max(0, TargetCount),
        Overrides = new Dictionary<int, bool>(_overrides),
        Priorities = new Dictionary<int, TargetPriority>(_priorities),
    });

    private Task LoadPlanAsync(FactorPlan plan)
    {
        _loading = true;
        _id = plan.Id;
        Name = plan.Name;
        Condition.Load(plan);
        Character.Select(plan.CharacterCardId);
        Character.UniqueLevel = Math.Clamp(plan.UniqueLevel, 1, FactorPlan.MaxUniqueLevel);
        MainScenario = GetScenario(MainScenarios, plan.MainScenarioId);
        FarmScenario = GetScenario(FarmScenarios, plan.FarmScenarioId);
        MainDeck.Load(plan.MainDeck);
        FarmDeck.Load(plan.FarmDeck);
        Metric = plan.Metric;
        Emphasis = plan.Emphasis;
        TargetCount = plan.TargetCount;
        _overrides = new(plan.Overrides);
        _priorities = new(plan.Priorities);
        _loading = false;
        Message = "";
        return EvaluateAsync();
    }

    private List<SkillEvaluation> Evaluate(FactorPlan plan, CancellationToken cancellationToken)
    {
        var evaluator = new SkillEvaluator(plan.CreateContext(_courses));
        return [.. _skills.Skills
            .Where(s => (s.Form is SkillForm.Common or SkillForm.Rare || s.IsInherited) && !s.IsSpecial)
            .AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Environment.ProcessorCount - 2))
            .Select(s => cancellationToken.IsCancellationRequested ? null : evaluator.Evaluate(s))
            .OfType<SkillEvaluation>()
            .Where(e => e.CanActivate)];
    }

    /// <summary>育成ウマ娘の収益を、裏で計算し直す。スキルの一覧を待たせないよう、その評価の後に行う。</summary>
    private void EvaluateCharacters()
    {
        _characterEvaluation?.Cancel();
        var source = _characterEvaluation = new();
        EvaluatingCharacters = EvaluateCharactersAsync(CreatePlan(), source.Token);
    }

    private async Task EvaluateCharactersAsync(FactorPlan plan, CancellationToken cancellationToken)
    {
        Character.GainMessage = EvaluatingMessage;
        try
        {
            var gains = await Task.Run(() => _characterGains
                .CalculateAll(plan, _courses, cancellationToken)
                .ToDictionary(g => g.Key, g => new CharacterGainViewModel(g.Value)));
            if (!cancellationToken.IsCancellationRequested)
            {
                Character.SetGains(gains);
                Character.GainMessage = "";
            }
        }
        catch (OperationCanceledException)
        {
            // 新しい条件での計算に任せる。
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                Character.GainMessage = $"評価できませんでした: {e.GetBaseException().Message}";
            }
        }
    }

    /// <summary>狙うスキルと候補を、裏で計算し直す。</summary>
    private void RefreshTargets()
    {
        if (!_loading)
        {
            Refreshing = RefreshAsync(++_refreshVersion);
        }
    }

    private async Task RefreshAsync(int version)
    {
        var plan = CreatePlan();
        var (evaluations, onlyMissing) = (_evaluations, OnlyMissing);
        var result = await Task.Run(() => Calculate(plan, evaluations, onlyMissing));

        // 計算している間に変わっていれば、後のものに任せる。
        if (version != _refreshVersion)
        {
            return;
        }

        _weights = result.Weights;
        ApplyRows(result);
        TargetText = $"狙うスキル {_weights.Count} 個" + (_overrides.Count == 0 ? "" : $"(手 {_overrides.Count})");
        Coverage = result.CoverageRows;
        Targets = [.. result.Gains
            .Where(g => g.Gain.IsTarget)
            .OrderByDescending(g => g.Gain.Priority)
            .ThenByDescending(g => _weights[g.Gain.Skill.Id])
            .Select(g => new TargetSkill(g.Gain.Skill.Id, g.Gain.Skill.Name, g.Gain.Priority))];
        CertainRate = result.Coverage.CertainRate * 100;
        PossibleRate = result.Coverage.PossibleRate * 100;
        CoverageText = _weights.Count == 0 ? "" :
            $"{Coverage.Count(r => r.Kind != AvailabilityKind.None)} / {_weights.Count} 個、{(_priorities.Count == 0 ? "収益" : "優先度を掛けた収益")}の {CertainRate:F0}%"
            + (PossibleRate > CertainRate ? $"(択一などを含めると {PossibleRate:F0}%)" : "");

        var selected = SelectedCandidate?.Choice.Card.Id;
        Candidates = result.Candidates;
        SelectedCandidate = Candidates.FirstOrDefault(c => c.Choice.Card.Id == selected);
        RefreshLookup();
    }

    /// <summary>選んだスキルのサポートカードを逆引きする。</summary>
    private void RefreshLookup()
    {
        var sources = LookupSkill is { } skill ? _analyzer.FindSupports(skill.Id) : [];
        SkillSupports =
        [
            .. sources
                .GroupBy(s => s.CardId)
                .Select(g => (Choice: _supports.Find(g.Key)!, Sources: g.OrderByDescending(s => s.Availability).ThenBy(s => s.Kind).ToArray()))
                .Where(x => LookupFilter.Matches(x.Choice.Card))
                .OrderByDescending(x => x.Sources[0].Availability)
                .ThenBy(x => x.Sources[0].Kind)
                .ThenByDescending(x => x.Choice.Card.Rarity)
                .ThenByDescending(x => x.Choice.Card.PublishedAt)
                .Select(x => new SkillSupport(
                    x.Choice,
                    x.Sources[0].Availability,
                    Labels.Get(x.Sources[0].Kind) + GetSuffix(x.Sources[0].Availability),
                    string.Join('\n', x.Sources.Select(GetSourceText).Prepend(x.Choice.Name).Distinct()),
                    FarmDeck.Cards.Contains(x.Choice) ? "因子周回" : MainDeck.Cards.Contains(x.Choice) ? "本育成" : "")),
        ];

        static string GetSourceText(SkillSource source) =>
            Labels.Get(source.Kind) + (source.Event.Length == 0 ? "" : $"「{source.Event}」") + GetSuffix(source.Availability);
    }

    private Calculation Calculate(FactorPlan plan, IReadOnlyList<SkillEvaluation> evaluations, bool onlyMissing)
    {
        var main = _analyzer.Analyze(plan.MainDeck, plan.CharacterCardId, plan.MainScenarioId);
        var farm = _analyzer.Analyze(plan.FarmDeck, scenarioId: plan.FarmScenarioId);
        var gains = _selector.Select(evaluations, main, plan);
        var weights = TargetSelector.GetWeights(gains, plan);
        var coverage = DeckCoverage.Create(weights, farm);
        var missing = GetMissing(weights, farm);
        var byId = gains.ToDictionary(g => g.Skill.Id);
        return new(
            weights,
            [.. gains.OrderByDescending(g => g.Evaluation.Bashin.Average).Select(g => (g, GetText(g.Main), GetText(farm.GetValueOrDefault(g.Skill.Id) ?? SkillAvailability.None)))],
            coverage,
            [.. coverage.Skills
                .Select(s => new CoverageRow(s.SkillId, _skills.Get(s.SkillId).Name, s.Weight, s.Availability.Kind, GetCards(s.Availability), byId[s.SkillId].Priority))
                .OrderBy(r => r.Kind)
                .ThenByDescending(r => r.Weight)],
            [.. _scorer.Rank(onlyMissing ? missing : weights)
                .Where(s => IsAllowed(s.Card, plan.FarmDeck))
                .Select(s => CreateCandidate(s, onlyMissing ? _scorer.Score(s.Card, weights) : s, missing, byId))]);
    }

    private CandidateViewModel CreateCandidate(
        SupportScore score, SupportScore all, IReadOnlyDictionary<int, double> missing, Dictionary<int, SkillGain> gains) => new(
            _supports.Find(score.Card.Id)!,
            score.Points,
            all.Points,
            score.HintCount == 0 ? "ヒントなし" : $"ヒント {all.HintTargets}/{all.HintCount}",
            [.. all.Skills.OrderByDescending(s => gains[s.SkillId].Evaluation.Bashin.Average).Select(s => new CandidateSkill(
                _skills.Get(s.SkillId).Name,
                s.Points,
                gains[s.SkillId].Evaluation.Bashin.Average,
                gains[s.SkillId].SkillPoint,
                !s.IsEvent ? "ヒント" : s.Rate < 1 ? "イベント(結果しだい)" : "イベント",
                !missing.ContainsKey(s.SkillId)))]);

    /// <summary>行を使い回して書き換える。並びが同じなら、一覧は作り直さない。</summary>
    private void ApplyRows(Calculation result)
    {
        var rows = new List<SkillRowViewModel>(result.Gains.Count);
        foreach (var (gain, main, farm) in result.Gains)
        {
            if (_rowById.TryGetValue(gain.Skill.Id, out var row))
            {
                row.Update(gain, main, farm);
            }
            else
            {
                row = new(
                    gain, main, farm,
                    string.Join("、", _analyzer.FindScenarios(gain.Skill.Id).Select(s => s.Scenario.Name).Distinct()),
                    GetInheritedOwner(gain.Skill),
                    OnToggled,
                    OnPrioritized);
            }

            rows.Add(row);
        }

        _rows = rows;
        _rowById = rows.ToDictionary(r => r.Skill.Id);
        OnPropertyChanged(nameof(LookupDetail));
        Filter();
    }

    /// <summary>継承固有の持ち主。継承固有でなければ null。</summary>
    public CharacterChoice? GetInheritedOwner(Skill skill) => _inheritedOwners.GetValueOrDefault(GetInheritedId(skill));

    /// <summary>継承固有の ID。その進化なら、進化元のもの。</summary>
    private static int GetInheritedId(Skill skill) =>
        skill.Form == SkillForm.InheritedEvolved ? skill.InheritedSkillId ?? skill.Id : skill.Id;

    private void Filter()
    {
        var text = SearchText.Trim();
        var groups = EffectGroups.Where(o => o.IsOn).Aggregate(SkillEffectGroups.None, (a, o) => a | o.Value);
        SkillRowViewModel[] rows = [.. _rows.Where(r =>
            r.Skill.Form switch
            {
                SkillForm.InheritedUnique or SkillForm.InheritedEvolved => ShowInherited || OnlyInherited,
                SkillForm.Rare => ShowRare,
                _ => r.CanTarget,
            }
            && (ShowObtainable || r.MainKind != AvailabilityKind.Certain || r.IsTarget || r.IsOverridden)
            && ((!OnlyScenario && !OnlyInherited) || (OnlyScenario && r.Skill.IsScenario)
                || (OnlyInherited && r.Skill.IsInherited))
            && (groups == SkillEffectGroups.None || (r.EffectGroups & groups) != 0)
            && (!HideUncertain || r.Gain.Evaluation.Assumptions.Count == 0)
            && (text.Length == 0 || r.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || r.Owner?.Name.Contains(text, StringComparison.OrdinalIgnoreCase) == true))];
        if (!Rows.TrySync(rows, 80))
        {
            Rows = [.. rows];
        }
    }

    private void OnToggled(SkillRowViewModel row, bool isTarget)
    {
        _overrides[row.Skill.Id] = isTarget;
        RefreshTargets();
    }

    private void OnPrioritized(SkillRowViewModel row, TargetPriority priority)
    {
        if (priority == TargetPriority.Middle)
        {
            _priorities.Remove(row.Skill.Id);
        }
        else
        {
            _priorities[row.Skill.Id] = priority;
        }

        RefreshTargets();
    }

    /// <summary>因子周回の編成で、確かには取れないスキルの重み。</summary>
    private static Dictionary<int, double> GetMissing(
        IReadOnlyDictionary<int, double> weights, IReadOnlyDictionary<int, SkillAvailability> farm) =>
        weights.Where(w => farm.GetValueOrDefault(w.Key)?.Kind != AvailabilityKind.Certain).ToDictionary(w => w.Key, w => w.Value);

    /// <summary>因子周回の編成に入れられる候補か。</summary>
    private bool IsAllowed(SupportCard card, IReadOnlyList<int> deck) =>
        CandidateFilter.Matches(card)
        && !deck.Any(id => id == card.Id || _supports.Find(id)!.Card.CharacterIds.Intersect(card.CharacterIds).Any());

    private string GetCards(SkillAvailability availability) =>
        string.Join("、", availability.Sources.Select(s => GetCardName(s) + GetSuffix(s.Availability)).Distinct());

    private static string GetSuffix(AvailabilityKind kind) => kind switch
    {
        AvailabilityKind.Choice => "(択一)",
        AvailabilityKind.Uncertain => "(結果しだい)",
        _ => "",
    };

    private string GetText(SkillAvailability availability) => availability.Kind switch
    {
        AvailabilityKind.Certain => "○ ",
        AvailabilityKind.Choice => "択一 ",
        AvailabilityKind.Uncertain => "結果しだい ",
        _ => "",
    } + string.Join("、", availability.Sources.Select(s => $"{GetCardName(s)} {Labels.Get(s.Kind)}").Distinct());

    /// <summary>シナリオのイベントと条件。</summary>
    private string GetScenarioText(ScenarioSource source, int skillId)
    {
        string[] notes =
        [
            source.Event.Condition,
            source.Event.Choices.Count > 1 ? $"選択肢「{source.Choice.Name}」" : "",
            source.IsLinked ? "シナリオリンクのときだけ" : "",
            source.GrantedSkillId == skillId ? "" : $"上位の「{_skills.Get(source.GrantedSkillId).Name}」",
        ];
        return $"{source.Event.Title}({string.Join("、", notes.Where(n => n.Length > 0))})".Replace("()", "");
    }

    private string GetCardName(SkillSource source) => source.Kind switch
    {
        SkillSourceKind.SupportHint or SkillSourceKind.SupportEvent => _supports.Find(source.CardId)?.Card.Name ?? "",
        SkillSourceKind.Scenario => _scenarios.Find(source.CardId)?.Name ?? "",
        _ => _characters.Find(source.CardId)?.Card.CharacterName ?? "",
    };

    private async void RefreshPlans()
    {
        var id = SelectedPlan?.Id;
        _loading = true;
        Plans = [.. _store.Data.Plans.OrderBy(p => p.Name, StringComparer.CurrentCulture)];
        SelectedPlan = Plans.FirstOrDefault(p => p.Id == id);
        _loading = false;

        // 起動したときは、最後に保存した計画を開く。
        if (_isFirst && _store.Data.Plans is [.., var last])
        {
            _isFirst = false;
            Select(last.Id);
            await LoadPlanAsync(last);
        }

        _isFirst = false;
    }

    private void Select(Guid? id)
    {
        _loading = true;
        SelectedPlan = Plans.FirstOrDefault(p => p.Id == id);
        _loading = false;
    }

    private async Task<bool> UpdateAsync(Func<PlanData, PlanData> update)
    {
        try
        {
            await _store.UpdateAsync(update);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存できませんでした: {e.Message}";
            return false;
        }
    }

    /// <summary>裏で計算した結果。</summary>
    private sealed record Calculation(
        IReadOnlyDictionary<int, double> Weights,
        IReadOnlyList<(SkillGain Gain, string Main, string Farm)> Gains,
        DeckCoverage Coverage,
        IReadOnlyList<CoverageRow> CoverageRows,
        IReadOnlyList<CandidateViewModel> Candidates);
}
