using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Succession;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>枠の適性 1 つ。</summary>
public sealed record AptitudeCell(AptitudeKind Kind, string Label, string Value, bool IsRaised, bool IsHigh, string ToolTip);

/// <summary>赤因子の選択肢。</summary>
public sealed record RedChoice(AptitudeKind Kind, string Label);

/// <summary>設計図の 1 枠の ViewModel。</summary>
public sealed partial class BlueprintSlotViewModel(string path, Action<string, RedFactor?> setRed) : ObservableObject
{
    /// <summary>位置。</summary>
    public string Path { get; } = path;

    public int Generation => Path.Length;

    public bool IsRoot => Path.Length == 0;

    public static IReadOnlyList<RedChoice> RedChoices { get; } = [.. Labels.AptitudeKinds.Select(k => new RedChoice(k.Value, k.Name))];

    [ObservableProperty]
    public partial CharacterChoice? Character { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RedName), nameof(Star1), nameof(Star2), nameof(Star3))]
    public partial RedFactor? Red { get; private set; }

    /// <summary>育成を始めたときの適性。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AptitudeCell> Aptitudes { get; private set; } = [];

    /// <summary>付く見込みのある遺伝子。</summary>
    [ObservableProperty]
    public partial string Genes { get; private set; } = "";

    /// <summary>この個体を育成するときの相性。</summary>
    [ObservableProperty]
    public partial int? Affinity { get; private set; }

    [ObservableProperty]
    public partial string AffinityText { get; private set; } = "";

    [ObservableProperty]
    public partial string Problem { get; private set; } = "";

    /// <summary>赤因子の選択を開いているか。</summary>
    [ObservableProperty]
    public partial bool IsRedOpen { get; set; }

    public string RedName => Red is null ? "適性" : Labels.AptitudeKinds.First(k => k.Value == Red.Kind).Name;

    public bool Star1 => Red is { Stars: >= 1 };

    public bool Star2 => Red is { Stars: >= 2 };

    public bool Star3 => Red is { Stars: >= 3 };

    public void Update(
        CharacterChoice? character, RedFactor? red, IReadOnlyList<AptitudeCell> aptitudes, string genes, AffinityResult? affinity, string problem)
    {
        Character = character;
        Red = red;
        Aptitudes = aptitudes;
        Genes = genes;
        Affinity = affinity?.Total;
        AffinityText = affinity is null ? "" :
            $"親 1 {affinity.Parent1.Parent} + 祖 {affinity.Parent1.Grandparent1} + {affinity.Parent1.Grandparent2}\n"
            + $"親 2 {affinity.Parent2.Parent} + 祖 {affinity.Parent2.Grandparent1} + {affinity.Parent2.Grandparent2}\n"
            + $"親同士 {affinity.BetweenParents}";
        Problem = problem;
    }

    /// <summary>赤因子の種類を選ぶ。星が無ければ 3 にする。</summary>
    [RelayCommand]
    private void SetRedKind(AptitudeKind kind) => setRed(Path, new(kind, Red?.Stars ?? 3));

    /// <summary>赤因子の星を選ぶ。種類が無ければ何もしない。</summary>
    [RelayCommand]
    private void SetRedStars(string stars)
    {
        if (Red is not null)
        {
            setRed(Path, Red with { Stars = int.Parse(stars, System.Globalization.CultureInfo.InvariantCulture) });
            IsRedOpen = false;
        }
    }

    [RelayCommand]
    private void ClearRed()
    {
        setRed(Path, null);
        IsRedOpen = false;
    }
}

/// <summary>枠の間のコピー。</summary>
public sealed record SlotCopy(string From, string To);

/// <summary>因子設計図の ViewModel。適性・赤因子・相性を見ながら、4 代前までのウマ娘を決める。</summary>
public sealed partial class BlueprintViewModel : ObservableObject
{
    private readonly PlanStore _store;
    private readonly PedigreeCalculator _calculator;
    private readonly CharacterChoices _characters;
    private readonly IDialogService _dialogs;
    private readonly Stack<PedigreeNode> _undo = [];
    private readonly Stack<PedigreeNode> _redo = [];
    private PedigreeNode _root = new();
    private Guid _id = Guid.NewGuid();
    private string _pickingPath = "";
    private bool _loading;
    private bool _isFirst = true;

    public BlueprintViewModel(
        PlanStore store, PedigreeCalculator calculator, CharacterChoices characters, IDialogService dialogs)
    {
        _store = store;
        _calculator = calculator;
        _characters = characters;
        _dialogs = dialogs;
        Picker = new(characters);
        Picker.Picked += (_, choice) => Edit(_pickingPath, n => n with { CharacterCardId = choice?.Card.Id });
        Generations = [.. Enumerable.Range(0, PedigreePath.MaxGeneration + 1)
            .Select(g => (IReadOnlyList<BlueprintSlotViewModel>)[.. PedigreePath.GetGeneration(g)
                .Select(p => new BlueprintSlotViewModel(p, (path, red) => Edit(path, n => n with { Red = red })))])];
        store.Changed += (_, _) => RefreshList();
        Refresh();
    }

    /// <summary>世代ごとの枠。</summary>
    public IReadOnlyList<IReadOnlyList<BlueprintSlotViewModel>> Generations { get; }

    /// <summary>ウマ娘の選択。どの枠でも同じものを使う。</summary>
    public CharacterPickerViewModel Picker { get; }

    [ObservableProperty]
    public partial IReadOnlyList<Blueprint> Blueprints { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial Blueprint? SelectedBlueprint { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "新しい設計図";

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>枠のウマ娘を選ぶ。子がいれば、相性の高い順に並べる。</summary>
    [RelayCommand]
    private void PickCharacter(BlueprintSlotViewModel slot)
    {
        _pickingPath = slot.Path;
        Picker.Open(slot.Character?.Card.Id, GetAffinities(slot.Path));
    }

    /// <summary>枠を、その継承元ごと別の枠へコピーする。</summary>
    [RelayCommand]
    private void CopySlot(SlotCopy copy)
    {
        if (copy.From != copy.To)
        {
            SetRoot(PedigreePath.Replace(_root, copy.To, PedigreePath.Get(_root, copy.From)));
        }
    }

    /// <summary>枠とその継承元を空にする。</summary>
    [RelayCommand]
    private void ClearSlot(BlueprintSlotViewModel slot) => SetRoot(PedigreePath.Replace(_root, slot.Path, null));

    private bool CanUndo() => _undo.Count > 0;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        _redo.Push(_root);
        _root = _undo.Pop();
        Refresh();
    }

    private bool CanRedo() => _redo.Count > 0;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        _undo.Push(_root);
        _root = _redo.Pop();
        Refresh();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var blueprint = new Blueprint { Id = _id, Name = string.IsNullOrWhiteSpace(Name) ? "名前なし" : Name.Trim(), Root = _root };
        if (await UpdateAsync(d => d with { Blueprints = [.. d.Blueprints.Where(b => b.Id != _id), blueprint] }))
        {
            Select(_id);
            Message = "設計図を保存しました";
        }
    }

    /// <summary>今の内容のまま、別の設計図にする。</summary>
    [RelayCommand]
    private void Copy()
    {
        _id = Guid.NewGuid();
        Name += " のコピー";
        Select(null);
    }

    [RelayCommand]
    private void New()
    {
        Select(null);
        Load(new() { Id = Guid.NewGuid(), Name = "新しい設計図", Root = new() });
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
        if (!_loading && value is not null)
        {
            Load(value);
        }
    }

    private void Edit(string path, Func<PedigreeNode, PedigreeNode> update) => SetRoot(PedigreePath.Update(_root, path, update));

    private void SetRoot(PedigreeNode root)
    {
        _undo.Push(_root);
        _redo.Clear();
        _root = root;
        Message = "";
        Refresh();
    }

    private void Load(Blueprint blueprint)
    {
        _id = blueprint.Id;
        Name = blueprint.Name;
        _root = blueprint.Root;
        _undo.Clear();
        _redo.Clear();
        Message = "";
        Refresh();
    }

    private void Refresh()
    {
        foreach (var slot in Generations.SelectMany(g => g))
        {
            var node = PedigreePath.Get(_root, slot.Path) ?? new();
            var aptitudes = _calculator.GetAptitudes(node);
            slot.Update(
                _characters.Find(node.CharacterCardId),
                node.Red,
                [.. Labels.AptitudeKinds.Select(k => ToCell(k, aptitudes.First(a => a.Kind == k.Value)))],
                string.Join(" ", aptitudes.Where(a => a.Gene != GeneOutlook.None)
                    .Select(a => $"{Labels.AptitudeKinds.First(k => k.Value == a.Kind).Name}{(a.Gene == GeneOutlook.Certain ? "◎" : "○")}")),
                node.Parent1 is null && node.Parent2 is null ? null : _calculator.GetAffinity(node),
                string.Join("、", _calculator.GetProblems(node).Select(p => p switch
                {
                    PedigreeProblem.ParentIsChild => "親が同じウマ娘です",
                    _ => "親同士が同じウマ娘です",
                })));
        }

        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private static AptitudeCell ToCell(Choice<AptitudeKind> kind, NodeAptitude aptitude) => new(
        kind.Value,
        kind.Name,
        aptitude.Result?.ToString() ?? "-",
        aptitude.IsRaised,
        aptitude.Result <= Core.Racing.Aptitude.A,
        $"{kind.Name} {aptitude.Base?.ToString() ?? "-"}→{aptitude.Result?.ToString() ?? "-"}(赤因子の星 {aptitude.Stars})");

    /// <summary>その枠に置いたときの相性。子が決まっていなければ null。</summary>
    private Dictionary<int, CharacterAffinity>? GetAffinities(string path)
    {
        if (path.Length == 0 || PedigreePath.Get(_root, path[..^1]) is not { CharacterCardId: { } childId })
        {
            return null;
        }

        // 祖父母は、その孫から見た合計で比べる。
        var top = path.Length >= 2 && PedigreePath.Get(_root, path[..^2])?.CharacterCardId is not null ? path[..^2] : path[..^1];
        return _characters.All.ToDictionary(c => c.Card.Id, c =>
        {
            var placed = PedigreePath.Update(_root, path, n => n with { CharacterCardId = c.Card.Id });
            return new CharacterAffinity(
                _calculator.GetPair(childId, c.Card.Id),
                _calculator.GetAffinity(PedigreePath.Get(placed, top)!)?.Total ?? 0);
        });
    }

    private void RefreshList()
    {
        var id = SelectedBlueprint?.Id;
        _loading = true;
        Blueprints = [.. _store.Data.Blueprints.OrderBy(b => b.Name, StringComparer.CurrentCulture)];
        SelectedBlueprint = Blueprints.FirstOrDefault(b => b.Id == id);
        _loading = false;

        // 起動したときは、最後に保存した設計図を開く。
        if (_isFirst && _store.Data.Blueprints is [.., var last])
        {
            Select(last.Id);
            Load(last);
        }

        _isFirst = false;
    }

    private void Select(Guid? id)
    {
        _loading = true;
        SelectedBlueprint = Blueprints.FirstOrDefault(b => b.Id == id);
        _loading = false;
    }

    private async Task<bool> UpdateAsync(Func<PlanData, PlanData> update)
    {
        try
        {
            await _store.UpdateAsync(update);
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存できませんでした: {e.Message}";
            return false;
        }
    }
}
