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

/// <summary>アイコンで育成ウマ娘を選ぶ ViewModel。</summary>
public sealed partial class CharacterPickerViewModel(CharacterChoices choices) : ObservableObject
{
    /// <summary>絞り込んだ選択肢。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CharacterChoice> Items { get; private set; } = choices.All;

    /// <summary>選んだ育成ウマ娘。決めていなければ null。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedCard))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    public partial CharacterChoice? Selected { get; private set; }

    /// <summary>一覧を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>名前・二つ名・通称での絞り込み。</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    public CharacterCard? SelectedCard
    {
        get => Selected?.Card;
        set => Selected = choices.Find(value?.Id);
    }

    /// <summary>カードの ID で選ぶ。</summary>
    public void Select(int? cardId) => Selected = choices.Find(cardId);

    [RelayCommand]
    private void Pick(CharacterChoice choice)
    {
        Selected = choice;
        IsOpen = false;
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Clear()
    {
        Selected = null;
        IsOpen = false;
    }

    partial void OnIsOpenChanged(bool value)
    {
        // 開くたびに、すべてを出す。
        if (value)
        {
            SearchText = "";
        }
    }

    partial void OnSearchTextChanged(string value)
    {
        var text = value.Trim();
        Items = text.Length == 0 ? choices.All : [.. choices.All.Where(c =>
            c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
            || c.Card.CommonName?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)];
    }
}
