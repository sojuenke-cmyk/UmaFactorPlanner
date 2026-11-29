using System.IO;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Core.Succession;
using UmaFactorPlanner.Services;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests.ViewModels;

public sealed class BlueprintViewModelTests : IDisposable
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly CourseCatalog Courses = CourseCatalog.LoadDefault();
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();
    private static readonly InheritanceCalculator Calculator =
        new(Cards, AffinityCalculator.LoadDefault(), InheritanceParameters.LoadDefault());

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaFactorPlannerTests", Guid.NewGuid().ToString("N"));

    private readonly UserDataSession _session;
    private readonly BlueprintViewModel _viewModel;

    public BlueprintViewModelTests()
    {
        _session = CreateSession();
        _viewModel = Create(_session);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private UserDataSession CreateSession() => new(new(Path.Combine(_folder, "user-data.json"), Factors));

    private BlueprintViewModel Create(UserDataSession session) => new(
        session, Cards, new(Cards, new(_folder, Cards, ImageSources.LoadDefault())), Factors, Courses, new(_folder, Cards, ImageSources.LoadDefault()), Calculator, new YesDialogs());

    private static Factor Factor(string name, int stars) => new(Factors.FindByName(name)!, stars);

    private static OwnedUma Owned(int cardId, Factor[] factors, OwnedParent? parent1 = null, OwnedParent? parent2 = null) => new()
    {
        Id = Guid.NewGuid(),
        CharacterCardId = cardId,
        Factors = factors,
        Parent1 = parent1,
        Parent2 = parent2,
        RegisteredAt = DateTimeOffset.UnixEpoch,
    };

    private PedigreeSlotViewModel Slot(string path) =>
        _viewModel.Generations.SelectMany(g => g).First(s => s.Path == path);

    private void SetTrainee(int cardId)
    {
        _viewModel.SelectCommand.Execute(Slot(""));
        _viewModel.SlotEdit!.SelectedCard = Cards.GetCharacter(cardId);
    }

    private async Task AddAsync(IReadOnlyList<OwnedUma> owned, params RaceGoal[] goals)
    {
        await _session.LoadAsync();
        await _session.UpdateAsync(d => d with { Owned = owned, Goals = goals });
    }

    [Fact]
    public void 枠は世代ごとに並ぶ()
    {
        Assert.Equal([1, 2, 4, 8, 16], _viewModel.Generations.Select(g => g.Count));
        Assert.Null(_viewModel.Result);
        Assert.False(_viewModel.CanPlace);
    }

    [Fact]
    public async Task 所持を置くと継承元も入り相性が出る()
    {
        // スペシャルウィーク。ナリタブライアン(テイエムオペラオー、ウオッカ)とナイスネイチャ(ゴールドシップ、メジロマックイーン)。
        await AddAsync(
        [
            Owned(101601, [Factor("中距離", 3)], new(101501, [Factor("中距離", 3)]), new(100801, [])),
            Owned(106001, [], new(100701, []), new(101301, [])),
        ]);
        SetTrainee(100101);

        _viewModel.SelectCommand.Execute(Slot("1"));
        Assert.Equal(2, _viewModel.Candidates.Count);
        _viewModel.SelectedCandidate = _viewModel.Candidates.First(c => c.Item.Uma.CharacterCardId == 101601);
        var expected = _viewModel.SelectedCandidate.Affinity;
        _viewModel.PlaceCommand.Execute(null);

        Assert.Equal(expected, _viewModel.Result?.Affinity.Total);
        Assert.Equal((true, "テイエムオペラオー"), (Slot("1").IsOwned, Slot("11").Name));

        _viewModel.SelectCommand.Execute(Slot("2"));

        // 同じウマ娘は、問題を出して後ろに並べる。
        Assert.Contains("親同士", _viewModel.Candidates[^1].Problem);
        _viewModel.SelectedCandidate = _viewModel.Candidates[0];
        _viewModel.PlaceCommand.Execute(null);

        Assert.Equal((212, "◎", ""), (_viewModel.Result?.Affinity.Total, _viewModel.AffinityMark, _viewModel.Problems));
        Assert.Equal((121, 26, 124), (Slot("1").Affinity, Slot("11").Affinity, Slot("2").Affinity));
        Assert.Contains("中距離○6", Slot("").Genes);
        Assert.Equal("親1★3 祖1-1★3", Assert.Single(_viewModel.Activations).Holders);
    }

    [Fact]
    public async Task 最も遠い世代に置くと継承元は入らない()
    {
        await AddAsync([Owned(101601, [Factor("芝", 1)], new(101501, []))]);
        _viewModel.SelectCommand.Execute(Slot("1111"));

        _viewModel.SelectedCandidate = _viewModel.Candidates[0];
        Assert.Null(_viewModel.SelectedCandidate.Affinity);
        _viewModel.PlaceCommand.Execute(null);

        Assert.Equal("ナリタブライアン", Slot("1111").Name);
        Assert.Equal("(ウマ娘未定)", Slot("111").Name);
    }

    [Fact]
    public async Task 手で変えると所持とは別になる()
    {
        await AddAsync([Owned(101601, [Factor("芝", 1)], new(101501, []))]);
        _viewModel.SelectCommand.Execute(Slot("1"));
        _viewModel.SelectedCandidate = _viewModel.Candidates[0];
        _viewModel.PlaceCommand.Execute(null);

        _viewModel.SlotEdit!.Factors[0].Stars = 3;

        Assert.Equal((false, 3), (Slot("1").IsOwned, Slot("1").MainFactors[0].Stars));
        Assert.Equal("テイエムオペラオー", Slot("11").Name);
        Assert.Equal(1, _session.Data.Owned[0].Factors[0].Stars);

        _viewModel.ClearCommand.Execute(null);
        Assert.Null(Slot("1").Node);
        Assert.Null(Slot("11").Node);
        Assert.Empty(_viewModel.SlotEdit!.Factors);
    }

    [Fact]
    public async Task 目標から要る適性と欲しい因子を出す()
    {
        var wanted = new[] { "右回り○", "左回り○" }.Select(n => Factors.FindByName(n)!.Id).ToArray();
        await AddAsync(
            [Owned(101601, [Factor("マイル", 3), Factor("右回り○", 2)])],
            new RaceGoal
            {
                Id = Guid.NewGuid(),
                Name = "ダート",
                CourseId = Courses.Get("大井", Surface.Dirt, 1200).Id,
                Strategy = Strategy.FrontRunner,
                CharacterCardId = 100101,
                WantedFactorIds = wanted,
            });

        _viewModel.Goal = _viewModel.Goals[0];

        // 目標のウマ娘(スペシャルウィーク。ダート G、短距離 F、逃げ G)を入れる。
        Assert.Equal("スペシャルウィーク", Slot("").Name);
        Assert.Equal(["ダート", "逃げ", "短距離"], _viewModel.Aptitudes.Where(a => a.IsNeeded).Select(a => a.Name));
        Assert.Equal("開始時に A にできません", _viewModel.Aptitudes[0].Note);

        _viewModel.SelectCommand.Execute(Slot("1"));
        _viewModel.SelectedCandidate = _viewModel.Candidates[0];
        _viewModel.PlaceCommand.Execute(null);

        Assert.Equal(["右回り○", "左回り○", "マイル"], _viewModel.Activations.Select(a => a.Factor.Name));
        Assert.Equal((0.0, "なし"), (_viewModel.Activations[1].CareerRate, _viewModel.Activations[1].Holders));
        Assert.Contains("2 個のうち 1 個", _viewModel.WantedSummary);
    }

    [Theory]
    [InlineData(Aptitude.S, 0)]
    [InlineData(Aptitude.A, 0)]
    [InlineData(Aptitude.B, 1)]
    [InlineData(Aptitude.C, 4)]
    [InlineData(Aptitude.E, 10)]
    [InlineData(Aptitude.F, null)]
    [InlineData(Aptitude.G, null)]
    public void Aにするのに要る星(Aptitude initial, int? expected)
    {
        Assert.Equal(expected, Calculator.GetStarsForA(initial));
    }

    [Fact]
    public async Task 保存して開き直す()
    {
        await AddAsync([Owned(101601, [Factor("芝", 1)], new(101501, []))]);
        SetTrainee(100101);
        _viewModel.SelectCommand.Execute(Slot("2"));
        _viewModel.SelectedCandidate = _viewModel.Candidates[0];
        _viewModel.PlaceCommand.Execute(null);
        _viewModel.Name = "本育成";
        await _viewModel.SaveCommand.ExecuteAsync(null);
        await _viewModel.SaveCommand.ExecuteAsync(null);
        Assert.Single(_session.Data.Blueprints);

        var session = CreateSession();
        var reopened = Create(session);
        await session.LoadAsync();

        Assert.Equal(("本育成", "本育成"), (reopened.Name, reopened.SelectedBlueprint?.Name));
        Assert.Equal(_viewModel.Result?.Affinity, reopened.Result?.Affinity);
        Assert.True(reopened.Generations[1][1].IsOwned);

        _viewModel.NewCommand.Execute(null);
        Assert.Null(_viewModel.Result);
        Assert.All(_viewModel.Generations.SelectMany(g => g), s => Assert.Null(s.Node));
        _viewModel.SelectedBlueprint = _viewModel.Blueprints[0];
        Assert.NotNull(_viewModel.Result);

        await _viewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(_session.Data.Blueprints);
        Assert.Null(_viewModel.Result);
    }

    [Fact]
    public async Task 読み込む前は保存できない()
    {
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Contains("保存できませんでした", _viewModel.Message);
    }

    private sealed class YesDialogs : IDialogService
    {
        public IReadOnlyList<string> PickImages() => [];

        public bool Confirm(string message) => true;
    }
}
