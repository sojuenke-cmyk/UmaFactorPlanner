using System.IO;
using System.Runtime.CompilerServices;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Core.Planning;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Core.Succession;
using UmaTrainingPlanner.Core.Training;
using UmaTrainingPlanner.Services;
using UmaTrainingPlanner.Tests.Importing;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Tests.ViewModels;

public sealed class ViewModelTests : IDisposable
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly CourseCatalog Courses = CourseCatalog.LoadDefault();
    private static readonly CardImageStore Images = new("images", Cards, ImageSources.LoadDefault());
    private static readonly CharacterChoices Characters = new(Cards, TrainingEventCatalog.LoadDefault(), Images);
    private static readonly SupportChoices Supports = new(Cards, Skills, Images);
    private static readonly DeckAnalyzer Analyzer = new(Skills, Cards, TrainingEventCatalog.LoadDefault(), ScenarioCatalog.LoadDefault());

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaTrainingPlannerTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private PlanStore CreateStore() => new(Path.Combine(_folder, "plans.json"));

    private static PlannerViewModel CreatePlanner(PlanStore store, int targetCount = 40) => new(
        store, Courses, Skills, Analyzer, new(Cards, Analyzer), new TargetSelector(), new(Skills, Cards), new(Cards, Skills), Supports, Characters,
        ScenarioCatalog.LoadDefault(), RaceEventCatalog.LoadDefault(), new YesDialogs())
    {
        TargetCount = targetCount,
    };

    private static AccelerationViewModel CreateAcceleration(PlannerViewModel planner) =>
        new(Courses, Skills, new(Skills, Cards), Characters, RaceEventCatalog.LoadDefault(), planner);

    private static BlueprintViewModel CreateBlueprint(PlanStore store) => new(
        store, new(Cards, AffinityCalculator.LoadDefault(), SuccessionParameters.LoadDefault()), Characters, new YesDialogs());

    private static TrainingViewModel CreateTraining(PlannerViewModel planner, PlanStore store)
    {
        var catalog = TrainingCatalog.LoadDefault();
        return new(planner, catalog, new(catalog), ScenarioCatalog.LoadDefault(), Supports, Characters, store);
    }

    private static SupportChoice Support(string title) => Supports.All.First(c => c.Card.Title == title);

    [Fact]
    public async Task 収益の高いスキルを並べ本育成で取れるものを除く()
    {
        var planner = CreatePlanner(CreateStore());
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();

        Assert.Equal(40, planner.Rows.Count(r => r.IsTarget));
        Assert.Equal(planner.Rows.OrderByDescending(r => r.Average).Select(r => r.Skill.Id), planner.Rows.Select(r => r.Skill.Id));
        Assert.DoesNotContain(planner.Rows, r => r.Name is "逃げ直線○" or "短距離直線○");
        planner.ShowRare = true;
        Assert.DoesNotContain(planner.Rows, r => r.Skill.IsSpecial);
        planner.ShowRare = false;
        Assert.NotEmpty(planner.Candidates);

        // 本育成のカードのヒントにあるスキルは、一覧からも狙いからも外れる。
        var hint = planner.Rows.First(r => r.IsTarget && Cards.Supports.Any(c => c.HintSkillIds.Contains(r.Skill.Id)));
        var card = Supports.All.First(c => c.Card.HintSkillIds.Contains(hint.Skill.Id));
        planner.MainDeck.AddCommand.Execute(card);
        await planner.Refreshing;
        Assert.DoesNotContain(planner.Rows, r => r.Skill.Id == hint.Skill.Id);

        planner.ShowObtainable = true;
        var row = planner.Rows.Single(r => r.Skill.Id == hint.Skill.Id);
        Assert.Equal((false, AvailabilityKind.Certain), (row.IsTarget, row.MainKind));
        Assert.Contains(card.Card.Name, row.MainText);

        // 手で狙うことも、戻すこともできる。
        row.IsTarget = true;
        await planner.Refreshing;
        Assert.True(planner.Rows.Single(r => r.Skill.Id == hint.Skill.Id).IsTarget);
        planner.ResetOverridesCommand.Execute(null);
        await planner.Refreshing;
        Assert.False(planner.Rows.Single(r => r.Skill.Id == hint.Skill.Id).IsTarget);
    }

    [Fact]
    public async Task 優先度を切り替えると重みと並びに反映し保存できる()
    {
        var store = CreateStore();
        var planner = CreatePlanner(store);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();
        var row = planner.Rows.Last(r => r.IsTarget);
        var weight = planner.Coverage.Single(c => c.SkillId == row.Skill.Id).Weight;
        Assert.All(planner.Targets, t => Assert.Equal(TargetPriority.Middle, t.Priority));

        row.SwitchPriorityCommand.Execute(null);
        await planner.Refreshing;
        Assert.Equal((TargetPriority.High, TargetPriority.High), (row.Priority, row.PriorityKey!.Value));
        Assert.Equal(row.Skill.Id, planner.Targets[0].SkillId);
        Assert.Equal(weight * TargetSelector.PriorityStep, planner.Coverage.Single(c => c.SkillId == row.Skill.Id).Weight, 9);
        Assert.Equal(TargetPriority.High, planner.CreatePlan().Priorities[row.Skill.Id]);

        row.SwitchPriorityCommand.Execute(null);
        await planner.Refreshing;
        Assert.Equal(row.Skill.Id, planner.Targets[^1].SkillId);

        // 中に戻すと、何も残らない。
        row.SwitchPriorityCommand.Execute(null);
        await planner.Refreshing;
        Assert.Empty(planner.CreatePlan().Priorities);

        row.IsTarget = false;
        Assert.Null(row.PriorityKey);
    }

    [Fact]
    public async Task 画面と画像から狙うスキルの因子を数える()
    {
        var planner = CreatePlanner(CreateStore(), targetCount: 0);
        planner.Condition.Course = Courses.Get("中山", Surface.Turf, 2500);
        await planner.EvaluateAsync();
        planner.ShowObtainable = true;
        planner.HideUncertain = false;
        foreach (var name in new[] { "右回り○", "折れない心", "直線巧者" })
        {
            planner.Rows.First(r => r.Name == name).IsTarget = true;
            await planner.Refreshing;
        }

        planner.Rows.First(r => r.Name == "折れない心").SwitchPriorityCommand.Execute(null);
        await planner.Refreshing;
        var people = FactorReaderTests.People;
        PixelImage[] sheets = [SheetImage.Create(people, 2), SheetImage.Create([people[1], people[2], people[0]], 2)];
        var blank = new PixelImage(sheets[0].Width, 900, new byte[sheets[0].Width * 900 * 4]);

        // 1 人目を読み、一覧に戻ってから、1 人目の継承元だった人を開く。
        var screen = new StubScreen([.. Scroll(sheets[0]), blank, blank, .. Scroll(sheets[1])]);
        var clipboard = new StubClipboard();
        var view = new FactorCheckViewModel(planner, new(SharedMatcher.Instance), new StubLoader(sheets[0]), screen, new YesDialogs(), clipboard);
        Assert.Equal(("折れない心", false, 0), (view.Rows[0].Name, view.Rows[0].IsOwned, view.Rows[0].Cells.Count));

        await view.CaptureCommand.ExecuteAsync(null);
        Assert.Equal(["ウマ娘 1", "ウマ娘 2"], view.Sets.Select(s => s.Title));
        Assert.Contains("ウマ娘 2: 3 人分、因子 26 個", view.Message);
        AssertRows(view.Sets[0], 0, 1, 2);
        AssertRows(view.Sets[1], 1, 2, 0);
        Assert.Contains("本人 0 個(高 0/1、中 0/2)", view.Sets[0].Summary);
        Assert.Contains("本人 2 個(高 1/1、中 1/2)", view.Sets[1].Summary);
        var row = view.Rows.Single(r => r.Name == "右回り○");
        Assert.True(row.IsOwned);
        Assert.Equal(["", "★1", "★2"], new[] { row.Cells[0].Self, row.Cells[0].Parent1, row.Cells[0].Parent2 }.Select(s => s.ShortText));
        Assert.Equal(["★1", "★2", ""], new[] { row.Cells[1].Self, row.Cells[1].Parent1, row.Cells[1].Parent2 }.Select(s => s.ShortText));
        Assert.Equal("★2?", new OwnedStars(2, false).ShortText);
        Assert.False(view.Rows.Single(r => r.Name == "直線巧者").IsOwned);

        // 画像は続けて読め、選んだウマ娘だけを消せる。
        await view.DropCommand.ExecuteAsync(["a.png", "b.png"]);
        Assert.Equal((4, "b.png"), (view.Sets.Count, view.Selected!.Source));
        AssertRows(view.Selected, 0, 1, 2);
        view.RemoveCommand.Execute(view.Sets[0]);
        Assert.Equal(["ウマ娘 2", "ウマ娘 3", "ウマ娘 4"], view.Sets.Select(s => s.Title));
        Assert.All(view.Rows, r => Assert.Equal(3, r.Cells.Count));
        view.RemoveCommand.Execute(view.Selected);
        Assert.Same(view.Sets[1], view.Selected);

        // 狙いから外すと、行も消える。
        planner.Rows.First(r => r.Name == "右回り○").IsTarget = false;
        await planner.Refreshing;
        Assert.DoesNotContain(view.Rows, r => r.Name == "右回り○");
        Assert.All(view.Sets, s => Assert.Equal("1/2 個", s.OwnedText));

        // 貼り付けは、画像でもファイルでも読める。
        view.ClearCommand.Execute(null);
        Assert.False(view.PasteCommand.CanExecute(null));
        view.IsActive = true;
        Assert.True(view.PasteCommand.CanExecute(null));
        await view.PasteCommand.ExecuteAsync(null);
        Assert.Contains("画像がありません", view.Message);
        clipboard.Content = new([], sheets[1]);
        await view.PasteCommand.ExecuteAsync(null);
        clipboard.Content = new(["c.png", "d.png"], null);
        await view.PasteCommand.ExecuteAsync(null);
        Assert.Equal(["貼り付けた画像", "c.png", "d.png"], view.Sets.Select(s => s.Source));
        clipboard.Content = null;
        await view.PasteCommand.ExecuteAsync(null);
        Assert.Contains("使用中", view.Message);
        Assert.Equal(3, view.Sets.Count);

        view.ClearCommand.Execute(null);
        Assert.Empty(view.Sets);
        Assert.Null(view.Selected);
        Assert.All(view.Rows, r => Assert.Empty(r.Cells));

        // 開いてすぐは、同じ画面が続く。
        static IEnumerable<PixelImage> Scroll(PixelImage sheet) => new[] { 0, 0, 0 }
            .Concat(Enumerable.Range(0, (sheet.Height - 900) / 200 + 1).Select(i => i * 200))
            .Append(sheet.Height - 900)
            .Select(y => sheet.Crop(0, y, sheet.Width, 900));

        // 人の並びに合わせて、因子の星が並ぶ。
        static void AssertRows(FactorSetViewModel set, params int[] order)
        {
            var right = set.Rows.Single(r => r.Name == "右回り○");
            Assert.Equal(order.Select(i => new[] { 0, 1, 2 }[i]), [right.Self.Stars, right.Parent1.Stars, right.Parent2.Stars]);
            Assert.Equal(2, right.Holders);
            var heart = set.Rows.Single(r => r.Name == "折れない心");
            Assert.Equal(order.Select(i => i == 1 ? 1 : 0), [heart.Self.Stars, heart.Parent1.Stars, heart.Parent2.Stars]);
            Assert.Equal(0, set.Rows.Single(r => r.Name == "直線巧者").Holders);
            Assert.Contains("3 人のどれか 2 個(高 1/1、中 1/2)", set.Summary);
        }
    }

    [Fact]
    public async Task 読み取り中のやり直しと次のウマ娘()
    {
        var planner = CreatePlanner(CreateStore(), targetCount: 0);
        var people = FactorReaderTests.People;
        PixelImage[] tops = [.. new[] { people, [people[1], people[2], people[0]] }.Select(p => SheetImage.Create(p, 2)).Select(s => s.Crop(0, 0, s.Width, 700))];
        FactorCheckViewModel? view = null;
        string[] titles = [];
        var screen = new StubScreen([tops[0], tops[0], tops[1], tops[1], tops[1], tops[1], tops[1]], i =>
        {
            if (i == 1)
            {
                Assert.Equal("ウマ娘 1", view!.Sets.Single().Title);
                view.RestartCommand.Execute(null);
            }
            else if (i == 2)
            {
                // 捨てた後は、次に見えた画面から読み直す。
                Assert.Empty(view!.Sets);
            }
            else if (i == 4)
            {
                titles = [.. view!.Sets.Select(s => s.Title)];
                view.NextCommand.Execute(null);
            }
        });
        view = new(planner, new(SharedMatcher.Instance), new StubLoader(null), screen, new YesDialogs(), new StubClipboard());
        Assert.False(view.RestartCommand.CanExecute(null));

        await view.CaptureCommand.ExecuteAsync(null);
        Assert.Equal(["ウマ娘 2"], titles);

        // 「次のウマ娘へ」を押しても、同じウマ娘が見えている間は分けない。
        Assert.Single(view.Sets);
        Assert.False(view.IsReading || view.IsCapturing);
    }

    [Fact]
    public async Task 読めないときは理由を出し名前は直せる()
    {
        var planner = CreatePlanner(CreateStore(), targetCount: 0);
        planner.Condition.Course = Courses.Get("中山", Surface.Turf, 2500);
        await planner.EvaluateAsync();
        planner.Rows.First(r => r.Name == "右回り○").IsTarget = true;
        await planner.Refreshing;

        var view = new FactorCheckViewModel(planner, new(SharedMatcher.Instance), new StubLoader(null), new StubScreen(null), new YesDialogs(), new StubClipboard());
        await view.CaptureCommand.ExecuteAsync(null);
        Assert.Equal("ウィンドウが無い", view.Message);
        await view.DropCommand.ExecuteAsync(["a.png"]);
        Assert.Contains("壊れた画像", view.Message);
        Assert.False(view.IsReading);
        Assert.True(view.OpenCommand.CanExecute(null));

        FactorCandidate[] candidates = [.. new[] { "左回り○", "右回り○" }
            .Select(n => new FactorCandidate(SharedMatcher.Names.Names.Single(x => x.Name == n), 0.6))];
        var factor = new ReadFactor(FactorColor.White, 2, new(1, 1, new byte[4]), candidates);
        Assert.False(factor.IsCertain);
        UncertainFactor? selected = null;
        var uncertain = new UncertainFactor(factor, "本人", null, f => selected = f);
        Assert.Equal("左回り○", uncertain.Selected!.Name);
        uncertain.Selected = uncertain.Names[1];
        Assert.Same(uncertain, selected);
        Assert.Same(factor.Key, (factor with { Stars = 3 }).Key);
    }

    [Fact]
    public async Task サポートカードの収益と得るスキルを出す()
    {
        var planner = CreatePlanner(CreateStore());
        var columns = new DeckSkillsViewModel(planner);
        Assert.NotEqual("", columns.Message);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();

        foreach (var deck in new[] { planner.MainDeck, planner.FarmDeck })
        {
            deck.IsOpen = true;
            Assert.All(deck.Items, i => Assert.NotNull(i.Gain));
            deck.Sort = SupportSort.Gain;
            Assert.Equal(deck.Items.OrderByDescending(i => i.Gain!.Total).Select(i => i.Choice), deck.Items.Select(i => i.Choice));
        }

        // 入れずに内訳を見られる。発動しないスキルは数えない。
        var card = planner.MainDeck.Items[0].Choice;
        planner.MainDeck.ShowDetailCommand.Execute(card);
        var gain = planner.MainDeck.Detail!.Gain!;
        Assert.Empty(planner.MainDeck.Cards);
        Assert.Equal(gain.Total, gain.Rows.Where(r => r.IsCounted).DistinctBy(r => r.Name).Sum(r => r.Bashin), 6);
        Assert.DoesNotContain(gain.Rows, r => r.IsCounted && !r.IsActive);

        // 本育成に入れたカードだけが、入れた順に並ぶ。
        planner.MainDeck.AddCommand.Execute(card);
        planner.MainDeck.AddCommand.Execute(Support("[ぬくもりのノエル]"));
        Assert.Equal(planner.MainDeck.Cards, columns.Columns.Select(c => c.Choice));
        Assert.Equal("", columns.Message);

        // 条件を変えると、発動するスキルも変わる。
        var before = columns.Columns[0].Gain.Total;
        planner.Condition.Course = Courses.Get("中山", Surface.Dirt, 1200);
        await planner.EvaluateAsync();
        Assert.NotEqual(before, columns.Columns[0].Gain.Total);
        Assert.Same(columns.Columns[0].Gain, planner.SupportGains[card.Card.Id]);
        Assert.Same(planner.MainDeck.Detail!.Gain, planner.SupportGains[card.Card.Id]);
    }

    [Fact]
    public async Task トレーニングに置いて上昇量を出す()
    {
        var store = CreateStore();
        await store.LoadAsync();
        var planner = CreatePlanner(store);
        var training = CreateTraining(planner, store);
        Assert.True(training.IsFestival);
        var card = Support("[迫る熱に押されて]");
        training.Deck.AddCommand.Execute(card);
        training.Deck.AddCommand.Execute(Support("[ぬくもりのノエル]"));

        var speed = training.Columns[0];
        int Total() => speed.Lines[0].Total;
        var alone = Total();
        training.PlaceSpecialtyCommand.Execute(null);
        Assert.True(speed.IsFriendship);
        Assert.True(Total() > alone);

        // 絆が足りなければ、友情トレーニングにならない。
        var row = training.Supports[0];
        var friendship = Total();
        row.Bond = 79;
        Assert.False(speed.IsFriendship);
        Assert.True(Total() < friendship);
        row.Bond = 100;

        // 凸数は保存され、別の画面でも使う。
        row.Stage = 0;
        Assert.True(Total() < friendship);
        await training.Saving;
        Assert.Equal(0, store.Data.SupportStages[card.Card.Id]);
        Assert.Equal(0, CreateTraining(planner, store).Supports[0].Stage);

        // 編成を変えても、残ったカードの配置と設定は変わらない。
        training.Deck.RemoveCommand.Execute(training.Deck.Cards[1]);
        Assert.Same(row, Assert.Single(training.Supports));
        Assert.True(row.Cells[0].IsOn);

        // 選ぶ画面には、レースの条件による収益を出さない。
        await planner.EvaluateAsync();
        Assert.NotEmpty(planner.SupportGains);
        training.Deck.IsOpen = true;
        Assert.False(training.Deck.HasGain);
        Assert.NotEmpty(training.Deck.Items);
        Assert.All(training.Deck.Items, i => Assert.Null(i.Gain));
        training.Deck.SearchText = "本領発揮";
        Assert.Empty(training.Deck.Items);

        // どのシナリオでも計算でき、駿大祭のほかは上段が付かない。
        foreach (var scenario in training.Scenarios)
        {
            training.Scenario = scenario;
            Assert.True(Total() > 0);
            Assert.True(training.IsFestival || speed.Lines.All(l => l.Detail.Length == 0));
        }

        Assert.Equal(ScenarioCatalog.LoadDefault().Scenarios.Count, training.Scenarios.Count);
        training.ClearPlacementCommand.Execute(null);
        Assert.False(speed.IsFriendship);

        // 自動の保存が終わる前に、フォルダーを消さない。
        await training.Saving;
    }

    [Fact]
    public async Task トレーニングの設定は本育成と別に保存する()
    {
        var store = CreateStore();
        var planner = CreatePlanner(store);
        var training = CreateTraining(planner, store);
        await store.LoadAsync();
        planner.MainDeck.AddCommand.Execute(Support("[迫る熱に押されて]"));
        planner.Character.Select(Cards.Characters[0].Id);
        Assert.Empty(training.Deck.Cards);
        Assert.Null(training.Character.Selected);

        // 写した後は、互いに影響しない。
        training.CopyPlannerCommand.Execute(null);
        Assert.Equal(planner.MainDeck.Ids, training.Deck.Ids);
        Assert.Equal(planner.Character.Selected, training.Character.Selected);
        planner.MainDeck.ClearCommand.Execute(null);
        Assert.Single(training.Supports);
        training.Deck.AddCommand.Execute(Support("[ぬくもりのノエル]"));
        Assert.Empty(planner.MainDeck.Cards);
        training.Scenario = training.Scenarios.Last();
        await training.Saving;

        // 次に開いたときに戻る。
        var next = CreateStore();
        var restored = CreateTraining(CreatePlanner(next), next);
        await next.LoadAsync();
        Assert.Equal(training.Deck.Ids, restored.Deck.Ids);
        Assert.Equal(training.Scenario.Id, restored.Scenario.Id);
        Assert.Equal(training.Character.Selected!.Card.Id, restored.Character.Selected!.Card.Id);
        Assert.Equal(2, restored.Supports.Count);
    }

    [Fact]
    public void サポートカードの性能を比べる()
    {
        var store = CreateStore();
        var planner = CreatePlanner(store);
        var training = CreateTraining(planner, store);
        Assert.Empty(training.Comparison);
        training.IsComparing = true;
        Assert.Equal(Supports.All.Count, training.Comparison.Count);

        var card = Support("[迫る熱に押されて]");
        SupportPerformanceRow Row() => training.Comparison.Single(r => r.Choice == card);
        var full = Row();
        training.ComparisonStage = 0;
        Assert.True(Row().StatGain < full.StatGain);
        Assert.True(Row().Specialty < full.Specialty);

        Row().IsChecked = true;
        training.OnlyChecked = true;
        Assert.Equal(card, Assert.Single(training.Comparison).Choice);
        training.ClearCheckedCommand.Execute(null);
        Assert.Equal(Supports.All.Count, training.Comparison.Count);
    }

    [Fact]
    public async Task 択一のスキルは残り手で除ける()
    {
        // 東京レース場○は、スペシャルウィークの育成イベントの択一。
        var planner = CreatePlanner(CreateStore());
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        planner.Character.Select(100101);
        planner.TargetCount = 500;
        await planner.EvaluateAsync();

        var row = planner.Rows.Single(r => r.Name == "東京レース場○");
        Assert.Equal((true, AvailabilityKind.Choice), (row.IsTarget, row.MainKind));
        Assert.StartsWith("択一", row.MainText);

        row.IsTarget = false;
        await planner.Refreshing;
        Assert.False(planner.Rows.Single(r => r.Name == "東京レース場○").IsTarget);
        Assert.DoesNotContain(planner.Coverage, c => c.Name == "東京レース場○");
    }

    [Fact]
    public async Task 因子周回の編成で不足が減る()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.EvaluateAsync();
        Assert.All(planner.Coverage, c => Assert.True(c.Kind == AvailabilityKind.None || c.Cards == "駿大祭(択一)"));

        var best = planner.SelectedCandidate = planner.Candidates[0];
        planner.AddToFarmCommand.Execute(best.Choice);
        await planner.Refreshing;

        Assert.Equal(best.Choice, Assert.Single(planner.FarmDeck.Cards));
        Assert.True(planner.CertainRate > 0);
        Assert.Contains(planner.Coverage, c => c.Kind == AvailabilityKind.Certain && c.Cards.Contains(best.Choice.Card.Name));

        // 入れたカードと、同じウマ娘のカードは候補から外れる。点は足りないスキルだけになる。
        Assert.DoesNotContain(planner.Candidates, c => planner.FarmDeck.Conflicts(c.Choice.Card));
        Assert.All(planner.Candidates, c => Assert.True(c.Points <= c.AllPoints + 1e-9));
        Assert.Contains(planner.Candidates, c => c.Points < c.AllPoints);
        planner.OnlyMissing = false;
        await planner.Refreshing;
        Assert.All(planner.Candidates, c => Assert.Equal(c.AllPoints, c.Points, 9));

        var before = planner.CertainRate;
        await planner.FillFarmDeckCommand.ExecuteAsync(null);
        Assert.Equal(FactorPlan.DeckSize, planner.FarmDeck.Cards.Count);
        Assert.True(planner.CertainRate > before);
        // 空きが無ければ、入れずに知らせる。
        planner.AddToFarmCommand.Execute(planner.Candidates[0].Choice);
        Assert.Equal(FactorPlan.DeckSize, planner.FarmDeck.Cards.Count);
        Assert.Contains("空き", planner.Message);
    }

    [Fact]
    public async Task 候補を種類とレアリティで複数絞る()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.EvaluateAsync();

        var all = planner.Candidates.Select(c => c.Choice.Card).ToArray();
        foreach (var option in planner.CandidateFilter.Types.Where(t => t.Value is SupportType.Speed or SupportType.Wisdom))
        {
            option.IsOn = true;
        }

        planner.CandidateFilter.Rarities.Single(r => r.Value == SupportRarity.SSR).IsOn = true;
        planner.CandidateFilter.Rarities.Single(r => r.Value == SupportRarity.R).IsOn = true;
        await planner.Refreshing;

        Assert.Equal(
            all.Where(c => (c.Type is SupportType.Speed or SupportType.Wisdom) && c.Rarity != SupportRarity.SR).Select(c => c.Id),
            planner.Candidates.Select(c => c.Choice.Card.Id));
    }

    [Fact]
    public async Task スキルからサポートカードを逆引きして編成に入れる()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.EvaluateAsync();
        Assert.Empty(planner.SkillSupports);

        var row = planner.Rows.First(r => Cards.Supports.Any(c => c.HintSkillIds.Contains(r.Skill.Id)));
        planner.SelectedRow = row;
        Assert.Equal(row.Skill, planner.LookupSkill);
        Assert.Equal(row.ToolTip, planner.LookupDetail);
        Assert.Contains(row.Skill.Description, planner.LookupDetail);
        Assert.All(
            Cards.Supports.Where(c => c.HintSkillIds.Contains(row.Skill.Id)),
            c => Assert.Contains(planner.SkillSupports, s => s.Choice.Card == c && s.SourceText == "ヒント"));
        Assert.Equal(planner.SkillSupports.OrderByDescending(s => s.Kind).Select(s => s.Kind), planner.SkillSupports.Select(s => s.Kind));

        var support = planner.SkillSupports[0];
        planner.AddToFarmCommand.Execute(support.Choice);
        await planner.Refreshing;
        Assert.Equal(support.Choice, Assert.Single(planner.FarmDeck.Cards));
        Assert.Equal("因子周回", planner.SkillSupports.Single(s => s.Choice == support.Choice).DeckText);

        // 同じカードは入らない。
        planner.AddToFarmCommand.Execute(support.Choice);
        Assert.Single(planner.FarmDeck.Cards);
        Assert.NotEmpty(planner.Message);

        var count = planner.SkillSupports.Count;
        planner.LookupFilter.Rarities.Single(r => r.Value == SupportRarity.R).IsOn = true;
        Assert.True(planner.SkillSupports.Count < count);
        Assert.All(planner.SkillSupports, s => Assert.Equal(SupportRarity.R, s.Choice.Card.Rarity));

        // カバーの一覧からも逆引きできる。
        planner.SelectedCoverage = planner.Coverage.First(c => c.SkillId != row.Skill.Id);
        Assert.Equal(planner.SelectedCoverage.SkillId, planner.LookupSkill?.Id);
        Assert.Null(planner.SelectedRow);

        planner.CloseLookupCommand.Execute(null);
        Assert.Null(planner.LookupSkill);
        Assert.Empty(planner.LookupDetail);
        Assert.Empty(planner.SkillSupports);
    }

    [Fact]
    public async Task 育成シナリオで取れるスキルは狙わずカバーに数える()
    {
        var planner = CreatePlanner(CreateStore());
        Assert.Equal("駿大祭", Assert.Single(planner.MainScenarios).Name);
        Assert.Equal((planner.MainScenarios[0], planner.FarmScenarios[0]), (planner.MainScenario, planner.FarmScenario));
        planner.TargetCount = 500;
        planner.ShowObtainable = true;
        await planner.EvaluateAsync();

        // 午式駿大祭の「ハヤテ一文字」で、下位の「直線巧者」も取れる。
        var row = planner.Rows.Single(r => r.Name == "直線巧者");
        Assert.Equal((false, AvailabilityKind.Certain), (row.IsTarget, row.MainKind));
        Assert.Contains("駿大祭 シナリオ", row.MainText);
        Assert.Contains("駿大祭 シナリオ", row.FarmText);

        // 本番前のひと時は択一なので残る。
        var choice = planner.Rows.Single(r => r.Name == "ウマ好み");
        Assert.Equal((true, AvailabilityKind.Choice), (choice.IsTarget, choice.MainKind));
        Assert.Equal("駿大祭(択一)", planner.Coverage.Single(c => c.Name == "ウマ好み").Cards);
    }

    [Fact]
    public async Task 因子周回の育成シナリオはすべてから選んで保存できる()
    {
        var planner = CreatePlanner(CreateStore());
        Assert.Equal(15, planner.FarmScenarios.Count);
        await planner.LoadCommand.ExecuteAsync(null);
        planner.TargetCount = 500;
        planner.ShowObtainable = true;
        await planner.Refreshing;

        // 因子周回だけを変えても、狙うスキルは変わらない。
        var targets = planner.Rows.Where(r => r.IsTarget).Select(r => r.Skill.Id).ToArray();
        planner.FarmScenario = planner.FarmScenarios.Single(s => s.Name == "グランドマスターズ");
        await planner.Refreshing;
        Assert.Equal(targets, planner.Rows.Where(r => r.IsTarget).Select(r => r.Skill.Id));
        Assert.Equal("駿大祭", planner.MainScenario.Name);
        Assert.Contains("グランドマスターズ シナリオ", planner.Rows.Single(r => r.Name == "末脚").FarmText);
        Assert.DoesNotContain("駿大祭", planner.Rows.Single(r => r.Name == "直線巧者").FarmText);

        await planner.SaveCommand.ExecuteAsync(null);
        var saved = planner.SelectedPlan;
        await planner.NewCommand.ExecuteAsync(null);
        Assert.Equal("駿大祭", planner.FarmScenario.Name);
        planner.SelectedPlan = saved;
        Assert.Equal("グランドマスターズ", planner.FarmScenario.Name);
        await planner.Refreshing;
    }

    [Fact]
    public async Task 作った時点では計算を始めない()
    {
        var planner = CreatePlanner(CreateStore(), 0);

        Assert.Same(Task.CompletedTask, planner.Refreshing);
        await planner.Refreshing;
    }

    [Fact]
    public async Task 初めは何も狙わず手で選んだものだけを狙う()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        await planner.LoadCommand.ExecuteAsync(null);
        Assert.NotEmpty(planner.Rows);
        Assert.DoesNotContain(planner.Rows, r => r.IsTarget);
        Assert.Empty(planner.Candidates);
        Assert.Empty(planner.Coverage);

        var row = planner.Rows.First(r => Cards.Supports.Any(c => c.HintSkillIds.Contains(r.Skill.Id)));
        row.IsTarget = true;
        await planner.Refreshing;
        Assert.Equal(row.Skill.Id, Assert.Single(planner.Coverage).SkillId);
        Assert.NotEmpty(planner.Candidates);

        // 新しい計画でも、何も狙わない。
        await planner.NewCommand.ExecuteAsync(null);
        Assert.Equal(0, planner.TargetCount);
        Assert.DoesNotContain(planner.Rows, r => r.IsTarget);
    }

    [Fact]
    public async Task スキルから取れるシナリオを確認する()
    {
        var planner = CreatePlanner(CreateStore());
        planner.ShowObtainable = true;
        await planner.EvaluateAsync();

        planner.SelectedRow = planner.Rows.Single(r => r.Name == "直線巧者");
        Assert.Equal(["駿大祭", "大豊食祭", "URAファイナルズ"], planner.SkillScenarios.Select(s => s.Name));
        Assert.Contains("上位の「ハヤテ一文字」", planner.SkillScenarios[0].ToolTip);
        Assert.Contains("全演目で大成功", planner.SkillScenarios[0].ToolTip);
        Assert.Contains("駿大祭、大豊食祭、URAファイナルズ", planner.SelectedRow.ToolTip);

        planner.CloseLookupCommand.Execute(null);
        Assert.Empty(planner.SkillScenarios);
    }

    [Fact]
    public async Task 計画を保存して開き直す()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.LoadCommand.ExecuteAsync(null);
        planner.Name = "チャンミ";
        planner.Condition.Course = Courses.Get("中山", Surface.Turf, 1800);
        planner.Condition.Strategy = Strategy.EndCloser;
        planner.Character.Select(100101);
        planner.MainDeck.AddCommand.Execute(Support("[ぬくもりのノエル]"));
        planner.Metric = GainMetric.Bashin;
        planner.TargetCount = 10;
        await planner.EvaluateAsync();
        planner.Rows.First(r => r.IsTarget).IsTarget = false;
        await planner.Refreshing;
        await planner.FillFarmDeckCommand.ExecuteAsync(null);
        await planner.SaveCommand.ExecuteAsync(null);
        await planner.SaveCommand.ExecuteAsync(null);

        var reopened = CreatePlanner(CreateStore());
        await reopened.LoadCommand.ExecuteAsync(null);
        for (var i = 0; i < 200 && reopened.CoverageText != planner.CoverageText; i++)
        {
            await Task.Delay(20);
        }

        Assert.Single(reopened.Plans);
        Assert.Equal(("チャンミ", "チャンミ"), (reopened.Name, reopened.SelectedPlan?.Name));
        Assert.Equal((Strategy.EndCloser, 100101, GainMetric.Bashin), (reopened.Condition.Strategy, reopened.Character.Selected?.Card.Id, reopened.Metric));
        Assert.Equal(planner.FarmDeck.Ids, reopened.FarmDeck.Ids);
        Assert.Equal(planner.CoverageText, reopened.CoverageText);

        await reopened.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(reopened.Plans);
        Assert.Empty(reopened.MainDeck.Cards);
    }

    [Fact]
    public async Task おかしな条件では評価も保存もしない()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.LoadCommand.ExecuteAsync(null);
        planner.Condition.Speed = 0;

        await planner.SaveCommand.ExecuteAsync(null);

        Assert.Contains("能力", planner.Message);
        Assert.Empty(planner.Plans);
    }

    [Fact]
    public void 編成の一覧を種類とレアリティで複数絞る()
    {
        var deck = new DeckViewModel("本育成", Supports) { IsOpen = true };
        deck.Filter.Types.Single(t => t.Value == SupportType.Power).IsOn = true;
        deck.Filter.Types.Single(t => t.Value == SupportType.Friend).IsOn = true;
        deck.Filter.Rarities.Single(r => r.Value == SupportRarity.SR).IsOn = true;

        Assert.Equal(
            Supports.All.Where(c => (c.Card.Type is SupportType.Power or SupportType.Friend) && c.Card.Rarity == SupportRarity.SR),
            deck.Items.Select(i => i.Choice));

        foreach (var option in deck.Filter.Types)
        {
            option.IsOn = false;
        }

        deck.Filter.Rarities.Single(r => r.Value == SupportRarity.SR).IsOn = false;
        Assert.Equal(Supports.All.Count, deck.Items.Count);
    }

    [Fact]
    public void 対人イベントの条件を一度に設定する()
    {
        var condition = new ConditionViewModel(Courses, RaceEventCatalog.LoadDefault()) { Weather = 3, Ground = GroundCondition.Heavy, Strategy = Strategy.EndCloser };
        Assert.Equal(["1/7〜 チャンミ CLASSIC", "1/26〜 チャンミ LONG", "2/17〜 LOH", "3月下旬 チャンミ MILE"], condition.Events.Select(e => e.Text));

        condition.SetEventCommand.Execute(condition.Events[0]);
        Assert.Equal((Courses.Get("東京", Surface.Turf, 2400), 4, 1, GroundCondition.Firm), (condition.Course, condition.Season, condition.Weather, condition.Ground));
        Assert.Contains("東京芝2400m 冬 晴 良", condition.Events[0].ToolTip);

        condition.SetEventCommand.Execute(condition.Events[1]);
        Assert.Equal((Courses.Get("中山", Surface.Turf, 2500), 4, 1, GroundCondition.Firm), (condition.Course, condition.Season, condition.Weather, condition.Ground));

        // 天候とバ場状態がランダムなら、指定なしと良にする。ほかの条件は変えない。
        condition.Ground = GroundCondition.Heavy;
        condition.SetEventCommand.Execute(condition.Events[2]);
        Assert.Equal((Courses.Get("船橋", Surface.Dirt, 2400), 4, null, GroundCondition.Firm), (condition.Course, condition.Season, condition.Weather, condition.Ground));
        Assert.Equal(Strategy.EndCloser, condition.Strategy);

        condition.SetEventCommand.Execute(condition.Events[3]);
        Assert.Equal((Courses.Get("東京", Surface.Turf, 1600), 1, 1, GroundCondition.Firm), (condition.Course, condition.Season, condition.Weather, condition.Ground));
        Assert.Contains("デバフなし", condition.Events[3].ToolTip);
    }

    [Fact]
    public async Task スキルを効果の分類で複数絞る()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        await planner.EvaluateAsync();
        var all = planner.Rows.ToArray();

        foreach (var option in planner.EffectGroups)
        {
            option.IsOn = true;
            Assert.NotEmpty(planner.Rows);
            Assert.Equal(all.Where(r => r.EffectGroups.HasFlag(option.Value)), planner.Rows);
            option.IsOn = false;
        }

        planner.EffectGroups.Single(o => o.Value == SkillEffectGroups.Green).IsOn = true;
        planner.EffectGroups.Single(o => o.Value == SkillEffectGroups.Acceleration).IsOn = true;
        Assert.Equal(all.Where(r => (r.EffectGroups & (SkillEffectGroups.Green | SkillEffectGroups.Acceleration)) != 0), planner.Rows);
    }

    [Fact]
    public async Task シナリオスキルだけに絞り効果と重ねる()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        await planner.EvaluateAsync();
        var all = planner.Rows.ToArray();

        planner.OnlyScenario = true;
        Assert.Equal(all.Where(r => r.Skill.IsScenario), planner.Rows);
        Assert.Contains(planner.Rows, r => r.Name == "アオハル点火・力");
        Assert.DoesNotContain(planner.Rows, r => r.Name == "末脚");

        planner.EffectGroups.Single(o => o.Value == SkillEffectGroups.Speed).IsOn = true;
        Assert.NotEmpty(planner.Rows);
        Assert.Equal(all.Where(r => r.Skill.IsScenario && r.EffectGroups.HasFlag(SkillEffectGroups.Speed)), planner.Rows);

        // 本育成で取れるシナリオスキルは、出すようにすれば出る。
        Assert.DoesNotContain(planner.Rows, r => r.Name == "彼方の呼び声");
        planner.ShowObtainable = true;
        Assert.Contains(planner.Rows, r => r.Name == "彼方の呼び声");
    }

    [Fact]
    public async Task 収益の無いスキルも選べば候補とカバーに入る()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        await planner.EvaluateAsync();
        var recovery = planner.Rows.Single(r => r.Name == "コーナー回復○");
        Assert.Equal(0, recovery.Average);

        // ほかに狙うものが無ければ 1。
        recovery.IsTarget = true;
        await planner.Refreshing;
        Assert.Equal(1, Assert.Single(planner.Coverage).Weight);
        Assert.NotEmpty(planner.Candidates);
        Assert.All(planner.Candidates, c => Assert.Equal("コーナー回復○", Assert.Single(c.Skills).Name));

        // ほかに狙うものがあれば、その最小。
        foreach (var row in planner.Rows.Where(r => r.Average > 0).Take(3).ToArray())
        {
            row.IsTarget = true;
        }

        await planner.Refreshing;
        Assert.Equal(4, planner.Coverage.Count);
        Assert.Equal(
            planner.Coverage.Where(c => c.Name != "コーナー回復○").Min(c => c.Weight),
            planner.Coverage.Single(c => c.Name == "コーナー回復○").Weight);
    }

    [Fact]
    public void コースはレース場から選ぶ()
    {
        var condition = new ConditionViewModel(Courses, RaceEventCatalog.LoadDefault()) { Course = Courses.Get("東京", Surface.Turf, 2400) };
        Assert.All(condition.TrackCourses, c => Assert.Equal("東京", c.Track));
        Assert.Equal(Courses.Courses.Count, condition.Tracks.Sum(t => Courses.Courses.Count(c => c.Track == t)));

        // 別のレース場にすると、同じバ場で最も近い距離になる。
        condition.Track = "新潟";
        Assert.Equal(("新潟", Surface.Turf, 2400), (condition.Course.Track, condition.Course.Surface, condition.Course.Distance));

        // 一覧が入れ替わる間の null や、別のレース場のコースは受け付けない。
        condition.SelectedCourse = null;
        condition.SelectedCourse = Courses.Get("東京", Surface.Turf, 1600);
        Assert.Equal("新潟", condition.Course.Track);
        condition.SelectedCourse = condition.TrackCourses[0];
        Assert.Equal(condition.TrackCourses[0], condition.Course);
        Assert.Equal(condition.Course.Name, condition.Track + condition.Course.ShortName);
    }

    [Fact]
    public async Task 編成を変えてもスキルは評価し直さず行を使い回す()
    {
        var planner = CreatePlanner(CreateStore());
        await planner.EvaluateAsync();
        var rows = planner.Rows;
        var first = rows[0];
        var evaluation = rows[0].Gain.Evaluation;

        rows[5].IsTarget = !rows[5].IsTarget;
        await planner.Refreshing;

        Assert.Same(rows, planner.Rows);
        Assert.Same(evaluation, planner.Rows[0].Gain.Evaluation);

        // 本育成のカードで減っても、一覧は作り直さない。
        var count = rows.Count;
        planner.MainDeck.AddCommand.Execute(Supports.All.First(c => c.Card.HintSkillIds.Contains(first.Skill.Id)));
        await planner.Refreshing;
        Assert.Same(rows, planner.Rows);
        Assert.True(rows.Count < count);
        Assert.DoesNotContain(first, rows);

        planner.MainDeck.ClearCommand.Execute(null);
        await planner.Refreshing;
        Assert.Equal((count, first), (rows.Count, rows[0]));
    }

    [Fact]
    public void 編成は六枚までで同じウマ娘は入らない()
    {
        var deck = new DeckViewModel("本育成", Supports) { IsOpen = true };
        var first = Support("[ぬくもりのノエル]");
        deck.AddCommand.Execute(first);
        deck.AddCommand.Execute(first);
        foreach (var other in Supports.All.Where(c => c.Card.Id != first.Card.Id && c.Card.CharacterIds.Intersect(first.Card.CharacterIds).Any()))
        {
            deck.AddCommand.Execute(other);
        }

        Assert.Single(deck.Cards);
        Assert.DoesNotContain(deck.Items, c => deck.Conflicts(c.Choice.Card));
        Assert.NotEmpty(deck.Items);

        // 開いている間に入れると、同じ一覧から減る。
        var items = deck.Items;
        deck.AddCommand.Execute(deck.Items[0].Choice);
        Assert.Same(items, deck.Items);

        while (deck.CanAdd)
        {
            deck.AddCommand.Execute(deck.Items[0].Choice);
        }

        Assert.Equal(6, deck.Cards.Count);
        deck.RemoveCommand.Execute(first);
        Assert.True(deck.CanAdd);
        deck.ClearCommand.Execute(null);
        Assert.Empty(deck.Cards);
    }

    [Fact]
    public void カードは名前とスキルで絞れる()
    {
        var deck = new DeckViewModel("本育成", Supports) { IsOpen = true, SearchText = "本領発揮" };
        Assert.NotEmpty(deck.Items);
        Assert.All(deck.Items, c => Assert.Contains("本領発揮", c.Choice.SkillNames));

        deck.SearchText = "ぬくもりのノエル";
        Assert.Single(deck.Items);
    }

    [Fact]
    public void ウマ娘をアイコンから選ぶ()
    {
        var picker = new CharacterPickerViewModel(Characters);
        Assert.Equal(Cards.Characters.Count, picker.Items.Count);

        // 衣装違いは続けて並ぶ。
        var ids = picker.Items.Select(c => c.Choice.Card.CharacterId).ToArray();
        Assert.Equal(ids.Distinct().Count(), 1 + ids.Zip(ids.Skip(1)).Count(x => x.First != x.Second));

        picker.SearchText = "マルゼンスキー";
        Assert.Equal(3, picker.Items.Count);
        picker.IsOpen = true;
        Assert.Equal(Cards.Characters.Count, picker.Items.Count);

        CharacterChoice? picked = null;
        picker.Picked += (_, c) => picked = c;
        picker.PickCommand.Execute(picker.Items[3]);
        Assert.Equal((picker.Items[3].Choice, false), (picked, picker.IsOpen));
        picker.ClearCommand.Execute(null);
        Assert.Null(picker.Selected);
    }

    [Fact]
    public async Task 本育成のウマ娘を収益で並べ内訳を見る()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        await planner.LoadCommand.ExecuteAsync(null);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();
        await planner.EvaluatingCharacters;

        var picker = planner.Character;
        Assert.Equal("", picker.GainMessage);
        picker.Sort = CharacterSort.Gain;
        Assert.Equal(Cards.Characters.Count, picker.Items.Count);
        Assert.Equal(picker.Items.OrderByDescending(i => i.Gain!.Total).Select(i => i.Choice), picker.Items.Select(i => i.Choice));
        Assert.True(picker.Items[0].Gain!.Total > picker.Items[^1].Gain!.Total);

        // 選ばずに内訳を見る。
        picker.ShowDetailCommand.Execute(picker.Items[0].Choice);
        Assert.Null(picker.Selected);
        Assert.Equal(picker.Items[0].Choice, picker.Detail!.Choice);
        Assert.Equal(picker.Detail.Gain!.Total, picker.Detail.Gain.Rows.Where(r => r.IsAdopted).Sum(r => r.Bashin), 9);

        // 進化先が 2 つあるものは、両方を出して 1 つだけを採用する。
        picker.Select(100202);
        picker.IsOpen = true;
        var rows = picker.Detail!.Gain!.Rows;
        var routes = rows.Where(r => r.Name is "瑠璃色エスケイプ" or "滄海を越えしフーガ").ToArray();
        Assert.Equal(2, routes.Length);
        Assert.Contains("進化条件: 作戦「逃げ」かつ1番人気で重賞を6勝以上する", routes.Single(r => r.Name == "滄海を越えしフーガ").ToolTip);
        Assert.Single(routes, r => r.IsAdopted);
        Assert.All(rows, r => Assert.True(r.Source is "固有" or "進化 Lv3" or "進化 Lv5"));
        Assert.Contains(picker.Items, i => i.Gain!.Rows.Any(r => r is { IsAdopted: true, AdoptedMark: "採用" } && r.Source.StartsWith("覚醒")));

        // 固有 Lv を変えると、固有の収益だけが変わる。計画に残る。
        var before = picker.Items.ToDictionary(i => i.Choice.Card.Id, i => i.Gain!);
        picker.UniqueLevel = 1;
        await planner.EvaluatingCharacters;
        var changed = picker.Items.SelectMany(i => i.Gain!.Rows.Zip(i.Gain.Rows.Select(r => before[i.Choice.Card.Id].Rows.First(b => (b.Name, b.Source) == (r.Name, r.Source)))))
            .Where(x => x.First.Bashin != x.Second.Bashin).ToArray();
        Assert.NotEmpty(changed);
        Assert.All(changed, x => Assert.Equal("固有", x.First.Source));
        await planner.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, planner.SelectedPlan!.UniqueLevel);

        // 脚質を変えても変わらない。ほかの条件を変えると、計算し直す。
        var order = picker.Items.Select(i => (i.Choice, i.Gain!.Total)).ToArray();
        planner.Condition.Strategy = Strategy.EndCloser;
        await planner.EvaluateAsync();
        await planner.EvaluatingCharacters;
        Assert.Equal(order, picker.Items.Select(i => (i.Choice, i.Gain!.Total)));
        Assert.StartsWith("逃げ ", picker.Detail!.Gain!.Text);
        Assert.Contains(picker.Detail.Gain.Rows, r => r is { Name: "瑠璃色エスケイプ", IsAdopted: true, AdoptedMark: "採用", Bashin: > 0 });
        Assert.Contains(picker.Detail.Gain.Rows, r => r is { Name: "滄海を越えしフーガ", IsAdopted: false, BashinText: "発動しない" });
        Assert.Contains("バ身", picker.SelectedToolTip);
        planner.Condition.Course = Courses.Get("阪神", Surface.Turf, 2200);
        await planner.EvaluateAsync();
        await planner.EvaluatingCharacters;
        Assert.NotEqual(order, picker.Items.Select(i => (i.Choice, i.Gain!.Total)));
    }

    [Fact]
    public async Task スキルの効果量と効果時間を出す()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        planner.ShowRare = planner.ShowInherited = true;
        await planner.EvaluateAsync();
        SkillRowViewModel Row(string name) => planner.Rows.Single(r => r.Name == name);

        // 目標速度だけ。
        var row = Row("コーナー巧者○");
        Assert.Equal(("0.15", "2.4"), (row.TargetSpeed.ValueText, row.TargetSpeed.DurationText));
        Assert.Equal(("", (double?)null), (row.Acceleration.ValueText, row.Acceleration.Value));

        // 続けて働く効果は、このコースで働くものを順に並べる。
        planner.Condition.Strategy = Strategy.LateSurger;
        await planner.EvaluateAsync();
        row = Row("Ring-a-Link");
        Assert.Equal(("0.15→0.035", "3.0→3.0"), (row.CurrentSpeed.ValueText, row.CurrentSpeed.DurationText));
        Assert.Equal(0.185, row.CurrentSpeed.Value!.Value, 9);

        // 中距離でなければ、2 つ目は働かない。
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 1600);
        await planner.EvaluateAsync();
        row = Row("Ring-a-Link");
        Assert.Equal(("0.15", "3.0"), (row.CurrentSpeed.ValueText, row.CurrentSpeed.DurationText));
    }

    [Fact]
    public async Task スキルを継承固有で絞り込む()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();
        Assert.DoesNotContain(planner.Rows, r => r.Skill.IsInherited);

        // 「継承固有も」にチェックしていなくても出る。
        planner.OnlyInherited = true;
        Assert.NotEmpty(planner.Rows);
        Assert.All(planner.Rows, r => Assert.True(r.Skill.IsInherited));
        var count = planner.Rows.Count;

        // 効果と重ねる。
        planner.EffectGroups.Single(o => o.Value == SkillEffectGroups.Acceleration).IsOn = true;
        Assert.InRange(planner.Rows.Count, 1, count - 1);
        Assert.All(planner.Rows, r => Assert.True(r.EffectGroups.HasFlag(SkillEffectGroups.Acceleration)));
        planner.EffectGroups.Single(o => o.Value == SkillEffectGroups.Acceleration).IsOn = false;

        // シナリオスキルとは、どちらかに当たるもの。
        planner.OnlyScenario = true;
        Assert.Contains(planner.Rows, r => r.Skill.IsScenario);
        Assert.Equal(count, planner.Rows.Count(r => r.Skill.IsInherited));
        planner.OnlyScenario = planner.OnlyInherited = false;
        Assert.DoesNotContain(planner.Rows, r => r.Skill.IsInherited);
    }

    [Fact]
    public async Task 継承固有の持ち主を出す()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        planner.ShowInherited = true;
        await planner.EvaluateAsync();

        Assert.All(planner.Rows, r => Assert.Equal(r.Skill.IsInherited, r.Owner is not null));
        var row = planner.Rows.Single(r => r.Name == "セイリオス");
        Assert.Equal("シリウスシンボリ [Féroce]", row.Owner!.Name);
        Assert.StartsWith("シリウスシンボリ [Féroce] の継承固有", row.ToolTip);

        // 特別な固有を持つウマ娘も、カードから引く。
        Assert.Equal(101401, planner.Rows.Single(r => r.Name == "プランチャ☆ガナドール").Owner!.Card.Id);

        // 進化は、進化元と同じ名前で、印が付く。
        var evolved = planner.Rows.Single(r => r is { EvolvedMark: "進化", Name: "光れ！弾けろ！超新星爆発！" });
        var original = planner.Rows.Single(r => r.Name == evolved.Name && r.Skill.Form == SkillForm.InheritedUnique);
        Assert.Equal(("光れ！弾けろ！超新星爆発！", "進化", ""), (evolved.Name, evolved.EvolvedMark, original.EvolvedMark));
        Assert.Equal(original.Owner, evolved.Owner);
        Assert.StartsWith("エピファネイア [Fate's Chosen Star] の継承固有の進化", evolved.ToolTip);
        Assert.True(evolved.Average > original.Average);
        Assert.False(evolved.CanTarget);

        // ウマ娘の名前でも絞り込める。
        planner.SearchText = "シリウスシンボリ";
        Assert.NotEmpty(planner.Rows);
        Assert.All(planner.Rows, r => Assert.Equal("シリウスシンボリ", r.Owner!.Card.CharacterName));
    }

    [Fact]
    public async Task チャンミとLOHで発動できる順位を出す()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        planner.Condition.Strategy = Strategy.LateSurger;
        planner.ShowInherited = true;
        await planner.EvaluateAsync();
        (string, string) Ranks(string name)
        {
            var row = planner.Rows.Single(r => r.Name == name);
            return (row.ChampionsMeetingRank.Text, row.LeagueOfHeroesRank.Text);
        }

        Assert.Equal(("1～5", "1～6"), Ranks("主導権"));
        Assert.Equal(("4～9", "5～12"), Ranks("静寂を裂いて"));
        Assert.Equal(("", ""), Ranks("コーナー巧者○"));

        // 前提条件と条件のどちらにも順位がある。
        Assert.Equal(("4～7→2～5", "5～10→2～6"), Ranks("不凋なるCattleya"));
        Assert.Equal(("1～5維持", "1～6維持"), Ranks("ケ・ピアチェーヴォレ！"));
    }

    [Fact]
    public async Task 本育成のウマ娘を脚質と切れ族で絞り込む()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        await planner.EvaluateAsync();
        await planner.EvaluatingCharacters;
        var picker = planner.Character;
        picker.Sort = CharacterSort.Gain;
        var (late, end) = (picker.Strategies.Single(s => s.Name == "差し"), picker.Strategies.Single(s => s.Name == "追込"));

        // 追込の方が収益の大きいウマ娘も、差しで絞れば差しの収益で並ぶ。
        var both = picker.Items.First(i => i.Gain!.Text.StartsWith("追込") && i.Gain.OthersText.Contains("差し"));
        picker.ShowDetailCommand.Execute(both.Choice);
        late.IsOn = true;
        Assert.All(picker.Items, i => Assert.Equal(Aptitude.A, i.Choice.Card.Aptitudes.Betweener));
        Assert.All(picker.Items, i => Assert.StartsWith("差し", i.Gain!.Text));
        Assert.Equal(Cards.Characters.Count(c => c.Aptitudes.Betweener == Aptitude.A), picker.Items.Count);
        Assert.Equal(picker.Items.OrderByDescending(i => i.Gain!.Total).Select(i => i.Choice), picker.Items.Select(i => i.Choice));
        Assert.Contains("追込", picker.Detail!.Gain!.OthersText);

        // 複数選ぶと、どちらかが得意なもの。収益は大きい方。
        end.IsOn = true;
        Assert.Contains(picker.Items, i => i.Choice.Card.Aptitudes.Betweener > Aptitude.A);
        Assert.Equal(both.Gain!.Text, picker.Items.Single(i => i.Choice == both.Choice).Gain!.Text);

        // 切れ族と重ねる。
        picker.OnlyFastLearner = true;
        Assert.All(picker.Items, i => Assert.True(i.Choice.IsFastLearner));
        late.IsOn = end.IsOn = false;
        Assert.Equal(85, picker.Items.Count);
        picker.OnlyFastLearner = false;
        Assert.Equal(Cards.Characters.Count, picker.Items.Count);
        Assert.Equal(both.Gain.Text, picker.Detail!.Gain!.Text);
    }

    [Fact]
    public void 本育成のウマ娘が切れ族か分かる()
    {
        var picker = new CharacterPickerViewModel(Characters, hasGain: true);
        Assert.Equal(85, picker.Items.Count(i => i.FastLearnerMark.Length > 0));
        Assert.Equal(4, picker.Items.Count(i => i.FastLearnerMark == "切れ レース後"));

        // 覚醒 Lv7 のイベントで取れる。
        picker.Select(100101);
        Assert.Equal("切れ", picker.SelectedMark);
        Assert.Contains("覚醒 Lv7 のイベント(条件を満たせば取得)", picker.SelectedToolTip);

        // 取れない。
        picker.Select(100102);
        Assert.Equal("", picker.SelectedMark);
        Assert.DoesNotContain("切れ", picker.SelectedToolTip);

        // 設計図では出さない。
        Assert.All(new CharacterPickerViewModel(Characters).Items, i => Assert.Equal("", i.FastLearnerMark));
    }

    [Fact]
    public async Task 設計図で相性順に選び適性を見る()
    {
        var blueprint = CreateBlueprint(CreateStore());
        var slots = blueprint.Generations.SelectMany(g => g).ToDictionary(s => s.Path);
        Assert.Equal(31, slots.Count);
        void Put(string path, int cardId)
        {
            blueprint.PickCharacterCommand.Execute(slots[path]);
            blueprint.Picker.PickCommand.Execute(blueprint.Picker.Items.First(i => i.Choice.Card.Id == cardId));
        }

        // 育成ウマ娘は五十音、親からは相性の高い順。
        Put("", 100101);
        Assert.False(blueprint.Picker.HasAffinity);
        blueprint.PickCharacterCommand.Execute(slots["1"]);
        Assert.True(blueprint.Picker.HasAffinity);
        Assert.Equal(37, blueprint.Picker.Items[0].Score);
        Assert.Equal(blueprint.Picker.Items.OrderByDescending(i => i.Score).Select(i => i.Score), blueprint.Picker.Items.Select(i => i.Score));
        blueprint.Picker.IsOpen = false;

        foreach (var (path, card) in new[] { ("1", 101601), ("2", 106001), ("11", 101501), ("12", 100801), ("21", 100701), ("22", 101301) })
        {
            Put(path, card);
        }

        Assert.Equal(212, slots[""].Affinity);
        Assert.Contains("親同士 33", slots[""].AffinityText);

        // 赤因子。種類を選ぶと星 3、星は後から変えられる。
        slots["1"].SetRedKindCommand.Execute(AptitudeKind.Dirt);
        slots["1"].SetRedStarsCommand.Execute("1");
        Assert.Equal(new RedFactor(AptitudeKind.Dirt, 1), slots["1"].Red);
        Assert.Equal("F", slots[""].Aptitudes.Single(a => a.Kind == AptitudeKind.Dirt).Value);
        Assert.True(slots[""].Aptitudes.Single(a => a.Kind == AptitudeKind.Dirt).IsRaised);
        slots["2"].SetRedStarsCommand.Execute("2");
        Assert.Null(slots["2"].Red);

        foreach (var path in new[] { "11", "12" })
        {
            slots[path].SetRedKindCommand.Execute(AptitudeKind.Dirt);
        }

        Assert.Equal("ダ○", slots[""].Genes);
        Assert.Equal("ダ○", slots["1"].Genes);

        // コピー、元に戻す、空にする。
        blueprint.CopySlotCommand.Execute(new SlotCopy("1", "2"));
        Assert.Equal((slots["1"].Character, slots["11"].Red), (slots["2"].Character, slots["21"].Red));
        Assert.Contains("親同士", slots[""].Problem);
        blueprint.UndoCommand.Execute(null);
        Assert.Equal(106001, slots["2"].Character?.Card.Id);
        blueprint.RedoCommand.Execute(null);
        Assert.Equal(101601, slots["2"].Character?.Card.Id);
        blueprint.UndoCommand.Execute(null);
        blueprint.ClearSlotCommand.Execute(slots["1"]);
        Assert.Null(slots["11"].Character);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task 設計図を保存して開き直す()
    {
        var store = CreateStore();
        var blueprint = CreateBlueprint(store);
        await store.LoadAsync();
        blueprint.PickCharacterCommand.Execute(blueprint.Generations[0][0]);
        blueprint.Picker.PickCommand.Execute(blueprint.Picker.Items[5]);
        blueprint.Generations[4][15].SetRedKindCommand.Execute(AptitudeKind.Long);
        blueprint.Name = "本育成";
        await blueprint.SaveCommand.ExecuteAsync(null);

        var another = CreateStore();
        var reopened = CreateBlueprint(another);
        await another.LoadAsync();

        Assert.Equal(("本育成", blueprint.Generations[0][0].Character), (reopened.Name, reopened.Generations[0][0].Character));
        Assert.Equal(new RedFactor(AptitudeKind.Long, 3), reopened.Generations[4][15].Red);

        await reopened.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(reopened.Blueprints);
        Assert.Null(reopened.Generations[0][0].Character);
    }

    [Fact]
    public async Task 終盤の加速に育成ウマ娘のスキルを入れ発動位置と有効を変える()
    {
        var planner = CreatePlanner(CreateStore(), 0);
        planner.Condition.Course = Courses.Get("東京", Surface.Turf, 2400);
        planner.Condition.Strategy = Strategy.LateSurger;
        planner.Character.Select(100101);
        var view = CreateAcceleration(planner);

        // 開くまでは計算しない。
        Assert.Same(Task.CompletedTask, view.Refreshing);

        // 初めて開いたときに、因子周回の条件とウマ娘を写す。
        view.IsActive = true;
        await view.Refreshing;
        Assert.Equal(("", Strategy.LateSurger, 100101), (view.Message, view.Condition.Strategy, view.Character.Selected?.Card.Id));
        var card = view.Character.Selected!.Card;
        Assert.Equal(
            [0, .. card.AwakeningSkills.Select(s => s.Level)],
            view.Rows.Where(r => r.Kind == AccelerationRowKind.Character).Select(r => r.Key));
        Assert.Equal("シューティングスター", view.Rows[0].Name);
        Assert.Contains(view.Rows, r => r is { HasOptions: true, Option.Skill.Form: SkillForm.Evolved });
        Assert.All(view.Rows, r => Assert.Equal(r.CanActivate, r.Gain is not null));
        Assert.NotNull(view.Chart);

        // 収益は出さず、脚質と切れ族で絞り込める。
        var picker = view.Character;
        Assert.Equal((true, false), (picker.HasFilter, picker.HasGain));
        picker.Strategies.Single(o => o.Value == Strategy.LateSurger).IsOn = true;
        picker.OnlyFastLearner = true;
        Assert.NotEmpty(picker.Items);
        Assert.All(picker.Items, i => Assert.True(i.Choice.IsFastLearner && i.Choice.Strategies.Contains(Strategy.LateSurger)));
        Assert.All(picker.Items, i => Assert.NotEqual("", i.FastLearnerMark));

        // LOH など、特殊なスキルは、名前で探しても出さない。
        view.SearchText = "ヒーロー";
        Assert.DoesNotContain(view.Candidates, c => c.Name.EndsWith("ヒーロー", StringComparison.Ordinal));
        view.SearchText = "";
        Assert.DoesNotContain(view.Candidates, c => c.Skill.IsSpecial);

        // 進化先を選び直せる。条件を変えても、選んだものを保つ。
        var evolved = view.Rows.First(r => r.Options.Count(o => o.Placement is not null) > 1);
        evolved.Option = evolved.Options.Last(o => o.Placement is not null);
        var chosen = evolved.Option;
        view.UniqueLevel = 5;
        await view.Refreshing;
        Assert.Equal(chosen.Skill.Id, evolved.Option!.Skill.Id);

        // スキルを加えると、ほかの収益が減る。
        var first = view.Candidates[0];
        view.AddCommand.Execute(first);
        await view.Refreshing;
        var row = Assert.Single(view.Rows, r => r.CanRemove);
        Assert.Equal((first.Name, true, row), (row.Name, row.IsEnabled, view.SelectedRow));
        Assert.True(row.Combined > 0);
        Assert.DoesNotContain(view.Candidates, c => c.Skill.Id == first.Skill.Id);
        Assert.Contains(view.Chart!.Series, s => s.Role == RaceChartRole.Compared);
        view.AddCommand.Execute(view.Candidates.First(c => c.IsRandom && c.Skill.EffectGroups.HasFlag(SkillEffectGroups.Acceleration)));
        await view.Refreshing;
        Assert.True(row.Combined < row.Alone);

        // 位置のランダムなスキルは、区間の中で動かせる。
        var random = view.Rows.Last(r => r.CanRemove);
        var link = random.Links[0];
        Assert.NotNull(random.Expected);
        Assert.True(link is { IsAdjustable: true, IsAdjusted: false });
        link.Position = 0;
        await view.Refreshing;
        Assert.Equal(link.Minimum, link.Position);
        var earliest = random.Combined;
        link.Position = 99999;
        await view.Refreshing;
        Assert.Equal(link.Maximum, link.Position);
        Assert.True(random.Combined < earliest);

        // 無効にしても、加えたときの収益を出す。
        row.IsEnabled = false;
        await view.Refreshing;
        Assert.True(row is { Combined: > 0, RangeText: "" });
        Assert.DoesNotContain(view.Chart!.Bars, b => b.Name == row.Name);

        // ウマ娘を変えると、そのウマ娘のスキルに入れ替わる。手で加えたスキルは残る。
        view.Character.Select(null);
        await view.Refreshing;
        Assert.DoesNotContain(view.Rows, r => r.Kind == AccelerationRowKind.Character);
        Assert.Equal(2, view.Rows.Count(r => r.CanRemove));
        view.RemoveCommand.Execute(row);
        view.ClearAddedCommand.Execute(null);
        await view.Refreshing;
        Assert.Equal([AccelerationRowKind.ConservedPower, AccelerationRowKind.Duel], view.Rows.Select(r => r.Kind));
    }

    [Fact]
    public async Task 終盤の加速はおかしな入力を計算しない()
    {
        var view = CreateAcceleration(CreatePlanner(CreateStore(), 0));
        view.IsActive = true;
        await view.Refreshing;
        Assert.Equal("", view.Message);

        // 続けて変えても、最後の計算だけが残る。
        var refreshes = new List<Task>();
        foreach (var level in new[] { 1, 2, 3, 4 })
        {
            view.UniqueLevel = level;
            refreshes.Add(view.Refreshing);
            view.Rows[^1].IsEnabled ^= true;
            refreshes.Add(view.Refreshing);
        }

        await Task.WhenAll(refreshes);
        Assert.Equal("", view.Message);

        view.ConservedPowerDuration = -1;
        await view.Refreshing;
        Assert.Contains("脚色十分", view.Message);

        view.ConservedPowerDuration = 3;
        view.Condition.Speed = 0;
        await view.Refreshing;
        Assert.Contains("能力", view.Message);
    }

    private sealed class StubLoader(PixelImage? image) : IImageLoader
    {
        public PixelImage Load(string path) => image ?? throw new InvalidDataException("壊れた画像");
    }

    /// <summary>内容が null なら、開けない。</summary>
    private sealed class StubClipboard : IClipboardService
    {
        public ClipboardContent? Content { get; set; } = new([], null);

        public ClipboardContent Read() => Content ?? throw new IOException("使用中");
    }

    private sealed class StubScreen(IReadOnlyList<PixelImage>? images, Action<int>? before = null) : IGameScreen
    {
        public async IAsyncEnumerable<PixelImage> CaptureAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var (index, image) in (images ?? throw new InvalidOperationException("ウィンドウが無い")).Index())
            {
                await Task.Yield();
                before?.Invoke(index);
                yield return image;
            }
        }
    }

    private sealed class YesDialogs : IDialogService
    {
        public IReadOnlyList<string> PickImages() => [];

        public bool Confirm(string message) => true;
    }
}
