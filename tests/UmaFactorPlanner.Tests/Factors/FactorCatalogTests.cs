using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Tests.Factors;

public class FactorCatalogTests
{
    private static readonly FactorCatalog Catalog = FactorCatalog.LoadDefault();

    [Theory]
    [InlineData(FactorCategory.Blue, 5)]
    [InlineData(FactorCategory.Red, 10)]
    [InlineData(FactorCategory.Green, 274)]
    [InlineData(FactorCategory.Race, 37)]
    [InlineData(FactorCategory.Skill, 464)]
    [InlineData(FactorCategory.Scenario, 35)]
    [InlineData(FactorCategory.Gene, 10)]
    [InlineData(FactorCategory.Awakening, 11)]
    [InlineData(FactorCategory.Other, 40)]
    public void 種類ごとの数(FactorCategory category, int count)
    {
        Assert.Equal(count, Catalog.Factors.Count(f => f.Category == category));
    }

    [Fact]
    public void 緑因子は全育成ウマ娘にあり継承固有を得る()
    {
        var skills = SkillCatalog.LoadDefault();

        Assert.All(CardCatalog.LoadDefault().Characters, c =>
        {
            var inherited = skills.Get(Catalog.GetGreen(c.Id).SkillId!.Value);

            Assert.Equal(SkillForm.InheritedUnique, inherited.Form);
            Assert.Contains(c.UniqueSkillIds, id => skills.Get(id).InheritedSkillId == inherited.Id);
        });
    }

    [Fact]
    public void スキル因子は通常スキルを得る()
    {
        var skills = SkillCatalog.LoadDefault();
        var factors = Catalog.Factors.Where(f => f.Category == FactorCategory.Skill).ToArray();

        Assert.All(factors.Where(f => f.SkillId is not null), f =>
        {
            var skill = skills.Get(f.SkillId!.Value);
            Assert.Equal((SkillForm.Common, f.Name), (skill.Form, skill.Name));
            Assert.Equal(f, Assert.Single(Catalog.GetBySkill(skill.Id)));
        });

        // 対応するスキルが無いのは、名前に「＋」が付くアオハル点火とレースの真髄だけ。
        var unlinked = factors.Where(f => f.SkillId is null).ToArray();
        Assert.Equal(11, unlinked.Length);
        Assert.All(unlinked, f => Assert.EndsWith("＋", f.Name));
    }

    [Fact]
    public void 遺伝子は赤因子と1対1()
    {
        Assert.All(
            Catalog.Factors.Where(f => f.Category == FactorCategory.Red),
            red => Assert.Equal(red.Name + "の遺伝子", Catalog.GetGene(red.Id).Name));
    }

    [Theory]
    [InlineData("根性", FactorColor.Blue)]
    [InlineData("ダート", FactorColor.Red)]
    [InlineData("グッときて♪Chu", FactorColor.Green)]
    [InlineData("JDダービー", FactorColor.White)]
    [InlineData("アオハル点火・賢", FactorColor.White)]
    [InlineData("叩き良化型", FactorColor.White)]
    public void 名前から因子を引ける(string name, FactorColor color)
    {
        Assert.Equal(color, Catalog.FindByName(name)?.Color);
    }

    [Fact]
    public void ゲームの画面の表記と一致する()
    {
        string[] names =
        [
            "根性", "ダート", "グッときて♪Chu", "ヴィクトリアマイル", "有馬記念", "JDダービー", "駿大祭シナリオ", "中距離の遺伝子",
            "春の目覚め", "秋の目覚め", "東の雄", "勝利の鼓動", "日本ダービー", "安田記念", "宝塚記念", "ホープフルS", "帝王賞",
            "マイルCS南部杯", "右回り○", "イナズマステップ", "スリーセブン", "あやしげな作戦", "しとやかな足取り", "自信家",
            "折れない心", "品行方正", "中盤巧者", "戦略家", "阿吽の呼吸", "アオハル点火・賢", "レースの真髄・心", "地の加護",
            "スピードの目覚め", "冬の目覚め", "西の雄", "叩き良化型", "賢さ", "プランチャ☆ガナドール", "ジャパンC", "朝日杯FS",
            "ペースアップ", "逃げためらい", "先行ためらい", "ウマ好み", "心惹かれて", "気ままな足取り", "押しの一手",
            "レースの真髄・賢", "海の加護", "時代を変える者", "恩返し、召し上がれ",
        ];

        Assert.DoesNotContain(names, n => Catalog.FindByName(n) is null);
    }

    [Fact]
    public void 無い名前はnull()
    {
        Assert.Null(Catalog.FindByName("存在しない因子"));
    }
}
