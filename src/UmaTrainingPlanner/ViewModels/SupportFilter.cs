using CommunityToolkit.Mvvm.ComponentModel;
using UmaTrainingPlanner.Core.Cards;

namespace UmaTrainingPlanner.ViewModels;

/// <summary>絞り込みのボタン。</summary>
public sealed partial class FilterOption<T>(T value, string name, Action changed) : ObservableObject
{
    public T Value { get; } = value;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) => changed();
}

/// <summary>サポートカードの絞り込み。種類とレアリティを複数選べる。何も選ばなければ絞り込まない。</summary>
public sealed class SupportFilter
{
    public SupportFilter()
    {
        Types = [.. Enum.GetValues<SupportType>().Select(t => new FilterOption<SupportType>(t, Labels.GetShort(t), Notify))];
        Rarities = [.. Enum.GetValues<SupportRarity>().Reverse().Select(r => new FilterOption<SupportRarity>(r, r.ToString(), Notify))];
    }

    /// <summary>絞り込みが変わった。</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<FilterOption<SupportType>> Types { get; }

    public IReadOnlyList<FilterOption<SupportRarity>> Rarities { get; }

    public bool Matches(SupportCard card) => Matches(Types, card.Type) && Matches(Rarities, card.Rarity);

    private static bool Matches<T>(IReadOnlyList<FilterOption<T>> options, T value) =>
        !options.Any(o => o.IsOn) || options.Any(o => o.IsOn && EqualityComparer<T>.Default.Equals(o.Value, value));

    private void Notify() => Changed?.Invoke(this, EventArgs.Empty);
}
