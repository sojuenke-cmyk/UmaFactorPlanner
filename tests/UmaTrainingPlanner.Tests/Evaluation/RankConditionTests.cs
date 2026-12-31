using UmaTrainingPlanner.Core.Evaluation;
using UmaTrainingPlanner.Core.Skills;

namespace UmaTrainingPlanner.Tests.Evaluation;

public class RankConditionTests
{
    [Theory]
    [InlineData("order_rate<=50", 1, 5, 1, 6)]
    [InlineData("order_rate>50", 6, 9, 7, 12)]
    [InlineData("order_rate>=40", 4, 9, 5, 12)]
    [InlineData("order_rate>=40&order_rate<=80", 4, 7, 5, 10)]
    [InlineData("order_rate<=40", 1, 4, 1, 5)]
    [InlineData("order_rate>=20&order_rate<=70", 2, 6, 2, 8)]
    [InlineData("order_rate<=75", 1, 7, 1, 9)]
    [InlineData("order>=2&order_rate<=50", 2, 5, 2, 6)]
    [InlineData("order<=3", 1, 3, 1, 3)]
    [InlineData("order==1@order_rate<=50&is_overtake==1", 1, 5, 1, 6)]
    public void 割合を順位に直す(string condition, int cmFrom, int cmTo, int lohFrom, int lohTo)
    {
        var rank = new RankCondition(SkillCondition.Parse(condition).Groups);

        Assert.Equal(Enumerable.Range(cmFrom, cmTo - cmFrom + 1), rank.Get(RankCondition.ChampionsMeetingRunners)!.Ranks);
        Assert.Equal(Enumerable.Range(lohFrom, lohTo - lohFrom + 1), rank.Get(RankCondition.LeagueOfHeroesRunners)!.Ranks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("phase==2")]
    [InlineData("order>=1")]
    [InlineData("order_rate<=50@phase==2")]
    [InlineData("change_order_onetime<0")]
    public void 順位を問わない(string condition) => Assert.Null(new RankCondition(SkillCondition.Parse(condition).Groups).Get(9));

    [Fact]
    public void 順位を保ち続ける()
    {
        var rank = new RankCondition(SkillCondition.Parse("order<=3&order_rate_in20_continue==1").Groups).Get(9)!;
        Assert.Equal([1, 2], rank.Ranks);
        Assert.True(rank.IsKept);
        Assert.Equal([4, 5, 6, 7, 8, 9], new RankCondition(SkillCondition.Parse("order_rate_out40_continue==1").Groups).Get(9)!.Ranks);
    }
}
