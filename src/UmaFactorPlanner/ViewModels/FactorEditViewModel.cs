using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Importing;

namespace UmaFactorPlanner.ViewModels;

/// <summary>確認・修正する因子 1 つの ViewModel。</summary>
public sealed partial class FactorEditViewModel : ObservableObject
{
    private readonly ReadFactor? _read;
    private readonly FactorDefinition? _initial;

    /// <summary>手で足す因子、または登録済みの因子。</summary>
    public FactorEditViewModel(IReadOnlyList<FactorDefinition> choices, Factor? factor = null)
    {
        Choices = choices;
        SelectedFactor = _initial = factor?.Definition;
        Stars = factor?.Stars ?? 1;
    }

    /// <summary>読み取った因子。候補を先に並べる。</summary>
    public FactorEditViewModel(FactorCatalog catalog, PixelImage image, ReadFactor read)
    {
        _read = read;
        Image = image;
        var candidates = read.Candidates.Select(c => c.Factor).ToArray();
        Choices = [.. candidates, .. catalog.Factors.Where(f => f.Color == read.Cell.Color).Except(candidates)];
        SelectedFactor = _initial = read.Best;
        Stars = read.Cell.Stars;
        NeedsCheck = !read.IsCertain;
    }

    public static IReadOnlyList<int> StarChoices { get; } = [1, 2, 3];

    /// <summary>読み取った画像。手で足したものなら null。</summary>
    public PixelImage? Image { get; }

    public FactorCell? Cell => _read?.Cell;

    public IReadOnlyList<FactorDefinition> Choices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Color))]
    public partial FactorDefinition? SelectedFactor { get; set; }

    [ObservableProperty]
    public partial int Stars { get; set; }

    /// <summary>読み取りに自信が無く、確認を待っているか。</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool NeedsCheck { get; private set; }

    public FactorColor? Color => SelectedFactor?.Color ?? Cell?.Color;

    public Factor? ToFactor() => SelectedFactor is null ? null : new(SelectedFactor, Stars);

    /// <summary>確定した名前から文字の形を覚える。</summary>
    public void Learn(FactorNameMatcher matcher)
    {
        if (_read?.Text is { } text && SelectedFactor is { } factor)
        {
            matcher.Learn(text, factor, !_read.IsCertain || factor != _initial);
        }
    }

    partial void OnSelectedFactorChanged(FactorDefinition? value) => NeedsCheck = false;

    [RelayCommand(CanExecute = nameof(NeedsCheck))]
    private void Confirm() => NeedsCheck = false;
}
