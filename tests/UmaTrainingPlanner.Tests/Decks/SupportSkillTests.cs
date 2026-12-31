using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Decks;
using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Decks;

public class SupportSkillTests
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly SkillCatalog Skills = SkillCatalog.LoadDefault();
    private static readonly SupportSkillCalculator Calculator = new(Cards, Skills);

    private static Dictionary<int, SkillEvaluation> Evaluate(Func<Skill, double> getBashin) => Skills.Skills.ToDictionary(
        s => s.Id, s => new SkillEvaluation { Skill = s, CanActivate = true, Bashin = new(0, getBashin(s), 0, 0) });

    [Fact]
    public void 発動しなければ数えない()
    {
        var set = Calculator.Calculate(Cards.GetSupport(30028), new Dictionary<int, SkillEvaluation>());
        Assert.Equal(Cards.GetSupport(30028).HintSkillIds, set.Hints.Select(h => h.Skill.Id));
        Assert.Equal((0, 0), (set.Total, set.Counted.Count));
        Assert.NotEmpty(set.Events);
    }

    [Fact]
    public void イベントは選択肢を一つだけ数え同じ系統は一つにする()
    {
        foreach (var set in Calculator.CalculateAll(Evaluate(s => s.Form == SkillForm.Rare ? 2 : 1)).Values)
        {
            Assert.All(set.Events, e => Assert.True(e.Choices.Count(c => c.IsAdopted) <= 1));
            var groups = set.Counted.Select(id => Skills.Get(id).GroupId).ToArray();
            Assert.Equal(groups.Distinct().Count(), groups.Length);
            Assert.Equal(set.Counted.Sum(id => Skills.Get(id).Form == SkillForm.Rare ? 2 : 1), set.Total, 9);
        }
    }

    [Fact]
    public void ヒントの丸には二重丸が続く()
    {
        var hints = Cards.Supports.SelectMany(c => Calculator.Calculate(c, new Dictionary<int, SkillEvaluation>()).Hints).ToArray();
        Assert.Contains(hints, h => h.Upper is not null);
        Assert.All(hints.Where(h => h.Upper is not null), h =>
            Assert.Equal(h.Skill.Name.Replace('○', '◎'), h.Upper!.Skill.Name));
    }
}
