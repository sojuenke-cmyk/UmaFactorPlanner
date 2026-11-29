using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.ViewModels;

/// <summary>選べるウマ娘。</summary>
public sealed record CardChoice(CharacterCard Card, string Name);

/// <summary>確認・修正する 1 人分の ViewModel。</summary>
public sealed partial class UmaEditViewModel : ObservableObject
{
    private readonly FactorCatalog _factors;
    private readonly IReadOnlyDictionary<int, CharacterCard> _cards;

    public UmaEditViewModel(
        string role, CardCatalog cards, FactorCatalog factors, int? cardId, IEnumerable<FactorEditViewModel> items)
    {
        Role = role;
        _factors = factors;
        _cards = cards.Characters.ToDictionary(c => c.Id);
        Cards = [.. cards.Characters
            .OrderBy(c => c.CharacterName, StringComparer.CurrentCulture)
            .ThenBy(c => c.Id)
            .Select(c => new CardChoice(c, $"{c.CharacterName} {c.Title}"))];
        SelectedCard = cardId is { } id ? _cards.GetValueOrDefault(id) : null;
        foreach (var item in items)
        {
            Add(item);
        }
    }

    /// <summary>内容が変わった。</summary>
    public event EventHandler? Changed;

    /// <summary>本人か継承元か。</summary>
    public string Role { get; }

    public IReadOnlyList<CardChoice> Cards { get; }

    public ObservableCollection<FactorEditViewModel> Factors { get; } = [];

    [ObservableProperty]
    public partial CharacterCard? SelectedCard { get; set; }

    public int UncheckedCount => Factors.Count(f => f.NeedsCheck);

    /// <summary>名前の決まっていない因子があるか。</summary>
    public bool HasEmpty => Factors.Any(f => f.SelectedFactor is null);

    /// <summary>おかしなところ。無ければ空。登録は妨げない。</summary>
    public string Warning
    {
        get
        {
            var selected = Factors.Select(f => f.SelectedFactor).OfType<FactorDefinition>().ToArray();
            var messages = new List<string>();
            if (selected.Length > 0)
            {
                AddCount(FactorColor.Blue, "青因子", 1);
                AddCount(FactorColor.Red, "赤因子", 1);
                AddCount(FactorColor.Green, "緑因子", 0);
            }

            if (selected.Distinct().Count() != selected.Length)
            {
                messages.Add("同じ因子があります");
            }

            if (selected.FirstOrDefault(f => f.Color == FactorColor.Green) is { CharacterCardId: { } id }
                && SelectedCard is not null && SelectedCard.Id != id)
            {
                messages.Add("緑因子とウマ娘が合いません");
            }

            return string.Join("、", messages);

            void AddCount(FactorColor color, string name, int min)
            {
                var count = selected.Count(f => f.Color == color);
                if (count < min || count > 1)
                {
                    messages.Add($"{name}が {count} 個あります");
                }
            }
        }
    }

    public IReadOnlyList<Factor> ToFactors() => [.. Factors.Select(f => f.ToFactor()).OfType<Factor>()];

    partial void OnSelectedCardChanged(CharacterCard? value) => Notify();

    [RelayCommand]
    private void AddFactor()
    {
        Add(new(_factors.Factors));
        Notify();
    }

    [RelayCommand]
    private void RemoveFactor(FactorEditViewModel item)
    {
        item.PropertyChanged -= OnItemChanged;
        Factors.Remove(item);
        Notify();
    }

    private void Add(FactorEditViewModel item)
    {
        item.PropertyChanged += OnItemChanged;
        Factors.Add(item);
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 緑因子を直したら、ウマ娘も合わせる。
        if (e.PropertyName == nameof(FactorEditViewModel.SelectedFactor)
            && sender is FactorEditViewModel { SelectedFactor.CharacterCardId: { } id }
            && _cards.TryGetValue(id, out var card))
        {
            SelectedCard = card;
        }

        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(UncheckedCount));
        OnPropertyChanged(nameof(HasEmpty));
        OnPropertyChanged(nameof(Warning));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
