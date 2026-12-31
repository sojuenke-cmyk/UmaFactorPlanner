using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Decks;

public class DeckAnalyzerTests
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly DeckAnalyzer Analyzer = new(Skills, Cards, TrainingEventCatalog.LoadDefault(), ScenarioCatalog.LoadDefault());
    private static readonly SupportCard Fenomeno = Cards.Supports.Single(c => c.Title == "[ぬくもりのノエル]");

    private static IReadOnlyList<IReadOnlySet<int>> Choice(params int[][] results) =>
        [.. results.Select(r => (IReadOnlySet<int>)r.ToHashSet())];

    [Fact]
    public void 選択肢が無ければ取得できる()
    {
        Assert.Equal(AvailabilityKind.Certain, DeckAnalyzer.Classify([Choice([1])], 1));
        Assert.Equal(AvailabilityKind.None, DeckAnalyzer.Classify([Choice([1])], 2));
    }

    [Fact]
    public void 選ぶと別のスキルを失うなら択一()
    {
        IReadOnlyList<IReadOnlyList<IReadOnlySet<int>>> choices = [Choice([1]), Choice([2])];

        Assert.Equal(AvailabilityKind.Choice, DeckAnalyzer.Classify(choices, 1));
        Assert.Equal(AvailabilityKind.Choice, DeckAnalyzer.Classify(choices, 2));
    }

    [Fact]
    public void 別の選択肢がスキルを得ないなら択一ではない()
    {
        Assert.Equal(AvailabilityKind.Certain, DeckAnalyzer.Classify([Choice([1]), Choice([])], 1));
    }

    [Fact]
    public void どちらを選んでも得るスキルは取得できる()
    {
        IReadOnlyList<IReadOnlyList<IReadOnlySet<int>>> choices = [Choice([1, 2]), Choice([1])];

        Assert.Equal(AvailabilityKind.Certain, DeckAnalyzer.Classify(choices, 1));
        Assert.Equal(AvailabilityKind.Certain, DeckAnalyzer.Classify(choices, 2));
        Assert.Equal(AvailabilityKind.Choice, DeckAnalyzer.Classify([Choice([1, 2]), Choice([1, 3])], 2));
    }

    [Fact]
    public void 結果によって得ないことがあれば結果しだい()
    {
        Assert.Equal(AvailabilityKind.Uncertain, DeckAnalyzer.Classify([Choice([1], [])], 1));
        Assert.Equal(AvailabilityKind.Uncertain, DeckAnalyzer.Classify([Choice([1], [2])], 1));
    }

    [Fact]
    public void 上位のヒントがあれば下位も取れる()
    {
        var rare = Skills.Skills.Single(s => s.Name == "ハヤテ一文字");
        var common = Skills.Skills.Single(s => s.Name == "直線巧者");

        Assert.Contains(common.Id, Analyzer.GetCovered(rare.Id));
        Assert.DoesNotContain(rare.Id, Analyzer.GetCovered(common.Id));

        // ×は、○や◎のヒントでは取れない。
        var cross = Skills.Skills.Single(s => s.Name == "右回り×");
        Assert.DoesNotContain(cross.Id, Analyzer.GetCovered(Skills.Skills.Single(s => s.Name == "右回り◎").Id));
    }

    [Fact]
    public void サポートカードのヒントは取得できる()
    {
        var result = Analyzer.Analyze([Fenomeno.Id]);

        Assert.All(Fenomeno.HintSkillIds, s => Assert.Equal(AvailabilityKind.Certain, result[s].Kind));
        Assert.Contains(result[Fenomeno.HintSkillIds[0]].Sources, s => s.Kind == SkillSourceKind.SupportHint && s.CardId == Fenomeno.Id);
        Assert.Empty(Analyzer.Analyze([]));
    }

    [Theory]
    [InlineData(10150, "急旋回")]
    [InlineData(30327, "急旋回")]
    [InlineData(30005, "垂れウマ回避")]
    [InlineData(30136, "曇りの日○")]
    [InlineData(10122, "品行方正")]
    [InlineData(20021, "隠れ蓑")]
    [InlineData(30310, "高揚感")]
    [InlineData(30323, "神速")]
    [InlineData(30305, "お先に失礼っ！")]
    public void サポートカードのイベントのスキルを取得できる(int cardId, string skill)
    {
        var id = Skills.Skills.Single(s => s.Name == skill).Id;

        Assert.Contains(Analyzer.Analyze([cardId])[id].Sources, s => s.Kind == SkillSourceKind.SupportEvent && s.CardId == cardId);
    }

    [Fact]
    public void 全カードで択一を見分ける()
    {
        var kinds = Cards.Supports.SelectMany(c => c.Events)
            .SelectMany(e => e.GetSkillIds().Select(s => DeckAnalyzer.Classify(Analyzer.GetOutcomes(e), s)))
            .ToArray();

        Assert.Contains(AvailabilityKind.Choice, kinds);
        Assert.Contains(AvailabilityKind.Uncertain, kinds);
        Assert.Contains(AvailabilityKind.Certain, kinds);
        Assert.DoesNotContain(AvailabilityKind.None, kinds);
    }

    [Fact]
    public void 育成ウマ娘の初期と覚醒と育成イベントも取得できる()
    {
        var card = Cards.GetCharacter(100101);
        var result = Analyzer.Analyze([], card.Id);

        Assert.All(card.InitialSkillIds, s => Assert.Equal(AvailabilityKind.Certain, result[s].Kind));
        Assert.All(card.AwakeningSkills, a => Assert.Equal(AvailabilityKind.Certain, result[a.SkillId].Kind));

        // 「研究熱心」は、東京レース場と中山レース場の択一。
        var tokyo = Skills.Skills.Single(s => s.Name == "東京レース場○").Id;
        Assert.Equal(AvailabilityKind.Choice, result[tokyo].Kind);
    }

    [Fact]
    public void 得られないことがある育成イベントは結果しだい()
    {
        // 「走れ、走れ、フットサル！」のギアシフトは、結果しだい。「抜きん出る一歩」は、どちらの選択肢でも得られる。
        var result = Analyzer.Analyze([], 100903);
        Assert.Equal(AvailabilityKind.Uncertain, result[Skills.Skills.Single(s => s.Name == "ギアシフト").Id].Kind);
        Assert.Equal(AvailabilityKind.Certain, result[Skills.Skills.Single(s => s.Name == "抜きん出る一歩").Id].Kind);
    }

    [Fact]
    public void 確かな入手先があれば択一でも取得できる()
    {
        var tokyo = Skills.Skills.Single(s => s.Name == "東京レース場○").Id;
        var support = Cards.Supports.First(c => c.HintSkillIds.Contains(tokyo));

        Assert.Equal(AvailabilityKind.Certain, Analyzer.Analyze([support.Id], 100101)[tokyo].Kind);
    }

    [Fact]
    public void 点数は狙うスキルの重みの合計()
    {
        var scorer = new SupportScorer(Cards, Analyzer);
        var weights = Fenomeno.HintSkillIds.Take(3).Select((s, i) => (s, w: i + 1.0)).ToDictionary(x => x.s, x => x.w);

        var score = scorer.Score(Fenomeno, weights);

        Assert.Equal(6, score.Points, 9);
        Assert.Equal((3, Fenomeno.HintSkillIds.Count), (score.HintTargets, score.HintCount));
        Assert.Equal(3.0, score.Skills[0].Weight);
        Assert.All(scorer.Rank(weights), s => Assert.True(s.Points > 0));
        Assert.Equal(scorer.Rank(weights).OrderByDescending(s => s.Points).Select(s => s.Points), scorer.Rank(weights).Select(s => s.Points));
        Assert.Empty(scorer.Rank(new Dictionary<int, double>()));
    }

    [Fact]
    public void 一つのイベントからは最も点の高い選択肢だけを数える()
    {
        SupportEvent Event(params int[][][] choices) => new("1", "", SupportEventKind.Random,
        [
            .. choices.Select((c, i) => new EventChoice($"{i}", "", [.. c.Select((r, n) =>
                new EventResult(n, [.. r.Select(s => new EventEffect(0, 1, s, null, null))]))])),
        ]);
        int[] ids = [.. Fenomeno.HintSkillIds.Take(4)];
        var card = Fenomeno with { HintSkillIds = [ids[0]], Events = [Event([[ids[1]]], [[ids[0], ids[2]]]), Event([[ids[3]], []])] };
        var weights = new Dictionary<int, double> { [ids[0]] = 10, [ids[1]] = 3, [ids[2]] = 2, [ids[3]] = 8 };

        var score = new SupportScorer(Cards, Analyzer).Score(card, weights);

        // ヒント 10 + イベント 3(ヒントで数えたものは除く)+ 半分の確率で 8。
        Assert.Equal(10 + 3 + 4, score.Points, 9);
        Assert.Equal(0.5, score.Skills.Single(s => s.SkillId == ids[3]).Rate);
    }

    [Fact]
    public void 編成のカバーを確かなものと択一に分ける()
    {
        var weights = new Dictionary<int, double> { [1] = 5, [2] = 3, [3] = 2 };
        var deck = new Dictionary<int, SkillAvailability>
        {
            [1] = new(AvailabilityKind.Certain, []),
            [2] = new(AvailabilityKind.Choice, []),
        };

        var coverage = DeckCoverage.Create(weights, deck);

        Assert.Equal((10.0, 5.0, 3.0), (coverage.Total, coverage.Certain, coverage.Possible));
        Assert.Equal((0.5, 0.8), (coverage.CertainRate, coverage.PossibleRate));
        Assert.Equal([1, 2, 3], coverage.Skills.Select(s => s.SkillId));
        Assert.Equal(0, DeckCoverage.Create(new Dictionary<int, double>(), deck).CertainRate);
    }
}
