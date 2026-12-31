using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Training;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>カードを 1 つのトレーニングに置くか。</summary>
/// <param name="isSpecialty">得意トレーニングか。</param>
public sealed partial class PlacementCell(TrainingType type, bool isSpecialty, Action changed) : ObservableObject
{
    public TrainingType Type => type;

    public bool IsSpecialty => isSpecialty;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) => changed();
}

/// <summary>編成のカード 1 枚。</summary>
public sealed partial class TrainingSupportRow : ObservableObject
{
    private readonly Action _changed;
    private bool _assigning;

    public TrainingSupportRow(SupportChoice choice, int stage, Action changed)
    {
        _changed = changed;
        Choice = choice;
        Stage = stage;
        Cells = [.. TrainingTypes.All.Select(t => new PlacementCell(t, choice.Card.Type.GetTraining() == t, changed))];
    }

    public SupportChoice Choice { get; }

    /// <summary>友情トレーニングの条件が、絆ではなく情熱などのカードか。</summary>
    public bool IsGroup => Choice.Card.Type == SupportType.Group;

    public IReadOnlyList<PlacementCell> Cells { get; }

    /// <summary>性能解放の段階。</summary>
    [ObservableProperty]
    public partial int Stage { get; set; }

    /// <summary>絆ゲージ。</summary>
    [ObservableProperty]
    public partial int Bond { get; set; } = 100;

    /// <summary>グループの、友情トレーニングが起きる状態か。</summary>
    [ObservableProperty]
    public partial bool IsPassionate { get; set; }

    /// <summary>駿大祭の担当演目。担当しなければ null。</summary>
    [ObservableProperty]
    public partial TrainingType? Performance { get; set; }

    /// <summary>担当演目を手で決めたか。</summary>
    public bool IsPerformanceFixed { get; private set; }

    public string UniqueText => Choice.Card.UniqueEffect is not { } unique ? "" : "固有: " + string.Join("、", unique.Effects
        .Select(e => $"{e.Condition}{e.Text}" + (e.Value is > 0 && e.Text?.Contains($"{e.Value}") != true ? $" {e.Value}" : "")));

    /// <summary>担当演目の見込みを入れる。手で決めていれば、変えない。</summary>
    public void Assign(TrainingType? performance)
    {
        if (!IsPerformanceFixed)
        {
            _assigning = true;
            Performance = performance;
            _assigning = false;
        }
    }

    public TrainingSupport Create() => new(Choice.Card, Stage, Math.Clamp(Bond, 0, 100), IsPassionate, Performance);

    partial void OnStageChanged(int value) => _changed?.Invoke();

    partial void OnBondChanged(int value) => _changed();

    partial void OnIsPassionateChanged(bool value) => _changed();

    partial void OnPerformanceChanged(TrainingType? value)
    {
        if (!_assigning)
        {
            IsPerformanceFixed = true;
            _changed();
        }
    }
}

/// <summary>編成の外の参加者。</summary>
/// <param name="type">駿大祭の担当演目。ほかのシナリオでは null。</param>
public sealed partial class GuestCounter(TrainingType? type, string name, int maximum, Action changed) : ObservableObject
{
    public TrainingType? Type => type;

    public string Name => name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial int Count { get; set; }

    public string Text => Count == 0 ? Name : $"{Name}{Count}";

    /// <summary>押すたびに 1 人ずつ増やし、上限の次は 0 に戻す。</summary>
    [RelayCommand]
    private void Next() => Count = Count >= maximum ? 0 : Count + 1;

    partial void OnCountChanged(int value) => changed();
}

/// <summary>結果の 1 行。</summary>
/// <param name="Detail">下段と上段の内訳。上段が無ければ空。</param>
public sealed record TrainingLine(string Name, int Total, string Detail);

/// <summary>1 種類のトレーニング。</summary>
public sealed partial class TrainingColumn : ObservableObject
{
    private readonly Action _changed;

    public TrainingColumn(TrainingType type, string performanceName, Action changed)
    {
        _changed = changed;
        Type = type;
        PerformanceName = performanceName;
    }

    public TrainingType Type { get; }

    public string Name => Labels.Get(Type);

    /// <summary>駿大祭の演目。</summary>
    public string PerformanceName { get; }

    [ObservableProperty]
    public partial IReadOnlyList<TrainingOption> Options { get; private set; } = [];

    /// <summary>Lv や時期。</summary>
    [ObservableProperty]
    public partial TrainingOption? Option { get; set; }

    /// <summary>編成の外の参加者。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<GuestCounter> Guests { get; private set; } = [];

    /// <summary>演目 Lv。</summary>
    [ObservableProperty]
    public partial int PerformanceLevel { get; set; } = 1;

    /// <summary>演目に割り当てた教え。無ければ null。</summary>
    [ObservableProperty]
    public partial TeachingKind? Teaching { get; set; }

    /// <summary>教えの転成元。無ければ null。</summary>
    [ObservableProperty]
    public partial TeachingKind? TransformedFrom { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<TrainingLine> Lines { get; private set; } = [];

    /// <summary>参加人数や友情トレーニングの状態。</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsFriendship { get; private set; }

    /// <summary>参加人数が上限を超えているか。</summary>
    [ObservableProperty]
    public partial bool IsOver { get; private set; }

    public void SetScenario(IReadOnlyList<TrainingOption> options, IReadOnlyList<GuestCounter> guests)
    {
        Guests = guests;
        Options = options;
        Option = options[0];
    }

    public void SetResult(TrainingResult result, int members, int maximum)
    {
        var (b, s, t) = (result.Base, result.Scenario, result.Total);
        Lines =
        [
            Line("スピード", b.Speed, s.Speed), Line("スタミナ", b.Stamina, s.Stamina), Line("パワー", b.Power, s.Power),
            Line("根性", b.Guts, s.Guts), Line("賢さ", b.Wisdom, s.Wisdom), Line("スキルPt", b.SkillPoint, s.SkillPoint),
            Line("能力の合計", b.StatTotal, s.StatTotal), new("体力", result.Energy, ""),
        ];
        IsFriendship = result.IsFriendship;
        IsOver = members > maximum;
        Status = $"{members} 人" + (IsOver ? $"({maximum} 人まで)" : "") + (IsFriendship ? " 友情" : "");

        static TrainingLine Line(string name, int lower, int upper) => new(name, lower + upper, upper == 0 ? "" : $"{lower}+{upper}");
    }

    partial void OnOptionChanged(TrainingOption? value) => _changed();

    partial void OnPerformanceLevelChanged(int value) => _changed();

    partial void OnTeachingChanged(TeachingKind? value) => _changed();

    partial void OnTransformedFromChanged(TeachingKind? value) => _changed();
}

/// <summary>性能の比較の 1 行。</summary>
public sealed partial class SupportPerformanceRow : ObservableObject
{
    private readonly Action<int, bool> _toggle;

    public SupportPerformanceRow(
        SupportChoice choice, int stage, TrainingSituation situation, TrainingGains gains, bool isChecked, Action<int, bool> toggle)
    {
        int Get(int type) => SupportPerformance.GetTotal(choice.Card, stage, type, 100, situation);
        Choice = choice;
        IsChecked = isChecked;
        _toggle = toggle;
        Friendship = (int)Math.Round((SupportPerformance.GetFriendship(choice.Card, stage, 100, situation) - 1) * 100);
        Mood = Get(SupportEffectTypes.Mood);
        Training = Get(SupportEffectTypes.Training);
        Speed = Get(SupportEffectTypes.Speed);
        Stamina = Get(SupportEffectTypes.Stamina);
        Power = Get(SupportEffectTypes.Power);
        Guts = Get(SupportEffectTypes.Guts);
        Wisdom = Get(SupportEffectTypes.Wisdom);
        SkillPoint = Get(SupportEffectTypes.SkillPoint);
        Specialty = Get(SupportEffectTypes.Specialty);
        InitialBond = Get(SupportEffectTypes.InitialBond);
        RaceBonus = Get(SupportEffectTypes.RaceBonus);
        FanBonus = Get(SupportEffectTypes.FanBonus);
        HintLevel = Get(SupportEffectTypes.HintLevel);
        HintRate = Get(SupportEffectTypes.HintRate);
        FailureDown = Get(SupportEffectTypes.FailureDown);
        EnergyDown = Get(SupportEffectTypes.EnergyDown);
        WisdomRecovery = Get(SupportEffectTypes.WisdomRecovery);
        StatGain = gains.StatTotal;
        SkillPointGain = gains.SkillPoint;
    }

    public SupportChoice Choice { get; }

    /// <summary>友情ボーナス。固有効果の分も掛けたもの。</summary>
    public int Friendship { get; }

    public int Mood { get; }

    public int Training { get; }

    public int Speed { get; }

    public int Stamina { get; }

    public int Power { get; }

    public int Guts { get; }

    public int Wisdom { get; }

    public int SkillPoint { get; }

    public int Specialty { get; }

    public int InitialBond { get; }

    public int RaceBonus { get; }

    public int FanBonus { get; }

    public int HintLevel { get; }

    public int HintRate { get; }

    public int FailureDown { get; }

    public int EnergyDown { get; }

    public int WisdomRecovery { get; }

    /// <summary>1 枚だけで得意トレーニングをしたときの、能力の合計。</summary>
    public int StatGain { get; }

    public int SkillPointGain { get; }

    public string ToolTip => Choice.Card.UniqueEffect is { } unique ? $"{Choice.Name}\n固有効果: {unique.Description}" : Choice.Name;

    /// <summary>比べるカードに選んでいるか。</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _toggle?.Invoke(Choice.Card.Id, value);
}

/// <summary>トレーニングの上昇量のシミュレーションと、サポートカードの性能の比較の ViewModel。</summary>
public sealed partial class TrainingViewModel : ObservableObject
{
    private readonly PlannerViewModel _planner;
    private readonly TrainingCatalog _catalog;
    private readonly TrainingCalculator _calculator;
    private readonly SupportChoices _supports;
    private readonly PlanStore _store;
    private readonly HashSet<int> _checked = [];
    private bool _updating;
    private bool _restoring;
    private bool _edited;

    public TrainingViewModel(
        PlannerViewModel planner, TrainingCatalog catalog, TrainingCalculator calculator, ScenarioCatalog scenarios,
        SupportChoices supports, CharacterChoices characters, PlanStore store)
    {
        _planner = planner;
        _catalog = catalog;
        _calculator = calculator;
        _supports = supports;
        _store = store;
        Deck = new("トレーニング", supports, hasGain: false);
        Character = new(characters, hasFilter: true);
        _updating = true;
        Scenarios = [.. scenarios.Scenarios.Where(s => catalog.Find(s.Id) is not null)];
        Columns = [.. catalog.Festival.Performances.Select(p => new TrainingColumn(p.Type, p.Name, Refresh))];
        Performances = [new(null, "担当なし"), .. catalog.Festival.Performances.Select(p => new Choice<TrainingType?>(p.Type, p.Name))];
        PerformanceLevels = [.. Enumerable.Range(1, catalog.Festival.MaxLevel)];
        Teachings = [new(null, "教えなし"), .. catalog.Festival.Teachings.Select(t => new Choice<TeachingKind?>(t.Id, t.Name))];
        Transforms = [new(null, "転成なし"), .. catalog.Festival.Teachings.Where(t => t.Transformed is not null)
            .Select(t => new Choice<TeachingKind?>(t.Id, $"←{t.Name}"))];
        Bonus = Bonuses[0];
        Scenario = Scenarios.FirstOrDefault(s => s.Id == planner.MainScenario.Id) ?? Scenarios[0];
        _updating = false;
        Filter.Changed += (_, _) => RefreshComparison();
        Restore();
        Deck.Changed += (_, _) =>
        {
            RefreshDeck();
            Save();
        };
        Character.PropertyChanged += OnCharacterChanged;
        store.Changed += (_, _) =>
        {
            Restore();
            LoadStages();
        };
        RefreshDeck();
    }

    public IReadOnlyList<Scenario> Scenarios { get; }

    /// <summary>この画面だけの編成。本育成とは別に持つ。</summary>
    public DeckViewModel Deck { get; }

    /// <summary>この画面だけの育成ウマ娘。成長率を使う。</summary>
    public CharacterPickerViewModel Character { get; }

    /// <summary>進行中の保存。</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    public static IReadOnlyList<Choice<int>> Stages { get; } =
        [new(0, "無凸"), new(1, "1凸"), new(2, "2凸"), new(3, "3凸"), new(4, "完凸")];

    public IReadOnlyList<Choice<TrainingType?>> Performances { get; }

    public IReadOnlyList<int> PerformanceLevels { get; }

    public IReadOnlyList<Choice<TeachingKind?>> Teachings { get; }

    public IReadOnlyList<Choice<TeachingKind?>> Transforms { get; }

    public IReadOnlyList<FestivalBonus> Bonuses => _catalog.Festival.Bonuses;

    public IReadOnlyList<TrainingColumn> Columns { get; }

    /// <summary>育成シナリオ。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFestival), nameof(ScenarioNote))]
    public partial Scenario Scenario { get; set; }

    /// <summary>シナリオの効果も計算できるもの(駿大祭)か。</summary>
    public bool IsFestival => Scenario.Id == _catalog.Festival.ScenarioId;

    public string ScenarioNote => IsFestival ? "" : "このシナリオは基本の上昇量だけを使います。シナリオ独自の上昇は含みません";

    [ObservableProperty]
    public partial Mood Mood { get; set; } = Mood.Great;

    /// <summary>残りの体力。</summary>
    [ObservableProperty]
    public partial int Energy { get; set; } = 100;

    [ObservableProperty]
    public partial int MaxEnergy { get; set; } = 120;

    [ObservableProperty]
    public partial int Fans { get; set; } = 200000;

    [ObservableProperty]
    public partial int SpeedSkills { get; set; } = 5;

    [ObservableProperty]
    public partial int AccelerationSkills { get; set; } = 3;

    [ObservableProperty]
    public partial int RecoverySkills { get; set; } = 3;

    /// <summary>友情トレーニングをした回数。</summary>
    [ObservableProperty]
    public partial int FriendshipTrainings { get; set; } = 5;

    /// <summary>発表会の結果。</summary>
    [ObservableProperty]
    public partial FestivalBonus Bonus { get; set; }

    /// <summary>「助力の支え」が働いているか。</summary>
    [ObservableProperty]
    public partial bool IsSupporting { get; set; }

    /// <summary>まとめて選べる Lv や時期。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> OptionNames { get; private set; } = [];

    /// <summary>編成のカード。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TrainingSupportRow> Supports { get; private set; } = [];

    /// <summary>成長率など、計算に使う育成ウマ娘。</summary>
    [ObservableProperty]
    public partial string CharacterText { get; private set; } = "";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>比較を開いているか。閉じている間は、計算しない。</summary>
    [ObservableProperty]
    public partial bool IsComparing { get; set; }

    public SupportFilter Filter { get; } = new();

    /// <summary>比較の、性能解放の段階。</summary>
    [ObservableProperty]
    public partial int ComparisonStage { get; set; } = SupportPerformance.MaxStage;

    /// <summary>名前・二つ名での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>選んだカードだけを比べるか。</summary>
    [ObservableProperty]
    public partial bool OnlyChecked { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<SupportPerformanceRow> Comparison { get; private set; } = [];

    /// <summary>すべてのトレーニングを、同じ Lv や時期にする。</summary>
    [RelayCommand]
    private void SetAllOptions(string name) => Update(() =>
    {
        foreach (var column in Columns)
        {
            column.Option = column.Options.First(o => o.Name == name);
        }
    });

    /// <summary>それぞれの得意トレーニングに置く。</summary>
    [RelayCommand]
    private void PlaceSpecialty() => Update(() =>
    {
        foreach (var cell in Supports.SelectMany(s => s.Cells))
        {
            cell.IsOn = cell.IsSpecialty;
        }
    });

    [RelayCommand]
    private void ClearPlacement() => Update(() =>
    {
        foreach (var cell in Supports.SelectMany(s => s.Cells))
        {
            cell.IsOn = false;
        }

        foreach (var guest in Columns.SelectMany(c => c.Guests))
        {
            guest.Count = 0;
        }
    });

    /// <summary>本育成のウマ娘・シナリオ・編成を写す。</summary>
    [RelayCommand]
    private void CopyPlanner()
    {
        _restoring = true;
        SetUp(new(_planner.MainScenario.Id, _planner.Character.Selected?.Card.Id, _planner.MainDeck.Ids));
        _restoring = false;
        Save();
    }

    /// <summary>この画面の編成を、比べるカードに加える。</summary>
    [RelayCommand]
    private void CheckDeck()
    {
        _checked.UnionWith(Deck.Ids);
        RefreshComparison();
    }

    [RelayCommand]
    private void ClearChecked()
    {
        _checked.Clear();
        OnlyChecked = false;
        RefreshComparison();
    }

    /// <summary>まとめて変えてから、1 度だけ計算する。</summary>
    private void Update(Action action)
    {
        _updating = true;
        action();
        _updating = false;
        Refresh();
    }

    partial void OnScenarioChanged(Scenario value)
    {
        var (updating, training) = (_updating, _catalog.Find(value.Id)!);
        _updating = true;
        foreach (var column in Columns)
        {
            column.SetScenario(
                training.Get(column.Type),
                IsFestival
                    ? [.. _catalog.Festival.Performances.Select(p => new GuestCounter(p.Type, p.Name[..1], _catalog.Festival.MaxSupportsPerPerformance, Refresh))]
                    : [new(null, "人数 ", _catalog.Rules.MaxMembers, Refresh)]);
        }

        OptionNames = [.. Columns[0].Options.Select(o => o.Name)];
        _updating = updating;
        Refresh();
        if (!_updating)
        {
            Save();
        }
    }

    partial void OnMoodChanged(Mood value) => Refresh();

    partial void OnEnergyChanged(int value) => Refresh();

    partial void OnMaxEnergyChanged(int value) => Refresh();

    partial void OnFansChanged(int value) => Refresh();

    partial void OnSpeedSkillsChanged(int value) => Refresh();

    partial void OnAccelerationSkillsChanged(int value) => Refresh();

    partial void OnRecoverySkillsChanged(int value) => Refresh();

    partial void OnFriendshipTrainingsChanged(int value) => Refresh();

    partial void OnBonusChanged(FestivalBonus value) => Refresh();

    partial void OnIsSupportingChanged(bool value) => Refresh();

    partial void OnIsComparingChanged(bool value) => RefreshComparison();

    partial void OnComparisonStageChanged(int value) => RefreshComparison();

    partial void OnSearchTextChanged(string value) => RefreshComparison();

    partial void OnOnlyCheckedChanged(bool value) => RefreshComparison();

    private void OnCharacterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CharacterPickerViewModel.Selected))
        {
            Refresh();
            Save();
        }
    }

    /// <summary>保存してある設定に戻す。この画面で変えた後は、戻さない。</summary>
    private void Restore()
    {
        if (!_edited && _store.Data.Training is { } setup)
        {
            _restoring = true;
            SetUp(setup);
            _restoring = false;
        }
    }

    private void SetUp(TrainingSetup setup)
    {
        Scenario = Scenarios.FirstOrDefault(s => s.Id == setup.ScenarioId) ?? Scenario;
        Character.Select(setup.CharacterCardId);
        Deck.Load(setup.Deck);
    }

    private void Save()
    {
        if (_restoring)
        {
            return;
        }

        _edited = true;
        var setup = new TrainingSetup(Scenario.Id, Character.Selected?.Card.Id, Deck.Ids);
        Saving = SaveAsync(d => d with { Training = setup });
    }

    /// <summary>編成に合わせる。残っているカードの設定と配置は、そのままにする。</summary>
    private void RefreshDeck()
    {
        var current = Supports.ToDictionary(s => s.Choice.Card.Id);
        _updating = true;
        TrainingSupportRow[] rows = [.. Deck.Cards.Select(c => current.GetValueOrDefault(c.Card.Id) ?? CreateRow(c))];
        foreach (var (row, performance) in rows.Zip(_catalog.Festival.Assign([.. rows.Select(r => r.Choice.Card)])))
        {
            row.Assign(performance);
        }

        Supports = rows;
        _updating = false;
        Refresh();
    }

    private TrainingSupportRow CreateRow(SupportChoice choice)
    {
        var row = new TrainingSupportRow(choice, GetStage(choice), Refresh);
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrainingSupportRow.Stage))
            {
                Saving = SaveStageAsync(row);
            }
        };
        return row;
    }

    private int GetStage(SupportChoice choice) =>
        Math.Clamp(_store.Data.SupportStages.GetValueOrDefault(choice.Card.Id, SupportPerformance.MaxStage), 0, SupportPerformance.MaxStage);

    private void LoadStages() => Update(() =>
    {
        foreach (var row in Supports)
        {
            row.Stage = GetStage(row.Choice);
        }
    });

    private async Task SaveStageAsync(TrainingSupportRow row)
    {
        var (id, stage) = (row.Choice.Card.Id, row.Stage);
        if (GetStage(row.Choice) == stage)
        {
            return;
        }

        await SaveAsync(d => d with { SupportStages = new Dictionary<int, int>(d.SupportStages) { [id] = stage } });
    }

    private async Task SaveAsync(Func<PlanData, PlanData> update)
    {
        try
        {
            await _store.UpdateAsync(update);
            Message = "";
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Message = $"トレーニングの設定を保存できませんでした: {e.Message}";
        }
    }

    private void Refresh()
    {
        if (_updating)
        {
            return;
        }

        CharacterText = Character.Selected is { } character
            ? $"{character.Name}(成長率 {GetGrowthText(character.Card.Growth)})"
            : "育成ウマ娘なし(成長率 0%)";
        var supports = Supports.Select(s => s.Create()).ToArray();
        foreach (var column in Columns.Where(c => c.Option is not null))
        {
            TrainingSupport[] members = [.. supports.Where((_, i) => Supports[i].Cells.Any(c => c.IsOn && c.Type == column.Type))];
            TrainingType?[] guests = [.. column.Guests.SelectMany(g => Enumerable.Repeat(g.Type, g.Count))];
            column.SetResult(
                _calculator.Calculate(CreateRequest(column, members, guests, supports)), members.Length + guests.Length, _catalog.Rules.MaxMembers);
        }

        RefreshComparison();
    }

    private TrainingRequest CreateRequest(
        TrainingColumn column, IReadOnlyList<TrainingSupport> members, IReadOnlyList<TrainingType?> guests, IReadOnlyList<TrainingSupport> deck) => new()
        {
            ScenarioId = Scenario.Id,
            Type = column.Type,
            Option = column.Option!,
            Supports = members,
            Guests = guests,
            Growth = Character.Selected?.Card.Growth ?? new(0, 0, 0, 0, 0),
            Mood = Mood,
            Situation = CreateSituation(deck),
            Festival = new()
            {
                Levels = Columns.ToDictionary(c => c.Type, c => c.PerformanceLevel),
                Teachings = Columns.Where(c => c.Teaching is not null).ToDictionary(c => c.Type, c => new TeachingSlot(c.Teaching!.Value, c.TransformedFrom)),
                BonusFriendship = Bonus.Friendship,
                IsSupporting = IsSupporting,
            },
        };

    private TrainingSituation CreateSituation(IReadOnlyList<TrainingSupport> deck) => new()
    {
        Energy = Math.Max(0, Energy),
        MaxEnergy = Math.Max(100, MaxEnergy),
        Fans = Math.Max(0, Fans),
        SpeedSkills = Math.Max(0, SpeedSkills),
        AccelerationSkills = Math.Max(0, AccelerationSkills),
        RecoverySkills = Math.Max(0, RecoverySkills),
        FriendshipTrainings = Math.Max(0, FriendshipTrainings),
        DeckTypes = [.. deck.Select(s => s.Card.Type)],
        TotalBond = deck.Sum(s => s.Bond),
        TotalTrainingLevel = Columns.Sum(c => c.Option is { IsPractice: true } ? c.PerformanceLevel : c.Option?.Level ?? 0),
    };

    private void RefreshComparison()
    {
        if (!IsComparing || _updating)
        {
            return;
        }

        var text = SearchText.Trim();
        var deck = Supports.Select(s => s.Create()).ToArray();
        Comparison = [.. _supports.All
            .Where(c => Filter.Matches(c.Card)
                && (!OnlyChecked || _checked.Contains(c.Card.Id))
                && (text.Length == 0 || c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .Select(c => CreateComparison(c, deck))];
    }

    /// <summary>ほかの参加者や教えの影響を受けない、カードだけの性能を出す。友人は、スピードで数える。</summary>
    private SupportPerformanceRow CreateComparison(SupportChoice choice, IReadOnlyList<TrainingSupport> deck)
    {
        var type = choice.Card.Type.GetTraining() ?? TrainingType.Speed;
        var column = Columns.First(c => c.Type == type);
        var support = new TrainingSupport(choice.Card, ComparisonStage, 100, true);
        var request = CreateRequest(column, [support], [], deck);
        var result = _calculator.Calculate(request);
        var situation = request.Situation with
        {
            Training = type,
            TrainingLevel = column.Option!.IsPractice ? column.PerformanceLevel : column.Option.Level,
            IsFriendship = result.IsFriendship,
        };
        return new(choice, ComparisonStage, situation, result.Base, _checked.Contains(choice.Card.Id), (id, isOn) =>
        {
            if (isOn)
            {
                _checked.Add(id);
            }
            else
            {
                _checked.Remove(id);
            }
        });
    }

    private static string GetGrowthText(StatValues growth)
    {
        var parts = TrainingTypes.All
            .Zip([growth.Speed, growth.Stamina, growth.Power, growth.Guts, growth.Wisdom])
            .Where(x => x.Second != 0)
            .Select(x => $"{Labels.Get(x.First)} {x.Second}%");
        return string.Join("、", parts.DefaultIfEmpty("なし"));
    }
}
