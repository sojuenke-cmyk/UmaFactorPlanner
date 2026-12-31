using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Skills;

public class SkillCatalogTests
{
    private static readonly SkillCatalog Catalog = SkillCatalog.LoadDefault();

    [Theory]
    [InlineData(SkillForm.Common, 615)]
    [InlineData(SkillForm.Rare, 362)]
    [InlineData(SkillForm.Unique, 304)]
    [InlineData(SkillForm.InheritedUnique, 278)]
    [InlineData(SkillForm.Evolved, 652)]
    [InlineData(SkillForm.ScenarioEvolved, 53)]
    [InlineData(SkillForm.InheritedEvolved, 3)]
    public void 区分ごとの件数(SkillForm form, int count)
    {
        Assert.Equal(count, Catalog.Skills.Count(s => s.Form == form));
    }

    [Fact]
    public void すべての条件式を解釈できる()
    {
        Assert.All(Catalog.Skills, s =>
        {
            Assert.NotEmpty(s.Patterns);
            Assert.All(s.Patterns, p =>
            {
                Assert.NotEmpty(p.ParsedCondition.Groups);
                Assert.NotNull(p.ParsedPrecondition);
                Assert.NotEmpty(p.Effects);
            });
        });
    }

    [Fact]
    public void すべてのスキルに説明文がある()
    {
        Assert.All(Catalog.Skills, s => Assert.False(string.IsNullOrWhiteSpace(s.Description)));
        Assert.Equal("いずれかのコーナーのどこかで\n速度がわずかに上がる", Catalog.Get(200332).Description);
    }

    [Fact]
    public void 参照先のスキルがすべて存在する()
    {
        foreach (var skill in Catalog.Skills)
        {
            int?[] ids = [skill.InheritedSkillId, skill.OriginalSkillId, skill.LowerSkillId, skill.Evolution?.BaseSkillId];
            Assert.All(ids.OfType<int>(), id => Assert.NotNull(Catalog.Find(id)));
        }
    }

    [Fact]
    public void 育成ウマ娘の固有にはすべて継承版がある()
    {
        var uniques = Catalog.Skills.Where(s => s.Form == SkillForm.Unique && s.CharacterCardId is not null);

        Assert.All(uniques, s => Assert.Equal(SkillForm.InheritedUnique, Catalog.GetInherited(s)!.Form));
    }

    [Fact]
    public void 継承版からも元の固有をたどれる()
    {
        Assert.All(
            Catalog.Skills.Where(s => s.Form is SkillForm.InheritedUnique or SkillForm.InheritedEvolved),
            s => Assert.Equal(SkillForm.Unique, Catalog.Get(s.OriginalSkillId!.Value).Form));
    }

    [Fact]
    public void 進化スキルには育成ウマ娘と進化条件がある()
    {
        Assert.All(Catalog.Skills.Where(s => s.Form == SkillForm.Evolved), s =>
        {
            Assert.True(s.Evolution!.CharacterCardId > 0);
            Assert.NotEmpty(s.Evolution.ConditionGroups);
            Assert.All(s.Evolution.ConditionGroups, Assert.NotEmpty);
        });
    }

    [Fact]
    public void 固有と継承の効果()
    {
        var unique = Catalog.Get(100011);
        var inherited = Catalog.GetInherited(unique)!;

        Assert.Equal(100101, unique.CharacterCardId);
        Assert.Equal(900011, inherited.Id);
        Assert.Equal(0.35, unique.Patterns[0].Effects.Single(e => e.Type == SkillEffect.Types.CurrentSpeed).ActualValue, 9);
        Assert.Equal(0.15, inherited.Patterns[0].Effects.Single(e => e.Type == SkillEffect.Types.CurrentSpeed).ActualValue, 9);
        Assert.Equal(6, unique.Patterns[0].DurationSeconds);
        Assert.Equal(3.6, inherited.Patterns[0].DurationSeconds);
        Assert.Equal(SkillKind.Unique, unique.Kind);
        Assert.Equal(SkillKind.Common, inherited.Kind);
    }

    [Fact]
    public void 進化先をカードで絞り込める()
    {
        var evolution = Catalog.Get(114901211);

        Assert.Equal(204691, evolution.Evolution!.BaseSkillId);
        Assert.Contains(evolution, Catalog.GetEvolutions(204691, 114901));
        Assert.Contains(evolution, Catalog.GetByCharacterCard(114901));
        Assert.Equal([2, 1], evolution.Evolution.ConditionGroups.Select(g => g.Count));
    }

    [Fact]
    public void サポートカードから引ける()
    {
        Assert.Contains(Catalog.Get(200332), Catalog.GetBySupportCard(30304));
    }

    [Fact]
    public void 元の条件式を優先する()
    {
        // 整形後のデータでは corner!=0 が欠けているスキル。
        var condition = Catalog.Get(100101).Patterns[0].Condition;

        Assert.Equal("is_finalcorner_laterhalf==1&corner!=0&order>=3&order_rate<=40", condition);
    }

    [Fact]
    public void 条件式の構造()
    {
        var condition = SkillCondition.Parse("phase==1&corner!=0@order_rate<=50");

        Assert.Equal(2, condition.Groups.Count);
        Assert.Equal(new ConditionTerm("corner", ConditionOperator.NotEqual, 0), condition.Groups[0][1]);
        Assert.Equal(new ConditionTerm("order_rate", ConditionOperator.LessOrEqual, 50), condition.Groups[1][0]);
        Assert.Empty(SkillCondition.Parse("").Groups);
        Assert.Throws<FormatException>(() => SkillCondition.Parse("phase=1"));
    }

    [Fact]
    public void 条件の競馬場IDはコースと対応する()
    {
        var trackIds = CourseCatalog.LoadDefault().Courses.Select(c => c.TrackId).ToHashSet();
        var used = Catalog.Skills.SelectMany(s => s.Patterns)
            .SelectMany(p => p.ParsedCondition.Groups.Concat(p.ParsedPrecondition.Groups)).SelectMany(g => g)
            .Where(t => t is { Name: "track_id", Operator: ConditionOperator.Equal })
            .Select(t => (int)t.Value).Distinct();

        Assert.All(used, id => Assert.Contains(id, trackIds));
    }

    [Theory]
    [InlineData("右回り○", true)]
    [InlineData("右回り◎", false)]
    [InlineData("右回り×", false)]
    [InlineData("逃げためらい", true)]
    [InlineData("アオハル点火・力", true)]
    [InlineData("中距離レースへの想い", false)]
    [InlineData("閃脚気鋭・序", true)]
    [InlineData("閃脚気鋭・破", false)]
    [InlineData("星の煌き", false)]
    [InlineData("聖女の挑戦", false)]
    [InlineData("ハヤテ一文字", false)]
    public void 白因子の有無(string name, bool expected)
    {
        var skill = SkillCatalog.LoadDefault().Skills.Single(s => s.Name == name && s.Form is (SkillForm.Common or SkillForm.Rare));

        Assert.Equal(expected, skill.HasFactor);
    }

    [Fact]
    public void 白因子のあるスキルの数()
    {
        Assert.Equal(462, SkillCatalog.LoadDefault().Skills.Count(s => s.HasFactor));
    }

    [Theory]
    [InlineData("右回り◎", SkillEffectGroups.Green)]
    [InlineData("東京レース場×", SkillEffectGroups.Green)]
    [InlineData("末脚", SkillEffectGroups.Speed)]
    [InlineData("先駆け", SkillEffectGroups.Acceleration)]
    [InlineData("一陣の風", SkillEffectGroups.Speed | SkillEffectGroups.Acceleration)]
    [InlineData("博打うち", SkillEffectGroups.Speed)]
    [InlineData("円弧のマエストロ", SkillEffectGroups.Recovery)]
    [InlineData("逃げためらい", SkillEffectGroups.Hindrance)]
    [InlineData("コーナー加速×", SkillEffectGroups.Other)]
    [InlineData("千里眼", SkillEffectGroups.Other)]
    [InlineData("逃げ駆け引き", SkillEffectGroups.Hindrance)]
    [InlineData("トリック（前）", SkillEffectGroups.Hindrance)]
    [InlineData("コーナー回復×", SkillEffectGroups.Other)]
    [InlineData("火事場のバ鹿力", SkillEffectGroups.Speed | SkillEffectGroups.Recovery)]
    [InlineData("慧眼", SkillEffectGroups.Recovery | SkillEffectGroups.Hindrance)]
    public void 効果を分類する(string name, SkillEffectGroups expected)
    {
        var skill = SkillCatalog.LoadDefault().Skills.Single(s => s.Name == name && s.Form is (SkillForm.Common or SkillForm.Rare));

        Assert.Equal(expected, skill.EffectGroups);
    }

    [Theory]
    [InlineData("アウトサイドヒーロー", true)]
    [InlineData("夢の走り", true)]
    [InlineData("ダートレースへの想い", true)]
    [InlineData("未来を拓く奇跡", false)]
    [InlineData("アオハル燃焼・力", false)]
    [InlineData("お待ちどおさま！", false)]
    [InlineData("再燃焼", false)]
    public void 特殊なスキルを見分ける(string name, bool expected) =>
        Assert.Equal(expected, SkillCatalog.LoadDefault().Skills.Single(s => s.Name == name).IsSpecial);
}
