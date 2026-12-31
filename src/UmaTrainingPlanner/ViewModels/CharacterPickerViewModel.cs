using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>選べる育成ウマ娘。</summary>
/// <param name="ImagePath">アイコンの画像。</param>
/// <param name="Events">育成イベント。</param>
public sealed record CharacterChoice(CharacterCard Card, string ImagePath, CardTrainingEvents Events)
{
    public string Name => $"{Card.CharacterName} {Card.Title}";

    /// <summary>得意な脚質。</summary>
    public IReadOnlyList<Strategy> Strategies { get; } = CharacterGainCalculator.GetStrategies(Card);

    /// <summary>固有のイベントで「切れ者」を取れるか(切れ族)。</summary>
    public bool IsFastLearner => Events.IsFastLearner;

    /// <summary>「切れ者」の印。取れなければ空。</summary>
    public string FastLearnerMark => Events.IsAfterRaceFastLearner ? "切れ レース後" : IsFastLearner ? "切れ" : "";

    /// <summary>「切れ者」を取れるイベント。取れなければ空。</summary>
    public string FastLearnerText => !IsFastLearner ? "" : string.Join('\n', Events.FastLearner
        .Select(e => Labels.Get(e.Section)
            + (e.Event.Length == 0 ? "" : $"「{e.Event}」")
            + (e.Choice.Length == 0 || e.Section == TrainingEventSection.Awakening ? "" : $" {e.Choice}")
            + (e.IsChance ? "(確率)" : "(条件を満たせば取得)"))
        .Prepend("切れ族: 固有のイベントで「切れ者」を取れます"));
}

/// <summary>選べる育成ウマ娘の一覧。同じウマ娘の衣装違いを続けて並べる。</summary>
public sealed class CharacterChoices(CardCatalog cards, TrainingEventCatalog events, CardImageStore images)
{
    public IReadOnlyList<CharacterChoice> All { get; } =
    [
        .. cards.Characters
            .OrderBy(c => c.CharacterName, StringComparer.CurrentCulture)
            .ThenBy(c => c.CharacterId)
            .ThenBy(c => c.Id)
            .Select(c => new CharacterChoice(c, images.GetCharacterPath(c.Id), events.Get(c.Id))),
    ];

    public CharacterChoice? Find(int? cardId) => cardId is null ? null : All.FirstOrDefault(c => c.Card.Id == cardId);
}

/// <summary>選ぶときに出す相性。</summary>
/// <param name="Pair">2 人の相性。</param>
/// <param name="Total">選んだときの相性の合計。</param>
public sealed record CharacterAffinity(int Pair, int Total);

/// <summary>一覧の 1 人。</summary>
/// <param name="Score">並べ替えに使う相性。無ければ null。</param>
/// <param name="Gain">収益。無ければ null。</param>
/// <param name="ShowsFastLearner">切れ族かを出すか。</param>
public sealed record CharacterItem(CharacterChoice Choice, int? Score, CharacterGainViewModel? Gain, bool ShowsFastLearner)
{
    /// <summary>「切れ者」の印。出さなければ空。</summary>
    public string FastLearnerMark => ShowsFastLearner ? Choice.FastLearnerMark : "";

    public string ToolTip => string.Join('\n', new[]
    {
        Choice.Name, ShowsFastLearner ? Choice.FastLearnerText : "", Gain?.Summary ?? "",
    }.Where(t => t.Length > 0));
}

/// <summary>並べ方。</summary>
public enum CharacterSort
{
    /// <summary>五十音。</summary>
    Name,

    /// <summary>相性。</summary>
    Affinity,

    /// <summary>相性の合計。</summary>
    TotalAffinity,

    /// <summary>収益。</summary>
    Gain,
}

/// <summary>アイコンで育成ウマ娘を選ぶ ViewModel。</summary>
public sealed partial class CharacterPickerViewModel : ObservableObject
{
    private readonly CharacterChoices _choices;
    private IReadOnlyDictionary<int, CharacterAffinity>? _affinities;
    private IReadOnlyDictionary<int, CharacterGainViewModel> _gains = new Dictionary<int, CharacterGainViewModel>();

    /// <param name="choices">選択肢。</param>
    /// <param name="hasGain">収益と、絞り込みを出すか。出さなければ、相性を出す。</param>
    /// <param name="hasFilter">収益を出さなくても、脚質と切れ族の絞り込みを出すか。</param>
    public CharacterPickerViewModel(CharacterChoices choices, bool hasGain = false, bool hasFilter = false)
    {
        _choices = choices;
        HasGain = hasGain;
        HasFilter = hasGain || hasFilter;
        Sorts = hasGain
            ? [new(CharacterSort.Name, "五十音"), new(CharacterSort.Gain, "バ身の合計")]
            : [new(CharacterSort.Name, "五十音"), new(CharacterSort.Affinity, "相性"), new(CharacterSort.TotalAffinity, "相性の合計")];
        Strategies = [.. CharacterGainCalculator.Strategies.Select(s =>
            new FilterOption<Strategy>(s, Labels.GetName(Labels.Strategies, s), OnFilterChanged))];
        Refresh();
    }

    /// <summary>得意な脚質での絞り込み。複数選べる。何も選ばなければ絞り込まない。</summary>
    public IReadOnlyList<FilterOption<Strategy>> Strategies { get; }

    /// <summary>切れ族だけを出すか。</summary>
    [ObservableProperty]
    public partial bool OnlyFastLearner { get; set; }

    /// <summary>並べ方。</summary>
    public IReadOnlyList<Choice<CharacterSort>> Sorts { get; }

    /// <summary>収益を出すか。</summary>
    public bool HasGain { get; }

    /// <summary>切れ族かと、脚質・切れ族の絞り込みを出すか。</summary>
    public bool HasFilter { get; }

    /// <summary>脚質の絞り込みの説明。</summary>
    public string StrategyToolTip => "適性が A 以上のウマ娘に絞り込み"
        + (HasGain ? "、その脚質で計算した収益を出します" : "ます") + "。複数選べます";

    public static IReadOnlyList<int> UniqueLevels { get; } = [.. Enumerable.Range(1, FactorPlan.MaxUniqueLevel)];

    /// <summary>収益での、固有スキルの Lv。</summary>
    [ObservableProperty]
    public partial int UniqueLevel { get; set; } = FactorPlan.MaxUniqueLevel;

    /// <summary>収益の状態。</summary>
    [ObservableProperty]
    public partial string GainMessage { get; set; } = "";

    /// <summary>内訳を見ているウマ娘。無ければ null。</summary>
    [ObservableProperty]
    public partial CharacterItem? Detail { get; private set; }

    /// <summary>選んだウマ娘の「切れ者」の印。出さなければ空。</summary>
    public string SelectedMark => Selected is { } selected ? CreateItem(selected).FastLearnerMark : "";

    /// <summary>選んだウマ娘の説明。選んでいなければ null。</summary>
    public string? SelectedToolTip => Selected is { } selected ? CreateItem(selected).ToolTip : null;

    /// <summary>絞り込んだ選択肢。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CharacterItem> Items { get; private set; } = [];

    /// <summary>選んだ育成ウマ娘。決めていなければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedToolTip), nameof(SelectedMark))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial CharacterChoice? Selected { get; private set; }

    /// <summary>一覧を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>名前・二つ名・通称での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial CharacterSort Sort { get; set; }

    /// <summary>並べ方を選べるか。</summary>
    public bool IsSortable => HasGain || HasAffinity;

    /// <summary>相性で並べられるか。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSortable))]
    public partial bool HasAffinity { get; private set; }

    /// <summary>カードの ID で選ぶ。</summary>
    public void Select(int? cardId) => Selected = _choices.Find(cardId);

    /// <summary>一覧を開く。相性があれば、相性の合計の順に並べる。</summary>
    public void Open(int? cardId, IReadOnlyDictionary<int, CharacterAffinity>? affinities)
    {
        _affinities = affinities;
        HasAffinity = affinities is not null;
        Sort = HasAffinity ? CharacterSort.TotalAffinity : CharacterSort.Name;
        Select(cardId);
        SearchText = "";
        Refresh();
        IsOpen = true;
    }

    /// <summary>収益を入れ替える。内訳は、同じウマ娘のものにする。</summary>
    public void SetGains(IReadOnlyDictionary<int, CharacterGainViewModel> gains)
    {
        _gains = gains;
        OnPropertyChanged(nameof(SelectedToolTip));
        Refresh();
        ShowDetail(Detail?.Choice);
    }

    /// <summary>選ばずに、内訳を見る。</summary>
    [RelayCommand]
    private void ShowDetail(CharacterChoice? choice) =>
        Detail = choice is null || !_gains.ContainsKey(choice.Card.Id) ? null : CreateFilteredItem(choice);

    /// <summary>選んだ。外したときは null。</summary>
    public event EventHandler<CharacterChoice?>? Picked;

    [RelayCommand]
    private void Pick(CharacterItem item)
    {
        Selected = item.Choice;
        IsOpen = false;
        Picked?.Invoke(this, item.Choice);
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Clear()
    {
        Selected = null;
        IsOpen = false;
        Picked?.Invoke(this, null);
    }

    partial void OnIsOpenChanged(bool value)
    {
        // 開くたびに、すべてを出す。
        if (value)
        {
            SearchText = "";
            ShowDetail(Selected);
        }
    }

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnSortChanged(CharacterSort value) => Refresh();

    partial void OnOnlyFastLearnerChanged(bool value) => Refresh();

    private void OnFilterChanged()
    {
        Refresh();
        ShowDetail(Detail?.Choice);
    }

    private void Refresh()
    {
        Strategy[] strategies = [.. Strategies.Where(o => o.IsOn).Select(o => o.Value)];
        var text = SearchText.Trim();
        var items = _choices.All
            .Where(c => text.Length == 0
                || c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || c.Card.CommonName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            .Where(c => (strategies.Length == 0 || c.Strategies.Intersect(strategies).Any()) && (!OnlyFastLearner || c.IsFastLearner))
            .Select(CreateFilteredItem);
        Items = Sort switch
        {
            CharacterSort.Gain => [.. items.OrderByDescending(i => i.Gain?.Total)],
            CharacterSort.Affinity or CharacterSort.TotalAffinity => [.. items.OrderByDescending(i => i.Score)],
            _ => [.. items],
        };
    }

    private CharacterItem CreateItem(CharacterChoice choice) =>
        new(choice, GetScore(choice), _gains.GetValueOrDefault(choice.Card.Id), HasFilter);

    /// <summary>脚質を絞り込んでいれば、その中で収益の最も大きいものを採用する。</summary>
    private CharacterItem CreateFilteredItem(CharacterChoice choice)
    {
        var item = CreateItem(choice);
        return item with { Gain = item.Gain?.Prefer([.. Strategies.Where(o => o.IsOn).Select(o => o.Value)]) };
    }

    private int? GetScore(CharacterChoice choice) => _affinities?.GetValueOrDefault(choice.Card.Id) is { } affinity
        ? Sort == CharacterSort.TotalAffinity ? affinity.Total : affinity.Pair
        : null;
}
