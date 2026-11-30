using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Evaluation;
using UmaFactorPlanner.Core.Planning;
using UmaFactorPlanner.Core.Skills;

namespace UmaFactorPlanner.Tests.Planning;

public sealed class CharacterGainTests
{
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly CharacterGainCalculator Calculator = new(Skills, Cards);

    private static CharacterGain Calculate(int cardId, params (int Id, double Bashin)[] values) => Calculator.Calculate(
        Cards.GetCharacter(cardId),
        values.ToDictionary(v => v.Id, v => new SkillEvaluation
        {
            Skill = Skills.Get(v.Id),
            CanActivate = true,
            Bashin = new(v.Bashin, v.Bashin, v.Bashin, v.Bashin),
        }));

    private static int Id(string name) => Skills.Skills.Single(s => s.Name == name && s.Form is not SkillForm.InheritedUnique).Id;

    [Theory]
    [InlineData(2, 1, "滄海を越えしフーガ", "瑠璃色エスケイプ")]
    [InlineData(1, 2, "瑠璃色エスケイプ", "滄海を越えしフーガ")]
    public void 進化先のうち最も良いものを採用する(double second, double first, string adopted, string other)
    {
        var gain = Calculate(100202, (Id("脱出術"), 9), (Id("滄海を越えしフーガ"), second), (Id("瑠璃色エスケイプ"), first));

        var group = gain.Groups.Single(g => g.Adopted.AwakeningLevel == 3);
        Assert.Equal((adopted, other), (group.Adopted.Skill.Name, Assert.Single(group.Others).Skill.Name));

        // 進化元は数えない。
        Assert.Equal(2, gain.Total);
    }

    [Fact]
    public void 進化先が発動しなければ進化元を採用する()
    {
        var gain = Calculate(100202, (Id("脱出術"), 1.5));
        var group = gain.Groups.Single(g => g.Adopted.AwakeningLevel == 3);
        Assert.Equal(("脱出術", 1.5), (group.Adopted.Skill.Name, gain.Total));
        Assert.Equal(2, group.Others.Count);

        // 1 つでも発動すれば、進化先。0 バ身でも変わらない。
        gain = Calculate(100202, (Id("脱出術"), 1.5), (Id("滄海を越えしフーガ"), 0));
        group = gain.Groups.Single(g => g.Adopted.AwakeningLevel == 3);
        Assert.Equal(("滄海を越えしフーガ", 0), (group.Adopted.Skill.Name, gain.Total));

        // 進化元も発動しなければ 0。
        gain = Calculate(100202);
        Assert.Equal(0, gain.Total);
        Assert.All(gain.Groups.SelectMany(g => g.All), s => Assert.NotEqual(SkillForm.Rare, s.Skill.Form));
    }

    [Fact]
    public void 固有と進化だけを合計する()
    {
        // 食いしん坊と道悪○は覚醒、栄養補給は初期。
        var gain = Calculate(
            100101, (100011, 1), (Id("はらぺこ大将"), 0.5), (Id("夢叶える末脚"), 2), (Id("食いしん坊"), 8), (Id("道悪○"), 4), (Id("栄養補給"), 4));

        Assert.Equal(3.5, gain.Total);
        Assert.Equal(
            ["夢叶える末脚", "シューティングスター", "はらぺこ大将", "強襲のラン"],
            gain.Groups.Select(g => g.Adopted.Skill.Name));
        Assert.Equal([5, null, 3, 7], gain.Groups.Select(g => g.Adopted.AwakeningLevel));
    }

    [Fact]
    public void 星3以上の固有を使う()
    {
        var gain = Calculate(100701, (10071, 5), (100071, 1));

        Assert.Equal(1, gain.Total);
        Assert.DoesNotContain(gain.Groups.SelectMany(g => g.All), s => s.Skill.Id == 10071);
    }

    [Fact]
    public void 全員に固有と進化がある()
    {
        var gains = Calculator.CalculateAll(new Dictionary<int, SkillEvaluation>());

        Assert.Equal(Cards.Characters.Count, gains.Count);
        Assert.Equal(Cards.Characters.Count + 641, Calculator.OwnSkills.Count);
        Assert.Equal(641, gains.Values.SelectMany(g => g.Groups).SelectMany(g => g.All).Count(s => s.Skill.Form == SkillForm.Evolved));
        Assert.All(gains.Values, g => Assert.Single(g.Groups, x => x.Adopted.Skill.Form == SkillForm.Unique));
    }
}
