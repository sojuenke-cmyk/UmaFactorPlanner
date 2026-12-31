using CommunityToolkit.Mvvm.ComponentModel;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>メイン画面の ViewModel。</summary>
public sealed partial class MainViewModel(
    PlannerViewModel planner, DeckSkillsViewModel deckSkills, TrainingViewModel training, AccelerationViewModel acceleration, BlueprintViewModel blueprint,
    FactorCheckViewModel factorCheck, ImageUpdateViewModel imageUpdate, DataUpdateViewModel dataUpdate)
    : ObservableObject
{
    [ObservableProperty]
    public partial string Title { get; set; } = "育成プランナー";

    public PlannerViewModel Planner { get; } = planner;

    public DeckSkillsViewModel DeckSkills { get; } = deckSkills;

    public TrainingViewModel Training { get; } = training;

    public AccelerationViewModel Acceleration { get; } = acceleration;

    public BlueprintViewModel Blueprint { get; } = blueprint;

    public FactorCheckViewModel FactorCheck { get; } = factorCheck;

    public ImageUpdateViewModel ImageUpdate { get; } = imageUpdate;

    public DataUpdateViewModel DataUpdate { get; } = dataUpdate;
}
