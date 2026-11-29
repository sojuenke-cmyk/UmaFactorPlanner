using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Core.Succession;
using UmaFactorPlanner.Services;

namespace UmaFactorPlanner.ViewModels;

/// <summary>枠に置く候補。</summary>
/// <param name="Affinity">置いたときの相性の合計。育成ウマ娘が決まっていなければ null。</param>
/// <param name="Problem">置けない組み合わせ。無ければ空。</param>
public sealed record PlacementCandidate(OwnedItemViewModel Item, int? Affinity, string Problem);

/// <summary>開始時の適性の表示。</summary>
/// <param name="IsNeeded">目標のコースと脚質に要るか。</param>
/// <param name="Note">A に足りない星など。</param>
public sealed record AptitudeRow(string Name, Aptitude Base, int Stars, Aptitude Result, bool IsNeeded, string Note);

/// <summary>因子の発動の表示。</summary>
/// <param name="Holders">持っている継承元と星。</param>
public sealed record ActivationRow(FactorDefinition Factor, string Holders, double EventRate, double CareerRate, double ExpectedCount, bool IsWanted);

/// <summary>開始時の能力の表示。</summary>
public sealed record StatRow(string Name, int Bonus, int Limit);

/// <summary>因子設計図の ViewModel。</summary>
public sealed partial class BlueprintViewModel : ObservableObject
{
    private static readonly string[] StatNames = ["スピード", "スタミナ", "パワー", "根性", "賢さ"];

    private readonly UserDataSession _session;
    private readonly CardCatalog _cards;
    private readonly CharacterChoices _characters;
    private readonly FactorCatalog _factors;
    private readonly CourseCatalog _courses;
    private readonly CardImageStore _images;
    private readonly InheritanceCalculator _calculator;
    private readonly IDialogService _dialogs;
    private readonly OwnedSearch _search;
    private Guid _id = Guid.NewGuid();
    private PedigreeNode _root = new();
    private bool _updatingLists;
    private bool _isFirst = true;

    public BlueprintViewModel(
        UserDataSession session, CardCatalog cards, CharacterChoices characters, FactorCatalog factors, CourseCatalog courses, CardImageStore images,
        InheritanceCalculator calculator, IDialogService dialogs)
    {
        _session = session;
        _cards = cards;
        _characters = characters;
        _factors = factors;
        _courses = courses;
        _images = images;
        _calculator = calculator;
        _dialogs = dialogs;
        _search = new(cards);
        Generations = [.. Enumerable.Range(0, PedigreePath.MaxGeneration + 1)
            .Select(g => (IReadOnlyList<PedigreeSlotViewModel>)[.. PedigreePath.GetGeneration(g).Select(p => new PedigreeSlotViewModel(p))])];
        SelectedSlot = Generations[0][0];
        session.Changed += (_, _) => RefreshLists();
        Refresh();
        Select(SelectedSlot);
    }

    /// <summary>世代ごとの枠。</summary>
    public IReadOnlyList<IReadOnlyList<PedigreeSlotViewModel>> Generations { get; }

    [ObservableProperty]
    public partial IReadOnlyList<Blueprint> Blueprints { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial Blueprint? SelectedBlueprint { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "新しい設計図";

    [ObservableProperty]
    public partial IReadOnlyList<RaceGoal> Goals { get; private set; } = [];

    [ObservableProperty]
    public partial RaceGoal? Goal { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanPlace))]
    public partial PedigreeSlotViewModel SelectedSlot { get; private set; }

    /// <summary>選んだ枠の手での編集。</summary>
    [ObservableProperty]
    public partial UmaEditViewModel? SlotEdit { get; private set; }

    [ObservableProperty]
    public partial string OwnedSearchText { get; set; } = "";

    /// <summary>選んだ枠に置ける所持。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PlacementCandidate> Candidates { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlaceCommand))]
    public partial PlacementCandidate? SelectedCandidate { get; set; }

    /// <summary>所持を置ける枠か。育成ウマ娘は、これから育てるので置けない。</summary>
    public bool CanPlace => SelectedSlot.Generation > 0;

    [ObservableProperty]
    public partial InheritanceResult? Result { get; private set; }

    /// <summary>相性の記号。</summary>
    [ObservableProperty]
    public partial string AffinityMark { get; private set; } = "";

    [ObservableProperty]
    public partial string Problems { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<StatRow> Stats { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<AptitudeRow> Aptitudes { get; private set; } = [];

    /// <summary>継承元の因子の発動。目標があれば、欲しいのに誰も持たない因子も含む。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ActivationRow> Activations { get; private set; } = [];

    /// <summary>欲しい因子のうち、継承元の誰かが持つ数。</summary>
    [ObservableProperty]
    public partial string WantedSummary { get; private set; } = "";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    [RelayCommand]
    private void Select(PedigreeSlotViewModel slot)
    {
        SelectedSlot.IsSelected = false;
        SelectedSlot = slot;
        slot.IsSelected = true;
        CreateSlotEdit();
        RefreshCandidates();
    }

    private bool HasCandidate() => SelectedCandidate is not null && CanPlace;

    /// <summary>選んだ枠に所持を置く。継承元 2 人も入る。</summary>
    [RelayCommand(CanExecute = nameof(HasCandidate))]
    private void Place()
    {
        // 最も遠い世代より先は持たない。
        var node = PedigreePath.Trim(
            PedigreePath.FromOwned(SelectedCandidate!.Item.Uma), PedigreePath.MaxGeneration - SelectedSlot.Generation);
        SetRoot(PedigreePath.Replace(_root, SelectedSlot.Path, node));
        CreateSlotEdit();
    }

    /// <summary>選んだ枠と、その継承元を空にする。</summary>
    [RelayCommand]
    private void Clear()
    {
        SetRoot(PedigreePath.Replace(_root, SelectedSlot.Path, null));
        CreateSlotEdit();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var blueprint = new Blueprint
        {
            Id = _id,
            Name = string.IsNullOrWhiteSpace(Name) ? "名前なし" : Name.Trim(),
            GoalId = Goal?.Id,
            Root = _root,
        };
        if (await UpdateAsync(d => d with { Blueprints = [.. d.Blueprints.Where(b => b.Id != _id), blueprint] }))
        {
            SelectBlueprint(_id);
            Message = "設計図を保存しました";
        }
    }

    [RelayCommand]
    private void New()
    {
        SelectBlueprint(null);
        Load(new() { Id = Guid.NewGuid(), Name = "新しい設計図", GoalId = Goal?.Id, Root = new() });
    }

    private bool HasBlueprint() => SelectedBlueprint is not null;

    [RelayCommand(CanExecute = nameof(HasBlueprint))]
    private async Task DeleteAsync()
    {
        var target = SelectedBlueprint!;
        if (_dialogs.Confirm($"設計図「{target.Name}」を削除します。元に戻せません。")
            && await UpdateAsync(d => d with { Blueprints = [.. d.Blueprints.Where(b => b.Id != target.Id)] }))
        {
            New();
        }
    }

    partial void OnSelectedBlueprintChanged(Blueprint? value)
    {
        if (!_updatingLists && value is not null)
        {
            Load(value);
        }
    }

    partial void OnGoalChanged(RaceGoal? value)
    {
        if (_updatingLists)
        {
            return;
        }

        // 目標にウマ娘があり、育成ウマ娘が決まっていなければ合わせる。
        if (value?.CharacterCardId is { } cardId && _root.CharacterCardId is null)
        {
            _root = _root with { CharacterCardId = cardId };
            CreateSlotEdit();
        }

        Refresh();
    }

    partial void OnOwnedSearchTextChanged(string value) => RefreshCandidates();

    private void Load(Blueprint blueprint)
    {
        _id = blueprint.Id;
        Name = blueprint.Name;
        _root = blueprint.Root;
        _updatingLists = true;
        Goal = Goals.FirstOrDefault(g => g.Id == blueprint.GoalId);
        _updatingLists = false;
        Message = "";
        Refresh();
        Select(Generations[0][0]);
    }

    private void SetRoot(PedigreeNode root)
    {
        _root = root;
        Message = "";
        Refresh();
        RefreshCandidates();
    }

    private void CreateSlotEdit()
    {
        var path = SelectedSlot.Path;
        var node = PedigreePath.Get(_root, path);
        var edit = new UmaEditViewModel(
            SelectedSlot.Role, _characters, _factors, node?.CharacterCardId,
            (node?.Factors ?? []).Select(f => new FactorEditViewModel(_factors.Factors, f)));

        // 手で変えたら、所持とは別のものになる。
        edit.Changed += (_, _) => SetRoot(PedigreePath.Update(_root, path, n => n with
        {
            OwnedId = null,
            CharacterCardId = edit.SelectedCard?.Id,
            Factors = edit.ToFactors(),
        }));
        SlotEdit = edit;
    }

    private void Refresh()
    {
        Result = _root.CharacterCardId is null ? null : _calculator.Calculate(_root);
        AffinityMark = Result?.Affinity.Total switch
        {
            null => "",
            >= AffinityResult.DoubleCircle => "◎",
            >= AffinityResult.Circle => "○",
            _ => "△",
        };
        Problems = Result is null ? "" : string.Join("、", Result.Problems.Select(GetProblem));
        Stats = Result is null ? [] : [.. Enum.GetValues<StatKind>()
            .Select(k => new StatRow(StatNames[(int)k], Result.StartStats[k], Result.StartStatLimits[k]))];
        Aptitudes = GetAptitudeRows();
        RefreshActivations();
        foreach (var slot in Generations.SelectMany(g => g))
        {
            UpdateSlot(slot);
        }
    }

    private void UpdateSlot(PedigreeSlotViewModel slot)
    {
        var node = PedigreePath.Get(_root, slot.Path) is { IsEmpty: false } found ? found : null;
        var card = node?.CharacterCardId is { } id ? _cards.GetCharacter(id) : null;
        var genes = node is null ? "" : string.Join(" ", _calculator.GetGeneForecasts(node)
            .Where(g => g.Outlook != GeneOutlook.None)
            .Select(g => $"{_factors.Get((int)g.Kind).Name}{(g.Outlook == GeneOutlook.Certain ? "◎" : "○")}{g.Stars}"));
        slot.Update(
            node,
            card?.CharacterName ?? (node is null ? "" : "(ウマ娘未定)"),
            card is null ? null : _images.GetCharacterPath(card.Id),
            genes,
            node is not null && GetSlot(slot.Path) is { } legacy ? Result?.Affinity.GetIndividual(legacy) : null);
    }

    private IReadOnlyList<AptitudeRow> GetAptitudeRows()
    {
        if (Result is null)
        {
            return [];
        }

        var needed = GetNeededAptitudes();
        return [.. Result.StartAptitudes
            .Select(a =>
            {
                var isNeeded = needed.Contains(a.Kind);
                return new AptitudeRow(_factors.Get((int)a.Kind).Name, a.Base, a.Stars, a.Result, isNeeded, isNeeded ? GetNote(a) : "");
            })
            .OrderByDescending(r => r.IsNeeded)];
    }

    private string GetNote(StartAptitude aptitude) => _calculator.GetStarsForA(aptitude.Base) switch
    {
        null => "開始時に A にできません",
        var stars when stars > aptitude.Stars => $"A まで星 {stars - aptitude.Stars}",
        _ => "A になります",
    };

    private HashSet<AptitudeKind> GetNeededAptitudes()
    {
        if (Goal is null || _courses.Courses.FirstOrDefault(c => c.Id == Goal.CourseId) is not { } course)
        {
            return [];
        }

        return
        [
            course.Surface == Surface.Turf ? AptitudeKind.Turf : AptitudeKind.Dirt,
            course.Category switch
            {
                DistanceCategory.Sprint => AptitudeKind.Short,
                DistanceCategory.Mile => AptitudeKind.Mile,
                DistanceCategory.Medium => AptitudeKind.Middle,
                _ => AptitudeKind.Long,
            },
            Goal.Strategy switch
            {
                Strategy.Runaway or Strategy.FrontRunner => AptitudeKind.Runner,
                Strategy.PaceChaser => AptitudeKind.Leader,
                Strategy.LateSurger => AptitudeKind.Betweener,
                _ => AptitudeKind.Chaser,
            },
        ];
    }

    private void RefreshActivations()
    {
        var wanted = Goal?.WantedFactorIds.Select(_factors.Find).OfType<FactorDefinition>().ToHashSet() ?? [];
        var rows = (Result?.Activations ?? [])
            .Select(a => new ActivationRow(
                a.Factor,
                string.Join(" ", a.Sources.Select(s => $"{GetSlotName(s.Slot)}★{s.Stars}")),
                a.EventRate * 100,
                a.CareerRate * 100,
                a.ExpectedCount,
                wanted.Contains(a.Factor)))
            .ToArray();
        var held = rows.Where(r => r.IsWanted).Select(r => r.Factor).ToHashSet();
        Activations = [.. rows
            .Concat(wanted.Except(held).Select(f => new ActivationRow(f, "なし", 0, 0, 0, true)))
            .OrderByDescending(r => r.IsWanted)
            .ThenBy(r => r.Factor.Color)
            .ThenByDescending(r => r.CareerRate)];
        WantedSummary = wanted.Count == 0 ? "" : $"欲しい因子 {wanted.Count} 個のうち {held.Count} 個を継承元が持っています";
    }

    private void RefreshCandidates()
    {
        var id = SelectedCandidate?.Item.Uma.Id;
        Candidates = !CanPlace ? [] : [.. _session.Data.Owned
            .Where(o => _search.IsMatch(o, OwnedSearchText, true))
            .Select(CreateCandidate)
            .OrderBy(c => c.Problem.Length > 0)
            .ThenByDescending(c => c.Affinity)
            .ThenByDescending(c => c.Item.RegisteredAt)];
        SelectedCandidate = Candidates.FirstOrDefault(c => c.Item.Uma.Id == id);
    }

    private PlacementCandidate CreateCandidate(OwnedUma owned)
    {
        var item = new OwnedItemViewModel(owned, _cards, _images);

        // 相性に関わるのは祖父母まで。
        if (_root.CharacterCardId is null || SelectedSlot.Generation > 2)
        {
            return new(item, null, "");
        }

        var placed = PedigreePath.Replace(_root, SelectedSlot.Path, PedigreePath.FromOwned(owned));
        return new(
            item,
            _calculator.GetAffinity(placed).Total,
            string.Join("、", _calculator.GetProblems(placed).Except(Result?.Problems ?? []).Select(GetProblem)));
    }

    private void RefreshLists()
    {
        var blueprintId = SelectedBlueprint?.Id;
        var goalId = Goal?.Id;
        var previous = Goal;
        _updatingLists = true;
        Blueprints = [.. _session.Data.Blueprints.OrderBy(b => b.Name, StringComparer.CurrentCulture)];
        SelectedBlueprint = Blueprints.FirstOrDefault(b => b.Id == blueprintId);
        Goals = [.. _session.Data.Goals.OrderBy(g => g.Name, StringComparer.CurrentCulture)];
        Goal = Goals.FirstOrDefault(g => g.Id == goalId);
        _updatingLists = false;

        // 起動したときは、最後に保存した設計図を開く。
        if (_isFirst && _session.Data.Blueprints is [.., var last])
        {
            SelectBlueprint(last.Id);
            Load(last);
        }
        else if (Goal != previous)
        {
            Refresh();
        }

        _isFirst = false;
        RefreshCandidates();
    }

    private void SelectBlueprint(Guid? id)
    {
        _updatingLists = true;
        SelectedBlueprint = Blueprints.FirstOrDefault(b => b.Id == id);
        _updatingLists = false;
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

    private static LegacySlot? GetSlot(string path) => path switch
    {
        "1" => LegacySlot.Parent1,
        "11" => LegacySlot.Grandparent11,
        "12" => LegacySlot.Grandparent12,
        "2" => LegacySlot.Parent2,
        "21" => LegacySlot.Grandparent21,
        "22" => LegacySlot.Grandparent22,
        _ => null,
    };

    private static string GetSlotName(LegacySlot slot) => slot switch
    {
        LegacySlot.Parent1 => "親1",
        LegacySlot.Grandparent11 => "祖1-1",
        LegacySlot.Grandparent12 => "祖1-2",
        LegacySlot.Parent2 => "親2",
        LegacySlot.Grandparent21 => "祖2-1",
        _ => "祖2-2",
    };

    private static string GetProblem(PedigreeProblem problem) => problem switch
    {
        PedigreeProblem.ParentIsTrainee => "親が育成ウマ娘と同じです",
        PedigreeProblem.SameParents => "親同士が同じウマ娘です",
        PedigreeProblem.GrandparentIsParent => "祖父母が、その子の親と同じウマ娘です",
        _ => "同じ親の祖父母同士が同じウマ娘です",
    };
}
