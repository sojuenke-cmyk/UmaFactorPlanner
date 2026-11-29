using CommunityToolkit.Mvvm.ComponentModel;

namespace UmaFactorPlanner.ViewModels;

/// <summary>メイン画面の ViewModel。</summary>
public sealed partial class MainViewModel(OwnedViewModel owned, ImageUpdateViewModel imageUpdate) : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; set; } = "因子周回プランナー";

    public OwnedViewModel Owned { get; } = owned;

    public ImageUpdateViewModel ImageUpdate { get; } = imageUpdate;
}
