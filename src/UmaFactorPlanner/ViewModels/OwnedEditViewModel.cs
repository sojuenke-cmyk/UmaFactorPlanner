using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Importing;

namespace UmaFactorPlanner.ViewModels;

/// <summary>登録する前の確認・修正の ViewModel。読み取り、手での登録、登録済みの修正で使う。</summary>
public sealed partial class OwnedEditViewModel : ObservableObject
{
    private static readonly string[] Roles = ["本人", "継承元 1", "継承元 2"];

    private readonly OwnedUma? _original;

    private OwnedEditViewModel(string title, OwnedUma? original, IReadOnlyList<UmaEditViewModel> umas)
    {
        Title = title;
        _original = original;
        Umas = umas;
        Note = original?.Note ?? "";
        foreach (var uma in umas)
        {
            uma.Changed += (_, _) => Notify();
        }
    }

    /// <summary>登録を求められた。</summary>
    public event EventHandler? Accepted;

    /// <summary>取りやめを求められた。</summary>
    public event EventHandler? Canceled;

    public string Title { get; }

    /// <summary>本人、継承元 1、継承元 2。</summary>
    public IReadOnlyList<UmaEditViewModel> Umas { get; }

    [ObservableProperty]
    public partial string Note { get; set; }

    /// <summary>確認を待つ因子だけを出すか。</summary>
    [ObservableProperty]
    public partial bool OnlyUnchecked { get; set; }

    public int UncheckedCount => Umas.Sum(u => u.UncheckedCount);

    /// <summary>登録できない理由や、残りの確認。</summary>
    public string Message =>
        Umas[0].SelectedCard is null ? "本人のウマ娘を選んでください"
        : Umas[0].Factors.Count == 0 ? "本人の因子がありません"
        : Umas.Any(u => u.HasEmpty) ? "名前の決まっていない因子があります"
        : UncheckedCount > 0 ? $"あと {UncheckedCount} 個の因子を確認してください"
        : "";

    /// <summary>読み取った結果から作る。</summary>
    public static OwnedEditViewModel FromReceipt(
        string title, PixelImage image, ReceiptReadResult result, CharacterChoices characters, FactorCatalog factors)
    {
        ReadUma[] umas = [result.Self, .. result.Parents];
        return new(title, null, [.. Roles.Select((role, i) => i < umas.Length
            ? new UmaEditViewModel(
                role, characters, factors, umas[i].CharacterCardId, umas[i].Factors.Select(f => new FactorEditViewModel(factors, image, f)))
            : new UmaEditViewModel(role, characters, factors, null, []))]);
    }

    /// <summary>手で登録する。</summary>
    public static OwnedEditViewModel CreateEmpty(CharacterChoices characters, FactorCatalog factors) =>
        new("手で登録", null, [.. Roles.Select(role => new UmaEditViewModel(role, characters, factors, null, []))]);

    /// <summary>登録済みのものを直す。</summary>
    public static OwnedEditViewModel FromOwned(OwnedUma owned, CharacterChoices characters, FactorCatalog factors)
    {
        (int? CardId, IReadOnlyList<Factor> Factors)[] umas =
        [
            (owned.CharacterCardId, owned.Factors),
            (owned.Parent1?.CharacterCardId, owned.Parent1?.Factors ?? []),
            (owned.Parent2?.CharacterCardId, owned.Parent2?.Factors ?? []),
        ];
        return new("修正", owned, [.. umas.Select((u, i) => new UmaEditViewModel(
            Roles[i], characters, factors, u.CardId, u.Factors.Select(f => new FactorEditViewModel(factors.Factors, f))))]);
    }

    /// <summary>所持のデータにする。登録できる状態で呼ぶ。</summary>
    public OwnedUma ToOwned(DateTimeOffset now) => new()
    {
        Id = _original?.Id ?? Guid.NewGuid(),
        CharacterCardId = Umas[0].SelectedCard?.Id ?? throw new InvalidOperationException("本人のウマ娘が決まっていません。"),
        Factors = Umas[0].ToFactors(),
        Parent1 = ToParent(Umas[1]),
        Parent2 = ToParent(Umas[2]),
        Score = _original?.Score,
        Note = Note,
        RecordId = _original?.RecordId,
        RegisteredAt = _original?.RegisteredAt ?? now,
    };

    /// <summary>確定した名前から文字の形を覚える。</summary>
    public void Learn(FactorNameMatcher matcher)
    {
        foreach (var factor in Umas.SelectMany(u => u.Factors))
        {
            factor.Learn(matcher);
        }
    }

    private static OwnedParent? ToParent(UmaEditViewModel uma) =>
        uma.SelectedCard is null && uma.Factors.Count == 0 ? null : new(uma.SelectedCard?.Id, uma.ToFactors());

    private bool CanAccept() => Message.Length == 0;

    [RelayCommand(CanExecute = nameof(CanAccept))]
    private void Accept() => Accepted?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Cancel() => Canceled?.Invoke(this, EventArgs.Empty);

    private void Notify()
    {
        OnPropertyChanged(nameof(UncheckedCount));
        OnPropertyChanged(nameof(Message));
        AcceptCommand.NotifyCanExecuteChanged();
    }
}
