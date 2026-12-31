using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>サポートカード 1 枚の列。</summary>
/// <param name="Gain">収益と、得るスキル。</param>
public sealed record DeckSkillColumn(SupportChoice Choice, SupportGainViewModel Gain);

/// <summary>本育成のサポートカードで得るスキルを、カードごとに並べる ViewModel。</summary>
public sealed partial class DeckSkillsViewModel : ObservableObject
{
    private readonly PlannerViewModel _planner;

    public DeckSkillsViewModel(PlannerViewModel planner)
    {
        _planner = planner;
        planner.MainDeck.Changed += (_, _) => Refresh();
        planner.PropertyChanged += OnPlannerChanged;
        Refresh();
    }

    /// <summary>スキルの評価に使う、レースの条件。</summary>
    public ConditionViewModel Condition => _planner.Condition;

    [ObservableProperty]
    public partial IReadOnlyList<DeckSkillColumn> Columns { get; private set; } = [];

    /// <summary>列が無いときの案内。</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    private void OnPlannerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlannerViewModel.SupportGains))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var gains = _planner.SupportGains;
        Columns = [.. _planner.MainDeck.Cards.Where(c => gains.ContainsKey(c.Card.Id)).Select(c => new DeckSkillColumn(c, gains[c.Card.Id]))];
        Message = _planner.MainDeck.Cards.Count == 0 ? "「因子周回」のタブで、本育成のサポートカードを入れてください"
            : Columns.Count == 0 ? "評価しています"
            : "";
    }
}
