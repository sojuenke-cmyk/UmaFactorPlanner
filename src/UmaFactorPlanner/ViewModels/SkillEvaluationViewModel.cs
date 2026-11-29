using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Services;

namespace UmaFactorPlanner.ViewModels;

/// <summary>目標の設定と、スキルの評価の ViewModel。</summary>
public sealed partial class SkillEvaluationViewModel : ObservableObject
{
    private readonly UserDataSession _session;
    private readonly CourseCatalog _courses;
    private readonly SkillCatalog _skills;
    private readonly FactorCatalog _factors;
    private readonly CardCatalog _cards;
    private readonly SkillSourceCatalog _sources;
    private readonly IDialogService _dialogs;
    private readonly HashSet<int> _wanted = [];
    private IReadOnlyList<SkillRowViewModel> _rows = [];
    private bool _updatingGoals;

    public SkillEvaluationViewModel(
        UserDataSession session, CourseCatalog courses, SkillCatalog skills, FactorCatalog factors, CardCatalog cards,
        CharacterChoices characters, SkillSourceCatalog sources, IDialogService dialogs)
    {
        _session = session;
        _courses = courses;
        _skills = skills;
        _factors = factors;
        _cards = cards;
        _sources = sources;
        _dialogs = dialogs;
        Edit = new(courses, characters);
        session.Changed += (_, _) => RefreshGoals();
    }

    public RaceGoalEditViewModel Edit { get; }

    /// <summary>保存した目標。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<RaceGoal> Goals { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial RaceGoal? SelectedGoal { get; set; }

    /// <summary>絞り込んだ評価。平均のバ身が大きい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SkillRowViewModel> Rows { get; private set; } = [];

    [ObservableProperty]
    public partial SkillRowViewModel? SelectedRow { get; set; }

    /// <summary>欲しい因子。</summary>
    public ObservableCollection<FactorDefinition> Wanted { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool ShowInherited { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowCommon { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowRare { get; set; } = true;

    /// <summary>走るウマ娘の固有と進化。</summary>
    [ObservableProperty]
    public partial bool ShowOwn { get; set; } = true;

    /// <summary>因子で得られるものだけ。</summary>
    [ObservableProperty]
    public partial bool OnlyFactor { get; set; }

    /// <summary>展開などに左右されるものを除く。</summary>
    [ObservableProperty]
    public partial bool OnlyCertain { get; set; }

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>評価した条件。</summary>
    [ObservableProperty]
    public partial string EvaluatedFor { get; private set; } = "";

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task EvaluateAsync(CancellationToken cancellationToken)
    {
        var error = Edit.GetError();
        if (error.Length > 0)
        {
            Message = error;
            return;
        }

        var goal = Edit.ToGoal(_wanted);
        Message = "評価しています";
        try
        {
            var evaluations = await Task.Run(() => Evaluate(goal, cancellationToken), cancellationToken);
            foreach (var row in _rows)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            _rows = [.. evaluations.Select(CreateRow)];
            EvaluatedFor = $"{Edit.Course.Name} {Labels.Strategies.First(s => s.Value == goal.Strategy).Name}";
            Message = "";
            Filter();
        }
        catch (OperationCanceledException)
        {
            Message = "評価を中断しました";
        }
        catch (Exception e) when (e is InvalidOperationException or AggregateException)
        {
            Message = $"評価できませんでした: {e.GetBaseException().Message}";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var error = Edit.GetError();
        if (error.Length > 0)
        {
            Message = error;
            return;
        }

        var goal = Edit.ToGoal(_wanted);
        if (await UpdateAsync(d => d with { Goals = [.. d.Goals.Where(g => g.Id != goal.Id), goal] }))
        {
            Select(goal.Id);
            Edit.Name = goal.Name;
            Message = "目標を保存しました";
        }
    }

    [RelayCommand]
    private void New()
    {
        Select(null);
        Load(new() { Id = Guid.NewGuid(), Name = "新しい目標", CourseId = Edit.Course?.Id ?? _courses.Courses[0].Id });
    }

    private bool HasGoal() => SelectedGoal is not null;

    [RelayCommand(CanExecute = nameof(HasGoal))]
    private async Task DeleteAsync()
    {
        var goal = SelectedGoal!;
        if (_dialogs.Confirm($"目標「{goal.Name}」を削除します。元に戻せません。")
            && await UpdateAsync(d => d with { Goals = [.. d.Goals.Where(g => g.Id != goal.Id)] }))
        {
            New();
        }
    }

    [RelayCommand]
    private void Unwant(FactorDefinition factor) => SetWanted(factor, false);

    partial void OnSelectedGoalChanged(RaceGoal? value)
    {
        if (!_updatingGoals && value is not null)
        {
            Load(value);
        }
    }

    partial void OnSearchTextChanged(string value) => Filter();

    partial void OnShowInheritedChanged(bool value) => Filter();

    partial void OnShowCommonChanged(bool value) => Filter();

    partial void OnShowRareChanged(bool value) => Filter();

    partial void OnShowOwnChanged(bool value) => Filter();

    partial void OnOnlyFactorChanged(bool value) => Filter();

    partial void OnOnlyCertainChanged(bool value) => Filter();

    /// <summary>得られるスキルだけを評価する。固有と進化は、走るウマ娘のものに限る。</summary>
    private List<SkillEvaluation> Evaluate(RaceGoal goal, CancellationToken cancellationToken)
    {
        var evaluator = new SkillEvaluator(goal.CreateContext(_courses));
        var skills = _skills.Skills.Where(s => s.Form switch
        {
            SkillForm.Common or SkillForm.Rare or SkillForm.InheritedUnique => _sources.Get(s.Id).Any(),
            SkillForm.Unique or SkillForm.Evolved => goal.CharacterCardId is { } id && _sources.Get(s.Id).Any(x => x.CardId == id),
            _ => false,
        });
        return [.. skills
            .AsParallel().AsOrdered().WithCancellation(cancellationToken)
            .Select(s => evaluator.Evaluate(s, goal.UniqueLevel))
            .Where(e => e.CanActivate)
            .AsSequential()
            .OrderByDescending(e => e.Bashin.Average)];
    }

    private SkillRowViewModel CreateRow(SkillEvaluation evaluation)
    {
        var factor = _factors.GetBySkill(evaluation.Skill.Id).FirstOrDefault();
        var row = new SkillRowViewModel(
            evaluation, factor, [.. _sources.Get(evaluation.Skill.Id)], _cards, factor is not null && _wanted.Contains(factor.Id));
        row.PropertyChanged += OnRowChanged;
        return row;
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SkillRowViewModel.IsWanted) && sender is SkillRowViewModel { Factor: { } factor } row)
        {
            SetWanted(factor, row.IsWanted);
        }
    }

    private void SetWanted(FactorDefinition factor, bool isWanted)
    {
        if (isWanted ? !_wanted.Add(factor.Id) : !_wanted.Remove(factor.Id))
        {
            return;
        }

        if (isWanted)
        {
            Wanted.Add(factor);
        }
        else
        {
            Wanted.Remove(factor);
        }

        foreach (var row in _rows.Where(r => r.Factor == factor))
        {
            row.IsWanted = isWanted;
        }
    }

    private void Load(RaceGoal goal)
    {
        Edit.Load(goal);
        foreach (var factor in Wanted.ToArray())
        {
            SetWanted(factor, false);
        }

        foreach (var factor in goal.WantedFactorIds.Select(_factors.Find).OfType<FactorDefinition>())
        {
            SetWanted(factor, true);
        }
    }

    private void Filter()
    {
        Rows = [.. _rows.Where(r =>
            (r.Skill.Form switch
            {
                SkillForm.InheritedUnique => ShowInherited,
                SkillForm.Common => ShowCommon,
                SkillForm.Rare => ShowRare,
                _ => ShowOwn,
            })
            && (!OnlyFactor || r.CanWant)
            && (!OnlyCertain || r.Evaluation.Assumptions.Count == 0)
            && r.Name.Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase))];
    }

    private void RefreshGoals()
    {
        var id = SelectedGoal?.Id;
        var isFirst = Goals.Count == 0 && SelectedGoal is null;
        _updatingGoals = true;
        Goals = [.. _session.Data.Goals.OrderBy(g => g.Name, StringComparer.CurrentCulture)];
        SelectedGoal = Goals.FirstOrDefault(g => g.Id == id);
        _updatingGoals = false;

        // 起動したときは、最後に保存した目標を開く。
        if (isFirst && Wanted.Count == 0 && _session.Data.Goals is [.., var last])
        {
            Select(last.Id);
            Load(last);
        }
    }

    private void Select(Guid? id)
    {
        _updatingGoals = true;
        SelectedGoal = Goals.FirstOrDefault(g => g.Id == id);
        _updatingGoals = false;
    }

    private async Task<bool> UpdateAsync(Func<UserData, UserData> update)
    {
        try
        {
            await _session.UpdateAsync(update);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存できませんでした: {e.Message}";
            return false;
        }
    }
}
