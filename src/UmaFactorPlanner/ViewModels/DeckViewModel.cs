using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Planning;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.ViewModels;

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

/// <summary>編成の ViewModel。アイコンの一覧から 6 枚まで選ぶ。</summary>
public sealed partial class DeckViewModel : ObservableObject
{
    private readonly SupportChoices _choices;

    public DeckViewModel(string title, SupportChoices choices)
    {
        Title = title;
        _choices = choices;
        Filter.Changed += (_, _) => Refresh();
    }

    /// <summary>編成が変わった。</summary>
    public event EventHandler? Changed;

    public string Title { get; }

    public ObservableCollection<SupportChoice> Cards { get; } = [];

    /// <summary>まだ入れられるか。</summary>
    public bool CanAdd => Cards.Count < FactorPlan.DeckSize;

    /// <summary>一覧を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>絞り込んだ選択肢。一覧を閉じている間は、作り直さない。</summary>
    [ObservableProperty]
    public partial ObservableCollection<SupportChoice> Items { get; private set; } = [];

    /// <summary>名前・二つ名・スキル名での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    /// <summary>種類とレアリティでの絞り込み。</summary>
    public SupportFilter Filter { get; } = new();

    public IReadOnlyList<int> Ids => [.. Cards.Select(c => c.Card.Id)];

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
        SupportChoice[] items = [.. _choices.All.Where(c =>
            Filter.Matches(c.Card)
            && !Conflicts(c.Card)
            && (text.Length == 0
                || c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || c.SkillNames.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase))))];

        // 入れたカードの分だけ減るときは、一覧を作り直さない。
        if (!Items.TrySync(items, 40))
        {
            Items = [.. items];
        }
    }
}
