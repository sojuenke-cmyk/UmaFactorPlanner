using System.IO;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Importing;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Services;
using UmaFactorPlanner.Tests.Importing;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests.ViewModels;

public sealed class OwnedViewModelTests : IDisposable
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();

    private static readonly CharacterChoices Characters = new(Cards, new("", Cards, ImageSources.LoadDefault()));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaFactorPlannerTests", Guid.NewGuid().ToString("N"));

    private readonly Dialogs _dialogs = new();
    private readonly Loader _loader = new();
    private readonly UserDataSession _session;
    private readonly OwnedViewModel _viewModel;

    public OwnedViewModelTests()
    {
        var matcher = new FactorNameMatcher(Factors, SharedRenderer.Instance, new(Path.Combine(_folder, "glyphs")));
        _session = new(new(DataPath, Factors));
        _viewModel = new(
            _session, Cards, Characters, Factors, new(_folder, Cards, ImageSources.LoadDefault()), _loader,
            new(matcher, Cards), matcher, _dialogs, TimeProvider.System);
    }

    private string DataPath => Path.Combine(_folder, "user-data.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private static Factor Factor(string name, int stars) => new(Factors.FindByName(name)!, stars);

    private static OwnedUma Owned(int cardId, Factor[] factors, Factor[]? parent = null, string note = "") => new()
    {
        Id = Guid.NewGuid(),
        CharacterCardId = cardId,
        Factors = factors,
        Parent1 = parent is null ? null : new(null, parent),
        Note = note,
        RegisteredAt = DateTimeOffset.UnixEpoch,
    };

    private async Task AddAsync(params OwnedUma[] umas)
    {
        await _viewModel.LoadCommand.ExecuteAsync(null);
        await _session.UpdateAsync(d => d with { Owned = umas });
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }

    [Theory]
    [InlineData("", true, 2)]
    [InlineData("マルゼン", true, 1)]
    [InlineData("スターライト", true, 1)]
    [InlineData("ダート", true, 2)]
    [InlineData("ダート", false, 1)]
    [InlineData("ダート5", true, 1)]
    [InlineData("ダート6", true, 0)]
    [InlineData("ダート3", false, 1)]
    [InlineData("ダート マルゼン", true, 1)]
    [InlineData("ダート　芝", false, 0)]
    [InlineData("S2000", true, 1)]
    [InlineData("予備", true, 1)]
    public async Task 検索(string query, bool includeParents, int expected)
    {
        await AddAsync(
            Owned(100402, [Factor("根性", 2), Factor("ダート", 3)], [Factor("ダート", 2)], "予備"),
            Owned(100601, [Factor("スピード", 1), Factor("芝", 1), Factor("S2000", 1)], [Factor("ダート", 2)]));

        _viewModel.IncludeParents = includeParents;
        _viewModel.SearchText = query;

        Assert.Equal((expected, 2), (_viewModel.Items.Count, _viewModel.TotalCount));
    }

    [Fact]
    public async Task 画像から登録する()
    {
        _loader.Image = ReceiptImage.Create(
        [
            [Factor("根性", 2), Factor("ダート", 1), Factor("グッときて♪Chu", 2), Factor("有馬記念", 3)],
            [Factor("スピード", 3), Factor("芝", 3), Factor("勝利の鼓動", 1)],
        ]);
        _dialogs.Images = ["a.png"];
        await _viewModel.LoadCommand.ExecuteAsync(null);

        await _viewModel.PickCommand.ExecuteAsync(null);

        var edit = Assert.Single(_viewModel.Pending);
        Assert.Same(edit, _viewModel.Detail);
        Assert.Equal((100402, 100601), (edit.Umas[0].SelectedCard?.Id, edit.Umas[1].SelectedCard?.Id));
        foreach (var factor in edit.Umas.SelectMany(u => u.Factors))
        {
            factor.ConfirmCommand.Execute(null);
        }

        edit.Note = "読み取り";
        edit.AcceptCommand.Execute(null);
        await WaitAsync(() => _viewModel.Items.Count == 1 && Directory.Exists(Path.Combine(_folder, "glyphs")));

        Assert.Empty(_viewModel.Pending);
        Assert.Equal("読み取り", _viewModel.Selected?.Uma.Note);
        var saved = Assert.Single((await new UserDataStore(DataPath, Factors).LoadAsync()).Owned);
        Assert.Equal((100402, 4, 3), (saved.CharacterCardId, saved.Factors.Count, saved.Parent1?.Factors.Count));
        Assert.Null(saved.Parent2);
    }

    [Fact]
    public async Task 読み取れない画像は知らせて続ける()
    {
        await _viewModel.ImportCommand.ExecuteAsync(["a.png", "b.png"]);

        Assert.Empty(_viewModel.Pending);
        Assert.Contains("a.png", _viewModel.Message);
        Assert.Contains("b.png", _viewModel.Message);
    }

    [Fact]
    public async Task 手で登録する()
    {
        await _viewModel.LoadCommand.ExecuteAsync(null);
        _viewModel.AddManuallyCommand.Execute(null);
        var edit = _viewModel.Pending[0];
        Assert.False(edit.AcceptCommand.CanExecute(null));

        var self = edit.Umas[0];
        self.AddFactorCommand.Execute(null);
        Assert.False(edit.AcceptCommand.CanExecute(null));

        // 緑因子を選ぶと、ウマ娘も決まる。
        self.Factors[0].SelectedFactor = Factors.GetGreen(100101);
        Assert.Equal(100101, self.SelectedCard?.Id);
        Assert.Contains("青因子が 0 個", self.Warning);
        Assert.True(edit.AcceptCommand.CanExecute(null));

        edit.AcceptCommand.Execute(null);
        await WaitAsync(() => _viewModel.Items.Count == 1);
    }

    [Fact]
    public async Task 修正すると同じものが変わる()
    {
        var uma = Owned(100402, [Factor("根性", 2), Factor("ダート", 3)], [Factor("芝", 2)]);
        await AddAsync(uma);
        _viewModel.Selected = _viewModel.Items[0];

        _viewModel.EditCommand.Execute(null);
        var edit = _viewModel.Pending[0];
        edit.Umas[0].Factors[0].Stars = 3;
        edit.Umas[0].RemoveFactorCommand.Execute(edit.Umas[0].Factors[1]);
        edit.AcceptCommand.Execute(null);
        await WaitAsync(() => _viewModel.Pending.Count == 0 && _session.Data.Owned[0].Factors.Count == 1);

        var saved = Assert.Single(_session.Data.Owned);
        Assert.Equal((uma.Id, uma.RegisteredAt), (saved.Id, saved.RegisteredAt));
        Assert.Equal([Factor("根性", 3)], saved.Factors);
        Assert.Equal([Factor("芝", 2)], saved.Parent1?.Factors);
    }

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public async Task 同じものは確かめてから登録する(bool confirm, int expected)
    {
        await AddAsync(Owned(100101, [Factor("根性", 2)]));
        _viewModel.AddManuallyCommand.Execute(null);
        var self = _viewModel.Pending[0].Umas[0];
        self.SelectedCard = Cards.GetCharacter(100101);
        self.AddFactorCommand.Execute(null);
        self.Factors[0].SelectedFactor = Factors.FindByName("根性");
        self.Factors[0].Stars = 2;
        _dialogs.Answer = confirm;

        _viewModel.Pending[0].AcceptCommand.Execute(null);
        await WaitAsync(() => _viewModel.TotalCount == expected);

        Assert.Equal(1, _dialogs.Asked);
        Assert.Equal(confirm ? 0 : 1, _viewModel.Pending.Count);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task 削除は確かめてから行う(bool confirm, int expected)
    {
        await AddAsync(Owned(100101, [Factor("根性", 2)]));
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));
        _viewModel.Selected = _viewModel.Items[0];
        _dialogs.Answer = confirm;

        await _viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(expected, _viewModel.TotalCount);
    }

    [Fact]
    public async Task やめると確認待ちから外れる()
    {
        await AddAsync(Owned(100101, [Factor("根性", 2)]));
        _viewModel.Selected = _viewModel.Items[0];
        _viewModel.EditCommand.Execute(null);

        _viewModel.Pending[0].CancelCommand.Execute(null);

        Assert.Same(_viewModel.Selected, _viewModel.Detail);
    }

    [Fact]
    public async Task 壊れた保存データは上書きしない()
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(DataPath, "{");
        await _viewModel.LoadCommand.ExecuteAsync(null);
        Assert.Contains("読み込めませんでした", _viewModel.Message);

        _viewModel.AddManuallyCommand.Execute(null);
        var edit = _viewModel.Pending[0];
        edit.Umas[0].AddFactorCommand.Execute(null);
        edit.Umas[0].Factors[0].SelectedFactor = Factors.GetGreen(100101);
        edit.AcceptCommand.Execute(null);
        await WaitAsync(() => _viewModel.Message.Contains("保存できませんでした"));

        Assert.Same(edit, Assert.Single(_viewModel.Pending));
        Assert.Equal("{", await File.ReadAllTextAsync(DataPath));
    }

    [Fact]
    public void おかしな因子を知らせる()
    {
        var uma = new UmaEditViewModel("本人", Characters, Factors, 100101,
        [
            new(Factors.Factors, Factor("根性", 1)), new(Factors.Factors, Factor("スピード", 1)),
            new(Factors.Factors, Factor("芝", 1)), new(Factors.Factors, Factor("有馬記念", 1)), new(Factors.Factors, Factor("有馬記念", 2)),
            new(Factors.Factors, new(Factors.GetGreen(100601), 1)),
        ]);

        Assert.Equal("青因子が 2 個あります、同じ因子があります、緑因子とウマ娘が合いません", uma.Warning);
    }

    private sealed class Dialogs : IDialogService
    {
        public IReadOnlyList<string> Images { get; set; } = [];

        public bool Answer { get; set; }

        public int Asked { get; private set; }

        public IReadOnlyList<string> PickImages() => Images;

        public bool Confirm(string message)
        {
            Asked++;
            return Answer;
        }
    }

    private sealed class Loader : IImageLoader
    {
        public PixelImage? Image { get; set; }

        public PixelImage Load(string path) => Image ?? throw new InvalidDataException("画像がありません。");
    }
}
