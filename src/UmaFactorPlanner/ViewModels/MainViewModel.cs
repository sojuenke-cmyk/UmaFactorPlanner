using CommunityToolkit.Mvvm.ComponentModel;

namespace UmaFactorPlanner.ViewModels;

/// <summary>メイン画面の ViewModel。</summary>
public sealed partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; set; } = "因子周回プランナー";
}