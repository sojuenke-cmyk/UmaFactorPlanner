using CommunityToolkit.Mvvm.ComponentModel;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.ViewModels;

/// <summary>因子設計図の 1 枠の ViewModel。</summary>
public sealed partial class PedigreeSlotViewModel(string path) : ObservableObject
{
    /// <summary>位置。</summary>
    public string Path { get; } = path;

    public int Generation => Path.Length;

    /// <summary>続柄。</summary>
    public string Role { get; } = path.Length switch
    {
        0 => "育成ウマ娘",
        1 => $"親 {path}",
        2 => $"祖父母 {path[0]}-{path[1]}",
        3 => $"曾祖父母 {string.Join('-', path.ToCharArray())}",
        _ => $"高祖父母 {string.Join('-', path.ToCharArray())}",
    };

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial PedigreeNode? Node { get; private set; }

    [ObservableProperty]
    public partial string Name { get; private set; } = "";

    [ObservableProperty]
    public partial string? ImagePath { get; private set; }

    /// <summary>青・赤の因子と、遠い世代では白の数。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Factor> MainFactors { get; private set; } = [];

    /// <summary>この個体を育成したときの遺伝子の見込み。</summary>
    [ObservableProperty]
    public partial string Genes { get; private set; } = "";

    /// <summary>この枠の個別の相性。親と祖父母だけ。</summary>
    [ObservableProperty]
    public partial int? Affinity { get; private set; }

    /// <summary>所持から置いたものか。</summary>
    [ObservableProperty]
    public partial bool IsOwned { get; private set; }

    public void Update(PedigreeNode? node, string name, string? imagePath, string genes, int? affinity)
    {
        Node = node;
        Name = name;
        ImagePath = imagePath;
        MainFactors = [.. node?.Factors.Where(f => f.Definition.Color is FactorColor.Blue or FactorColor.Red) ?? []];
        Genes = genes;
        Affinity = affinity;
        IsOwned = node?.OwnedId is not null;
    }
}
