using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Importing;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Services;

namespace UmaFactorPlanner.ViewModels;

/// <summary>所持の一覧と、画像からの登録の ViewModel。</summary>
public sealed partial class OwnedViewModel : ObservableObject
{
    private readonly UserDataSession _session;
    private readonly CardCatalog _cards;
    private readonly CharacterChoices _characters;
    private readonly FactorCatalog _factors;
    private readonly CardImageStore _images;
    private readonly IImageLoader _loader;
    private readonly ReceiptReader _reader;
    private readonly FactorNameMatcher _matcher;
    private readonly IDialogService _dialogs;
    private readonly TimeProvider _time;
    private readonly OwnedSearch _search;

    public OwnedViewModel(
        UserDataSession session, CardCatalog cards, CharacterChoices characters, FactorCatalog factors, CardImageStore images, IImageLoader loader,
        ReceiptReader reader, FactorNameMatcher matcher, IDialogService dialogs, TimeProvider time)
    {
        _session = session;
        _cards = cards;
        _characters = characters;
        _factors = factors;
        _images = images;
        _loader = loader;
        _reader = reader;
        _matcher = matcher;
        _dialogs = dialogs;
        _time = time;
        _search = new(cards);
        session.Changed += (_, _) => Refresh();
    }

    /// <summary>検索に合う所持。新しい順。</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OwnedItemViewModel> Items { get; private set; } = [];

    /// <summary>検索しないときの件数。</summary>
    [ObservableProperty]
    public partial int TotalCount { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Detail))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(DeleteCommand))]
    public partial OwnedItemViewModel? Selected { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = "";

    [ObservableProperty]
    public partial bool IncludeParents { get; set; } = true;

    /// <summary>登録を待っているもの。先頭から確認する。</summary>
    public ObservableCollection<OwnedEditViewModel> Pending { get; } = [];

    /// <summary>右側に出すもの。確認を待つものがあればそれ、無ければ選んだ所持。</summary>
    public object? Detail => Pending.Count > 0 ? Pending[0] : Selected;

    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    /// <summary>保存データを読み込む。</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            await _session.LoadAsync();
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存データを読み込めませんでした。変更は保存できません: {e.Message}";
        }
    }

    [RelayCommand]
    private Task PickAsync() => ImportAsync(_dialogs.PickImages());

    /// <summary>画像を順に読み取り、確認待ちに加える。</summary>
    [RelayCommand]
    private async Task ImportAsync(IReadOnlyList<string> paths)
    {
        var failed = new List<string>();
        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            var name = Path.GetFileName(path);
            Message = $"読み取っています({i + 1} / {paths.Count}): {name}";
            try
            {
                var (image, result) = await Task.Run(() =>
                {
                    var loaded = _loader.Load(path);
                    return (loaded, _reader.Read(loaded));
                });
                AddPending(OwnedEditViewModel.FromReceipt(name, image, result, _characters, _factors));
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                failed.Add($"{name}({e.Message})");
            }
        }

        Message = failed.Count > 0 ? $"読み取れませんでした: {string.Join("、", failed)}" : "";
    }

    [RelayCommand]
    private void AddManually() => AddPending(OwnedEditViewModel.CreateEmpty(_characters, _factors));

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Edit() => AddPending(OwnedEditViewModel.FromOwned(Selected!.Uma, _characters, _factors), first: true);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var item = Selected!;
        if (_dialogs.Confirm($"{item.Name} を所持から削除します。元に戻せません。"))
        {
            await SaveAsync(d => d with { Owned = [.. d.Owned.Where(o => o.Id != item.Uma.Id)] });
        }
    }

    partial void OnSearchTextChanged(string value) => Refresh();

    partial void OnIncludeParentsChanged(bool value) => Refresh();

    private void AddPending(OwnedEditViewModel edit, bool first = false)
    {
        edit.Accepted += async (_, _) => await RegisterAsync(edit);
        edit.Canceled += (_, _) => RemovePending(edit);
        Enqueue(edit, first);
    }

    private void Enqueue(OwnedEditViewModel edit, bool first)
    {
        Pending.Insert(first ? 0 : Pending.Count, edit);
        OnPropertyChanged(nameof(Detail));
    }

    private void RemovePending(OwnedEditViewModel edit)
    {
        Pending.Remove(edit);
        OnPropertyChanged(nameof(Detail));
    }

    private async Task RegisterAsync(OwnedEditViewModel edit)
    {
        // 保存を待つ間に、もう一度押されても登録しない。
        if (!Pending.Contains(edit))
        {
            return;
        }

        var uma = edit.ToOwned(_time.GetLocalNow());
        if (_session.Data.Owned.Any(o => o.Id != uma.Id && IsSame(o, uma))
            && !_dialogs.Confirm("同じ因子のウマ娘がすでに登録されています。登録しますか?"))
        {
            return;
        }

        RemovePending(edit);
        if (!await SaveAsync(d => d with { Owned = [.. d.Owned.Where(o => o.Id != uma.Id), uma] }))
        {
            Enqueue(edit, first: true);
            return;
        }

        Selected = Items.FirstOrDefault(i => i.Uma.Id == uma.Id) ?? Selected;
        try
        {
            await Task.Run(() => edit.Learn(_matcher));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"文字の形を保存できませんでした: {e.Message}";
        }
    }

    private async Task<bool> SaveAsync(Func<UserData, UserData> update)
    {
        try
        {
            await _session.UpdateAsync(update);
            Message = "";
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Message = $"保存できませんでした: {e.Message}";
            return false;
        }
    }

    private static bool IsSame(OwnedUma a, OwnedUma b) =>
        a.CharacterCardId == b.CharacterCardId
        && a.Factors.ToHashSet().SetEquals(b.Factors)
        && IsSameParent(a.Parent1, b.Parent1)
        && IsSameParent(a.Parent2, b.Parent2);

    private static bool IsSameParent(OwnedParent? a, OwnedParent? b) =>
        a?.CharacterCardId == b?.CharacterCardId && (a?.Factors ?? []).ToHashSet().SetEquals(b?.Factors ?? []);

    private void Refresh()
    {
        var id = Selected?.Uma.Id;
        TotalCount = _session.Data.Owned.Count;
        Items = [.. _session.Data.Owned
            .Where(o => _search.IsMatch(o, SearchText, IncludeParents))
            .OrderByDescending(o => o.RegisteredAt)
            .Select(o => new OwnedItemViewModel(o, _cards, _images))];
        Selected = Items.FirstOrDefault(i => i.Uma.Id == id);
    }
}
