using System.IO;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Images;
using UmaFactorPlanner.Core.Racing;
using UmaFactorPlanner.Core.Skills;
using UmaFactorPlanner.Core.Storage;
using UmaFactorPlanner.Services;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Tests.ViewModels;

public sealed class SkillEvaluationViewModelTests : IDisposable
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly CourseCatalog Courses = CourseCatalog.LoadDefault();
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly SkillSourceCatalog Sources = new(Skills, Factors, Cards, TrainingEventCatalog.LoadDefault());

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaFactorPlannerTests", Guid.NewGuid().ToString("N"));

    private readonly UserDataSession _session;
    private readonly SkillEvaluationViewModel _viewModel;

    public SkillEvaluationViewModelTests()
    {
        _session = new(new(Path.Combine(_folder, "user-data.json"), Factors));
        _viewModel = Create(_session);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private static SkillEvaluationViewModel Create(UserDataSession session) =>
        new(session, Courses, Skills, Factors, Cards, new(Cards, new("", Cards, ImageSources.LoadDefault())), Sources, new YesDialogs());

    [Fact]
    public async Task コースで効くスキルをバ身順に並べる()
    {
        var edit = _viewModel.Edit;
        edit.Course = Courses.Get("東京", Surface.Turf, 2400);
        edit.Character.Select(100101);

        await _viewModel.EvaluateCommand.ExecuteAsync(null);

        var rows = _viewModel.Rows;
        Assert.Equal("東京芝2400m 先行", _viewModel.EvaluatedFor);
        Assert.NotEmpty(rows);
        Assert.Equal(rows.OrderByDescending(r => r.Average).Select(r => r.Skill.Id), rows.Select(r => r.Skill.Id));
        Assert.All(rows, r => Assert.NotEmpty(r.Sources));

        // 別の脚質や距離のスキルは出ない。固有と進化は、走るウマ娘のものだけ。
        Assert.DoesNotContain(rows, r => r.Name is "逃げ直線○" or "短距離直線○");
        Assert.Contains(rows, r => r.Name == "先行直線○");
        var own = rows.Where(r => r.Skill.Form is SkillForm.Unique or SkillForm.Evolved).ToArray();
        Assert.Contains(own, r => r.Skill.Id == 100011);
        Assert.All(own, r => Assert.Contains(r.Sources, s => s.CardId == 100101));

        // 絞り込み。
        _viewModel.OnlyFactor = true;
        Assert.All(_viewModel.Rows, r => Assert.NotNull(r.Factor));
        _viewModel.ShowCommon = false;
        Assert.All(_viewModel.Rows, r => Assert.Equal(SkillForm.InheritedUnique, r.Skill.Form));
        _viewModel.OnlyCertain = true;
        Assert.All(_viewModel.Rows, r => Assert.Empty(r.Assumptions));
        (_viewModel.OnlyFactor, _viewModel.ShowCommon, _viewModel.OnlyCertain) = (false, true, false);
        _viewModel.SearchText = "先行直線";
        Assert.All(_viewModel.Rows, r => Assert.Contains("先行直線", r.Name));
        _viewModel.SearchText = "";
        Assert.Equal(rows.Count, _viewModel.Rows.Count);

        // 欲しい因子。
        var row = rows.First(r => r.Name == "先行直線○");
        row.IsWanted = true;
        Assert.Equal(["先行直線○"], _viewModel.Wanted.Select(f => f.Name));
        _viewModel.UnwantCommand.Execute(row.Factor);
        Assert.False(row.IsWanted);
        Assert.Empty(_viewModel.Wanted);
    }

    [Fact]
    public async Task 目標を保存して開き直す()
    {
        await _session.LoadAsync();
        _viewModel.Edit.Name = "チャンミ";
        _viewModel.Edit.Course = Courses.Get("中山", Surface.Turf, 2500);
        _viewModel.Edit.Season = 4;
        _viewModel.Edit.Strategy = Strategy.EndCloser;
        _viewModel.Edit.Speed = 1800;
        await _viewModel.SaveCommand.ExecuteAsync(null);
        Assert.Equal("チャンミ", _viewModel.SelectedGoal?.Name);

        // 同じ目標は上書きする。
        _viewModel.Edit.Power = 1500;
        await _viewModel.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(_session.Data.Goals);

        var session = new UserDataSession(new(Path.Combine(_folder, "user-data.json"), Factors));
        var reopened = Create(session);
        await session.LoadAsync();

        Assert.Equal(saved.Id, reopened.SelectedGoal?.Id);
        Assert.Equal(
            ("チャンミ", "中山芝2500m(内)", 4, Strategy.EndCloser, 1800, 1500),
            (reopened.Edit.Name, reopened.Edit.Course.Name, reopened.Edit.Season, reopened.Edit.Strategy, reopened.Edit.Speed, reopened.Edit.Power));
    }

    [Fact]
    public async Task 目標ごとに欲しい因子を持つ()
    {
        await _session.LoadAsync();
        var wanted = Factors.FindByName("右回り○")!;
        await _session.UpdateAsync(d => d with
        {
            Goals =
            [
                new() { Id = Guid.NewGuid(), Name = "A", CourseId = Courses.Courses[0].Id, WantedFactorIds = [wanted.Id, -1] },
                new() { Id = Guid.NewGuid(), Name = "B", CourseId = Courses.Courses[1].Id },
            ],
        });

        _viewModel.SelectedGoal = _viewModel.Goals[0];
        Assert.Equal([wanted], _viewModel.Wanted);

        _viewModel.SelectedGoal = _viewModel.Goals[1];
        Assert.Empty(_viewModel.Wanted);

        _viewModel.SelectedGoal = _viewModel.Goals[0];
        _viewModel.NewCommand.Execute(null);
        Assert.Empty(_viewModel.Wanted);
        Assert.Null(_viewModel.SelectedGoal);
    }

    [Fact]
    public async Task 目標を削除する()
    {
        await _session.LoadAsync();
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));
        await _viewModel.SaveCommand.ExecuteAsync(null);

        await _viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(_session.Data.Goals);
        Assert.Null(_viewModel.SelectedGoal);
    }

    [Fact]
    public async Task おかしな入力は評価も保存もしない()
    {
        await _session.LoadAsync();
        _viewModel.Edit.Speed = 0;

        await _viewModel.EvaluateCommand.ExecuteAsync(null);
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Contains("能力", _viewModel.Message);
        Assert.Empty(_viewModel.Rows);
        Assert.Empty(_session.Data.Goals);
    }

    [Fact]
    public async Task 読み込む前は保存できない()
    {
        await _viewModel.SaveCommand.ExecuteAsync(null);

        Assert.Contains("保存できませんでした", _viewModel.Message);
    }

    [Fact]
    public void 入手先を種類ごとに引ける()
    {
        // 右回り○は因子とサポートから、シューティングスターの継承固有は緑因子から得る。
        Assert.Contains(Sources.Get(Factors.FindByName("右回り○")!.SkillId!.Value), s => s is { Kind: SkillSourceKind.Factor, CardId: null });
        Assert.Equal([new SkillSource(SkillSourceKind.Factor, 100101)], Sources.Get(Factors.GetGreen(100101).SkillId!.Value));
        Assert.Contains(Sources.Get(100011), s => s is { Kind: SkillSourceKind.Unique, CardId: 100101 });

        var awakening = Cards.GetCharacter(100101).AwakeningSkills[0];
        Assert.Contains(new SkillSource(SkillSourceKind.Awakening, 100101, awakening.Level), Sources.Get(awakening.SkillId));
    }

    private sealed class YesDialogs : IDialogService
    {
        public IReadOnlyList<string> PickImages() => [];

        public bool Confirm(string message) => true;
    }
}
