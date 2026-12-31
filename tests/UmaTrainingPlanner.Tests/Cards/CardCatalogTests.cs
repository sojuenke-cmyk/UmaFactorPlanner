using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Cards;

public class CardCatalogTests
{
    private static readonly CardCatalog Catalog = CardCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();

    [Fact]
    public void 全件を読み込める()
    {
        Assert.Equal(278, Catalog.Characters.Count);
        Assert.Equal(575, Catalog.Supports.Count);
        Assert.Equal(148, Catalog.Supports.Count(s => s.Rarity == SupportRarity.R));
        Assert.Equal(102, Catalog.Supports.Count(s => s.Rarity == SupportRarity.SR));
        Assert.Equal(325, Catalog.Supports.Count(s => s.Rarity == SupportRarity.SSR));
    }

    [Fact]
    public void 参照するスキルがすべて存在する()
    {
        var ids = Catalog.Characters
            .SelectMany(c => c.UniqueSkillIds.Concat(c.InitialSkillIds).Concat(c.AwakeningSkills.Select(a => a.SkillId)))
            .Concat(Catalog.Supports.SelectMany(s => s.HintSkillIds.Concat(s.GetEventSkillIds())))
            .Distinct();

        Assert.All(ids, id => Assert.NotNull(Skills.Find(id)));
    }

    [Fact]
    public void カードとスキルの双方の紐付けが一致する()
    {
        foreach (var card in Catalog.Characters)
        {
            var owned = card.InitialSkillIds.Concat(card.AwakeningSkills.Select(a => a.SkillId)).Order();
            Assert.Equal(owned, Skills.Skills.Where(s => s.CharacterCardIds.Contains(card.Id)).Select(s => s.Id).Order());
            Assert.All(card.UniqueSkillIds, id => Assert.Equal(card.Id, Skills.Get(id).CharacterCardId));
        }

        foreach (var card in Catalog.Supports)
        {
            Assert.Equal(card.HintSkillIds.Order(), Skills.GetBySupportCard(card.Id).Select(s => s.Id).Order());
        }
    }

    [Fact]
    public void 進化は進化元を得る覚醒Lvと一致する()
    {
        foreach (var skill in Skills.Skills.Where(s => s.Evolution is not null))
        {
            var card = Catalog.GetCharacter(skill.Evolution!.CharacterCardId);
            Assert.Contains(new AwakeningSkill(skill.Evolution.Rank, skill.Evolution.BaseSkillId), card.AwakeningSkills);
        }
    }

    [Fact]
    public void 覚醒Lvは5までで一部だけ7まである()
    {
        Assert.All(Catalog.Characters, c =>
        {
            int[] levels = [.. c.AwakeningSkills.Select(a => a.Level)];
            Assert.True(levels is [2, 3, 4, 5] or [2, 3, 4, 5, 6, 7], $"{c.Id}");
        });
        Assert.Equal(7, Catalog.GetCharacter(100101).AwakeningSkills[^1].Level);
        Assert.Equal(5, Catalog.GetCharacter(100102).AwakeningSkills[^1].Level);
    }

    [Fact]
    public void 育成ウマ娘の値()
    {
        var card = Catalog.GetCharacter(100101);

        Assert.Equal("スペシャルウィーク", card.CharacterName);
        Assert.Equal(new StatValues(0, 20, 0, 0, 10), card.Growth);
        Assert.Equal(Aptitude.A, card.Aptitudes.Get(Surface.Turf));
        Assert.Equal(Aptitude.F, card.Aptitudes.Get(DistanceCategory.Sprint));
        Assert.Equal(Aptitude.C, card.Aptitudes.Get(Strategy.EndCloser));
        Assert.Equal(new StarStats(3, 83, 88, 98, 90, 91), card.BaseStats[0]);
        Assert.Equal([100011], card.UniqueSkillIds);
        Assert.Contains(Catalog.GetCharacter(100102), Catalog.GetByCharacter(1001));
    }

    [Fact]
    public void サポートカードの値()
    {
        var card = Catalog.GetSupport(30028);

        Assert.Equal((SupportRarity.SSR, SupportType.Speed), (card.Rarity, card.Type));
        Assert.Equal(25, card.Effects.Single(e => e.Label == "友情ボーナス").GetValue(50));
        Assert.Equal(2, card.UniqueEffect!.Effects.Count);
        Assert.All(Catalog.Supports.SelectMany(s => s.Effects), e => Assert.Equal(50, e.Values.Count));
    }

    [Fact]
    public void イベントで得るスキルから引ける()
    {
        Assert.Contains(Catalog.GetSupportsByEventSkill(200332), s => s.Id == 30241);
        Assert.Equal(518, Catalog.Supports.SelectMany(s => s.GetEventSkillIds()).Distinct().Count());
    }
}
