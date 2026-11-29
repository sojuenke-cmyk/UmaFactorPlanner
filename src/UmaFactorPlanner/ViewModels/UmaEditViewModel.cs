using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;

namespace UmaFactorPlanner.ViewModels;

/// <summary>確認・修正する 1 人分の ViewModel。</summary>
public sealed partial class UmaEditViewModel : ObservableObject
{
    private readonly FactorCatalog _factors;

    public UmaEditViewModel(
        string role, CharacterChoices characters, FactorCatalog factors, int? cardId, IEnumerable<FactorEditViewModel> items)
    {
        Role = role;
        _factors = factors;
        Character = new(characters) { SelectedCard = characters.Find(cardId)?.Card };
        Character.PropertyChanged += OnCharacterChanged;
        foreach (var item in items)
        {
            Add(item);
        }
    }

    /// <summary>内容が変わった。</summary>
    public event EventHandler? Changed;

    /// <summary>本人か継承元か。</summary>
    public string Role { get; }

    /// <summary>ウマ娘の選択。</summary>
    public CharacterPickerViewModel Character { get; }

    public ObservableCollection<FactorEditViewModel> Factors { get; } = [];

    public CharacterCard? SelectedCard
    {
        get => Character.SelectedCard;
        set => Character.SelectedCard = value;
    }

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

    private void OnCharacterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CharacterPickerViewModel.Selected))
        {
            OnPropertyChanged(nameof(SelectedCard));
            Notify();
        }
    }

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
            && sender is FactorEditViewModel { SelectedFactor.CharacterCardId: { } id })
        {
            Character.Select(id);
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
