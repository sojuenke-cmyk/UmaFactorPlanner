using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>選べるサポートカード。</summary>
/// <param name="SkillNames">ヒントとイベントで得るスキルの名前(絞り込み用)。</param>
public sealed record SupportChoice(SupportCard Card, string ImagePath, IReadOnlyList<string> SkillNames)
{
    public string Name => $"{Card.Rarity} {Card.Title} {Card.Name}";

    /// <summary>得意トレーニング。</summary>
    public string TypeName => Labels.Get(Card.Type);
}

/// <summary>選べるサポートカードの一覧。新しい順。</summary>
public sealed class SupportChoices
{
    private readonly Dictionary<int, SupportChoice> _byId;

    public SupportChoices(CardCatalog cards, SkillCatalog skills, CardImageStore images)
    {
        All = [.. cards.Supports
            .OrderByDescending(c => c.Rarity)
            .ThenByDescending(c => c.PublishedAt)
            .ThenByDescending(c => c.Id)
            .Select(c => new SupportChoice(
                c,
                images.GetSupportPath(c.Id),
                [.. c.HintSkillIds.Concat(c.GetEventSkillIds()).Distinct().Select(s => skills.Find(s)?.Name).OfType<string>()]))];
        _byId = All.ToDictionary(c => c.Card.Id);
    }

    public IReadOnlyList<SupportChoice> All { get; }

    public SupportChoice? Find(int cardId) => _byId.GetValueOrDefault(cardId);
}

/// <summary>一覧の 1 枚。</summary>
/// <param name="Gain">収益。無ければ null。</param>
public sealed record SupportItem(SupportChoice Choice, SupportGainViewModel? Gain);

/// <summary>サポートカードの並べ方。</summary>
public enum SupportSort
{
    /// <summary>レアリティと、新しい順。</summary>
    Newest,

    /// <summary>収益。</summary>
    Gain,
}

/// <summary>編成の ViewModel。アイコンの一覧から 6 枚まで選ぶ。</summary>
public sealed partial class DeckViewModel : ObservableObject
{
    private readonly SupportChoices _choices;
    private IReadOnlyDictionary<int, SupportGainViewModel> _gains = new Dictionary<int, SupportGainViewModel>();

    /// <param name="hasGain">収益と、得るスキルの内訳を出すか。</param>
    public DeckViewModel(string title, SupportChoices choices, bool hasGain = true)
    {
        HasGain = hasGain;
        Title = title;
        _choices = choices;
        Filter.Changed += (_, _) => Refresh();
    }

    /// <summary>編成が変わった。</summary>
    public event EventHandler? Changed;

    public string Title { get; }

    /// <summary>収益と、得るスキルの内訳を出すか。</summary>
    public bool HasGain { get; }

    /// <summary>名前での絞り込みの説明。</summary>
    public string SearchToolTip => HasGain ? "カード名かスキル名" : "カード名";

    public ObservableCollection<SupportChoice> Cards { get; } = [];

    /// <summary>まだ入れられるか。</summary>
    public bool CanAdd => Cards.Count < FactorPlan.DeckSize;

    /// <summary>一覧を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>絞り込んだ選択肢。一覧を閉じている間は、作り直さない。</summary>
    [ObservableProperty]
    public partial ObservableCollection<SupportItem> Items { get; private set; } = [];

    public static IReadOnlyList<Choice<SupportSort>> Sorts { get; } =
        [new(SupportSort.Newest, "新しい順"), new(SupportSort.Gain, "バ身の合計")];

    [ObservableProperty]
    public partial SupportSort Sort { get; set; }

    /// <summary>内訳を見ているカード。無ければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoDetail))]
    public partial SupportItem? Detail { get; private set; }

    public bool HasNoDetail => Detail is null;

    /// <summary>名前・二つ名・スキル名での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>種類とレアリティでの絞り込み。</summary>
    public SupportFilter Filter { get; } = new();

    public IReadOnlyList<int> Ids => [.. Cards.Select(c => c.Card.Id)];

    /// <summary>収益を入れ替える。内訳は、同じカードのものにする。</summary>
    public void SetGains(IReadOnlyDictionary<int, SupportGainViewModel> gains)
    {
        _gains = gains;
        Refresh();
        ShowDetail(Detail?.Choice);
    }

    /// <summary>入れずに、内訳を見る。</summary>
    [RelayCommand]
    private void ShowDetail(SupportChoice? choice) => Detail = choice is null ? null : CreateItem(choice);

    /// <summary>編成をまとめて入れ替える。</summary>
    public void Load(IEnumerable<int> ids)
    {
        Cards.Clear();
        foreach (var choice in ids.Select(_choices.Find).OfType<SupportChoice>().Take(FactorPlan.DeckSize))
        {
            Cards.Add(choice);
        }

        Notify();
    }

    /// <summary>同じカードか、同じウマ娘のカードが入っているか。</summary>
    public bool Conflicts(SupportCard card) =>
        Cards.Any(c => c.Card.Id == card.Id || c.Card.CharacterIds.Intersect(card.CharacterIds).Any());

    /// <summary>入れる。空きが無いか、同じウマ娘のカードがあれば入れない。</summary>
    [RelayCommand]
    private void Add(SupportChoice choice)
    {
        if (!CanAdd || Conflicts(choice.Card))
        {
            return;
        }

        Cards.Add(choice);
        IsOpen = IsOpen && CanAdd;
        Notify();
    }

    [RelayCommand]
    private void Remove(SupportChoice choice)
    {
        Cards.Remove(choice);
        Notify();
    }

    [RelayCommand]
    private void Clear()
    {
        Cards.Clear();
        Notify();
    }

    partial void OnIsOpenChanged(bool value) => Refresh();

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnSortChanged(SupportSort value) => Refresh();

    private void Notify()
    {
        OnPropertyChanged(nameof(CanAdd));
        Refresh();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        if (!IsOpen)
        {
            return;
        }

        var text = SearchText.Trim();
        var matched = _choices.All.Where(c =>
            Filter.Matches(c.Card)
            && !Conflicts(c.Card)
            && (text.Length == 0
                || c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || HasGain && c.SkillNames.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase))))
            .Select(CreateItem);
        SupportItem[] items = [.. Sort == SupportSort.Gain ? matched.OrderByDescending(i => i.Gain?.Total) : matched];

        // 入れたカードの分だけ減るときは、一覧を作り直さない。
        if (!Items.TrySync(items, 40))
        {
            Items = [.. items];
        }
    }

    private SupportItem CreateItem(SupportChoice choice) => new(choice, _gains.GetValueOrDefault(choice.Card.Id));
}
