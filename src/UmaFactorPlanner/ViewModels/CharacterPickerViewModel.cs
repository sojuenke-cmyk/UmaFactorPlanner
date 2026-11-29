using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Images;

namespace UmaFactorPlanner.ViewModels;

/// <summary>選べる育成ウマ娘。</summary>
/// <param name="ImagePath">アイコンの画像。</param>
public sealed record CharacterChoice(CharacterCard Card, string ImagePath)
{
    public string Name => $"{Card.CharacterName} {Card.Title}";
}

/// <summary>選べる育成ウマ娘の一覧。同じウマ娘の衣装違いを続けて並べる。</summary>
public sealed class CharacterChoices(CardCatalog cards, CardImageStore images)
{
    public IReadOnlyList<CharacterChoice> All { get; } =
    [
        .. cards.Characters
            .OrderBy(c => c.CharacterName, StringComparer.CurrentCulture)
            .ThenBy(c => c.CharacterId)
            .ThenBy(c => c.Id)
            .Select(c => new CharacterChoice(c, images.GetCharacterPath(c.Id))),
    ];

    public CharacterChoice? Find(int? cardId) => cardId is null ? null : All.FirstOrDefault(c => c.Card.Id == cardId);
}

/// <summary>選ぶときに出す相性。</summary>
/// <param name="Pair">2 人の相性。</param>
/// <param name="Total">選んだときの相性の合計。</param>
public sealed record CharacterAffinity(int Pair, int Total);

/// <summary>一覧の 1 人。</summary>
/// <param name="Score">並べ替えに使う相性。無ければ null。</param>
public sealed record CharacterItem(CharacterChoice Choice, int? Score);

/// <summary>アイコンで育成ウマ娘を選ぶ ViewModel。</summary>
public sealed partial class CharacterPickerViewModel : ObservableObject
{
    private readonly CharacterChoices _choices;
    private IReadOnlyDictionary<int, CharacterAffinity>? _affinities;

    public CharacterPickerViewModel(CharacterChoices choices)
    {
        _choices = choices;
        Refresh();
    }

    /// <summary>並べ方。</summary>
    public static IReadOnlyList<string> Sorts { get; } = ["五十音", "相性", "相性の合計"];

    /// <summary>絞り込んだ選択肢。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CharacterItem> Items { get; private set; } = [];

    /// <summary>選んだ育成ウマ娘。決めていなければ null。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial CharacterChoice? Selected { get; private set; }

    /// <summary>一覧を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>名前・二つ名・通称での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial int SortIndex { get; set; }

    /// <summary>相性で並べられるか。</summary>
    [ObservableProperty]
    public partial bool HasAffinity { get; private set; }

    /// <summary>カードの ID で選ぶ。</summary>
    public void Select(int? cardId) => Selected = _choices.Find(cardId);

    /// <summary>一覧を開く。相性があれば、相性の合計の順に並べる。</summary>
    public void Open(int? cardId, IReadOnlyDictionary<int, CharacterAffinity>? affinities)
    {
        _affinities = affinities;
        HasAffinity = affinities is not null;
        SortIndex = HasAffinity ? 2 : 0;
        Select(cardId);
        SearchText = "";
        Refresh();
        IsOpen = true;
    }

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
        }
    }

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnSortIndexChanged(int value) => Refresh();

    private void Refresh()
    {
        var text = SearchText.Trim();
        var items = _choices.All
            .Where(c => text.Length == 0
                || c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || c.Card.CommonName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            .Select(c => new CharacterItem(c, GetScore(c)));
        Items = SortIndex == 0 || _affinities is null ? [.. items] : [.. items.OrderByDescending(i => i.Score)];
    }

    private int? GetScore(CharacterChoice choice) => _affinities?.GetValueOrDefault(choice.Card.Id) is { } affinity
        ? SortIndex == 2 ? affinity.Total : affinity.Pair
        : null;
}
