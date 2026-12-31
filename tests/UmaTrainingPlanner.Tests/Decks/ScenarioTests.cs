using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Decks;

public class ScenarioTests
{
    private const int Festival = 15;
    private const int GrandMasters = 5;
    private const int Legends = 10;
    private const int Aoharu = 2;

    private static readonly ScenarioCatalog Catalog = ScenarioCatalog.LoadDefault();
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly DeckAnalyzer Analyzer = new(Skills, Cards, TrainingEventCatalog.LoadDefault(), Catalog);

    private static int Id(string name) => Skills.Skills.Single(s => s.Name == name && s.Form is (SkillForm.Common or SkillForm.Rare)).Id;

    private static AvailabilityKind Get(string name, int scenario, int? character = null, params int[] deck) =>
        Analyzer.Analyze(deck, character, scenario).GetValueOrDefault(Id(name))?.Kind ?? AvailabilityKind.None;

    [Fact]
    public void データに抜けや誤りが無い()
    {
        Assert.Equal(15, Catalog.Scenarios.Count);
        Assert.Equal("駿大祭", Catalog.Scenarios[0].Name);
        Assert.All(Catalog.Scenarios.SelectMany(s => s.SkillIds), id => Assert.Contains(Skills.Get(id).Form, new[] { SkillForm.Common, SkillForm.Rare }));
        Assert.All(Catalog.Scenarios.SelectMany(s => s.Events), e => Assert.NotEmpty(e.Choices));
        Assert.All(Catalog.Scenarios.SelectMany(s => s.Events).SelectMany(e => e.Choices), c =>
        {
            Assert.NotEmpty(c.Results);
            Assert.Equal(c.LinkCharacterIds.Count > 0, c.LinkedResults.Count > 0);
        });
    }

    [Fact]
    public void シナリオを決めなければ何も得ない()
    {
        Assert.Empty(Analyzer.Analyze([]));
        Assert.Empty(Analyzer.Analyze([], scenarioId: 999));
    }

    [Fact]
    public void シナリオリンクならレアスキルになる()
    {
        Assert.Equal(AvailabilityKind.Choice, Get("ウマ好み", Festival));
        Assert.Equal(AvailabilityKind.None, Get("ウママニア", Festival));

        // 編成でも、育成ウマ娘でも。
        var card = Cards.Supports.First(c => c.Name == "ブラストワンピース" && c.CharacterIds.Count == 1);
        Assert.Equal(AvailabilityKind.Choice, Get("ウママニア", Festival, null, card.Id));
        var character = Cards.Characters.First(c => c.CharacterName == "ダイワスカーレット");
        Assert.Equal(AvailabilityKind.Choice, Get("先手必勝", Festival, character.Id));

        Assert.Equal(AvailabilityKind.Certain, Get("全身全霊", Festival));
        Assert.Equal(AvailabilityKind.Certain, Get("末脚", Festival));
    }

    [Fact]
    public void 複数のキャラのカードは全員が対象のときだけリンクになる()
    {
        var legends = Cards.Supports.Single(c => c.Name == "伝説の体現者");
        Assert.Equal(AvailabilityKind.Choice, Get("機先の勝負", Legends, null, legends.Id));
        Assert.Equal(AvailabilityKind.None, Get("機先の勝負", Legends));

        // チーム＜シリウス＞のライスシャワーでは、アオハル杯のリンクにならない。
        var sirius = Cards.Supports.Single(c => c.Name == "チーム＜シリウス＞");
        Assert.Contains(1030, sirius.CharacterIds);
        Assert.Equal(AvailabilityKind.None, Get("クールダウン", Aoharu, null, sirius.Id));
        Assert.Equal(AvailabilityKind.Certain, Get("ノンストップガール", Aoharu));
    }

    [Fact]
    public void 結果で変わるスキルは結果しだい()
    {
        Assert.Equal(AvailabilityKind.Uncertain, Get("良バ場の鬼", GrandMasters));
        Assert.Equal(AvailabilityKind.Choice, Get("陽の加護", GrandMasters));
        Assert.Equal(AvailabilityKind.Certain, Get("全身全霊", GrandMasters));
    }

    [Fact]
    public void 本育成で選べるのは最新のシナリオだけ()
    {
        Assert.Equal(Festival, Assert.Single(Catalog.Selectable).Id);
    }

    [Fact]
    public void シナリオスキルはどれもシナリオを逆引きできる()
    {
        var scenarioSkills = Skills.Skills.Where(s => s.IsScenario && s.Form != SkillForm.ScenarioEvolved).ToArray();
        Assert.Equal(Skills.Skills.Where(s => s.Id is > 210000 and < 211000), scenarioSkills);
        var missing = scenarioSkills.Where(s => !Analyzer.FindScenarios(s.Id).Any());
        Assert.Equal([], missing.Select(s => s.Name));

        var source = Assert.Single(Analyzer.FindScenarios(Id("彼方の呼び声")));
        Assert.Equal(("駿大祭", Id("名にし負う夢"), false), (source.Scenario.Name, source.GrantedSkillId, source.IsLinked));
        Assert.True(Assert.Single(Analyzer.FindScenarios(Id("ウママニア"))).IsLinked);
        Assert.Empty(Analyzer.FindScenarios(-1));
    }

    [Fact]
    public void サポートカードを逆引きする()
    {
        var skill = Id("末脚");
        var found = Analyzer.FindSupports(skill).Select(s => s.CardId).ToHashSet();

        Assert.Equal(Cards.Supports.Where(c => Analyzer.Analyze([c.Id]).ContainsKey(skill)).Select(c => c.Id).Order(), found.Order());
        Assert.Empty(Analyzer.FindSupports(-1));
    }
}
