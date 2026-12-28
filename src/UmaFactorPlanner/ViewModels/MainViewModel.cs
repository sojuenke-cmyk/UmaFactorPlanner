using CommunityToolkit.Mvvm.ComponentModel;

namespace UmaFactorPlanner.ViewModels;

/// <summary>メイン画面の ViewModel。</summary>
public sealed partial class MainViewModel(
    PlannerViewModel planner, DeckSkillsViewModel deckSkills, TrainingViewModel training, AccelerationViewModel acceleration, BlueprintViewModel blueprint, ImageUpdateViewModel imageUpdate,
    DataUpdateViewModel dataUpdate)
    : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; set; } = "因子周回プランナー";

    public PlannerViewModel Planner { get; } = planner;

    public DeckSkillsViewModel DeckSkills { get; } = deckSkills;

    public TrainingViewModel Training { get; } = training;

    public AccelerationViewModel Acceleration { get; } = acceleration;

    public BlueprintViewModel Blueprint { get; } = blueprint;

    public ImageUpdateViewModel ImageUpdate { get; } = imageUpdate;

    public DataUpdateViewModel DataUpdate { get; } = dataUpdate;
}
