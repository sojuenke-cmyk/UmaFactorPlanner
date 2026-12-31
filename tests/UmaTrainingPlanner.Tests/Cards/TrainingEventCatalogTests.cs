using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Cards;

public class TrainingEventCatalogTests
{
    private static readonly TrainingEventCatalog Catalog = TrainingEventCatalog.LoadDefault();

    [Fact]
    public void 全育成ウマ娘の分がある()
    {
        Assert.Equal(
            CardCatalog.LoadDefault().Characters.Select(c => c.Id).Order(),
            Catalog.Cards.Select(c => c.CardId).Order());
    }

    [Fact]
    public void 得られるスキルは通常かレア()
    {
        var skills = SkillCatalog.LoadDefault();

        Assert.All(Catalog.Cards.SelectMany(c => c.Skills), s =>
        {
            Assert.True(skills.Get(s.SkillId).Form is SkillForm.Common or SkillForm.Rare);
            Assert.InRange(s.HintLevel, 0, 5);
            Assert.NotEmpty(s.Event);
        });
    }

    [Fact]
    public void 内容の有無と状態が合う()
    {
        Assert.All(Catalog.Cards, c => Assert.Equal(c.Status == TrainingEventStatus.Empty, c.Skills.Count == 0));
    }

    [Fact]
    public void イベントのスキルを引ける()
    {
        var random = Assert.Single(Catalog.Get(100101).Skills, s => s.Event == "昼下がりの恩返し");

        Assert.Equal((TrainingEventSection.Random, 200472, 1), (random.Section, random.SkillId, random.HintLevel));
        Assert.Contains(Catalog.GetBySkill(200472), c => c.CardId == 100101);
    }

    [Fact]
    public void まとめて書かれたスキルも分けて持つ()
    {
        var skills = Catalog.Get(100801).Skills.Where(s => s.Detail.Contains("ありったけ")).Select(s => s.SkillId).ToArray();

        Assert.Equal(3, skills.Distinct().Count());
    }

    [Theory]
    [InlineData(100401, TrainingEventSection.Outfit, true)]
    [InlineData(102401, TrainingEventSection.Special, false)]
    [InlineData(112101, TrainingEventSection.Random, false)]
    [InlineData(107501, TrainingEventSection.Outfit, true)]
    [InlineData(110201, TrainingEventSection.Special, false)]
    [InlineData(101301, TrainingEventSection.Awakening, false)]
    public void 切れ者を得られるイベント(int cardId, TrainingEventSection section, bool isChance)
    {
        Assert.Contains(Catalog.Get(cardId).FastLearner, e => e.Section == section && e.IsChance == isChance);
    }

    [Theory]
    [InlineData(100102, FastLearnerChance.None)]
    [InlineData(100401, FastLearnerChance.Chance)]
    [InlineData(107501, FastLearnerChance.Chance)]
    [InlineData(102401, FastLearnerChance.Conditional)]
    [InlineData(101401, FastLearnerChance.Conditional)]
    public void 切れ者を取れるキャラか(int cardId, FastLearnerChance expected)
    {
        Assert.Equal(expected, Catalog.Get(cardId).FastLearnerChance);
        Assert.Equal(expected != FastLearnerChance.None, Catalog.Get(cardId).IsFastLearner);
    }

    [Fact]
    public void レース後のイベントで切れ者を取れるキャラ()
    {
        var cards = Catalog.GetFastLearners().Where(c => c.IsAfterRaceFastLearner).ToArray();

        // メジロラモーヌとジェンティルドンナ。
        Assert.Equal([108601, 108602, 111601, 111602], cards.Select(c => c.CardId));
        Assert.All(cards, c => Assert.Equal(FastLearnerChance.Chance, c.FastLearnerChance));
    }

    [Fact]
    public void 切れ者を取れるキャラの数()
    {
        Assert.Equal(85, Catalog.GetFastLearners().Count());
    }

    [Fact]
    public void 覚醒Lv7のあるカードは全員が覚醒Lv7で切れ者を取れる()
    {
        var awakened = CardCatalog.LoadDefault().Characters.Where(c => c.AwakeningSkills.Any(a => a.Level == 7)).ToArray();
        var events = Catalog.Cards.Where(c => c.FastLearner.Any(e => e.Section == TrainingEventSection.Awakening)).ToArray();

        Assert.NotEmpty(awakened);
        Assert.Equal(awakened.Select(c => c.Id).Order(), events.Select(c => c.CardId).Order());
        Assert.All(events, c => Assert.Equal(FastLearnerChance.Conditional, c.FastLearnerChance));
    }

    [Fact]
    public void 切れ者には情報源がある()
    {
        Assert.All(Catalog.Cards.SelectMany(c => c.FastLearner), e => Assert.NotEmpty(e.Sources));
    }

    [Fact]
    public void 全員に共通の切れ者イベントは含まない()
    {
        Assert.DoesNotContain(Catalog.GetFastLearners(), c => c.CardId == 100102);
        Assert.DoesNotContain(Catalog.Cards.SelectMany(c => c.FastLearner), e => e.Detail.Contains("全ステ+5"));
    }
}
