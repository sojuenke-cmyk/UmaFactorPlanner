using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Training;

namespace UmaTrainingPlanner.Tests.Training;

public class TrainingCalculatorTests
{
    private static readonly CardCatalog Cards = CardCatalog.LoadDefault();
    private static readonly TrainingCatalog Catalog = TrainingCatalog.LoadDefault();
    private static readonly TrainingCalculator Calculator = new(Catalog);

    /// <summary>実測に使われた編成と、性能解放の段階。</summary>
    private static readonly (SupportCard Card, int Stage)[] Deck =
    [
        (Find("[いとどめでたき、まつりかな]"), 4), (Find("[心覚えし、京の華]"), 4), (Find("[その執念は怒濤が如く]"), 4),
        (Find("[As if Guided]"), 4), (Find("[Innovator]"), 4), (Find("[Time of Departure]"), 0),
    ];

    private static SupportCard Find(string title) => Cards.Supports.Single(c => c.Title == title);

    private static int[] Parse(string values) => [.. values.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)];

    private static TrainingGains ParseGains(string values) => Parse(values) is [var a, var b, var c, var d, var e, var f]
        ? new(a, b, c, d, e, f) : throw new ArgumentException(values);

    private static TrainingRequest Create(int scenarioId, TrainingType type, string option = "Lv1") => new()
    {
        ScenarioId = scenarioId,
        Type = type,
        Option = Catalog.Find(scenarioId)!.Get(type).Single(o => o.Name == option),
    };

    /// <summary>駿大祭のゲーム画面で確かめられている値(初うらら♪さくさくら・ハルウララ)。</summary>
    [Theory]
    [InlineData(TrainingType.Stamina, "Lv1", Mood.Normal, "2", "",
        "40 40 40 40 40 40", "1 1 1 1 1", "", 0, false,
        "0 12 0 3 0 10", "0 0 0 0 0 0")]
    [InlineData(TrainingType.Guts, "Lv1", Mood.Normal, "3 4", "",
        "40 40 40 40 40 40", "1 1 1 1 1", "", 0, false,
        "2 0 3 18 0 15", "0 0 0 0 0 0")]
    [InlineData(TrainingType.Power, "Lv1", Mood.Normal, "1 2 3 5", "",
        "40 40 40 40 40 40", "1 1 1 1 1", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, false,
        "0 13 21 0 0 27", "0 0 0 0 0 0")]
    [InlineData(TrainingType.Guts, "Lv1", Mood.Normal, "", "0 3 4",
        "40 40 40 40 40 40", "1 1 1 1 1", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, false,
        "2 0 2 15 0 8", "0 0 0 3 0 1")]
    [InlineData(TrainingType.Speed, "演目稽古 ジュニア", Mood.Great, "0 1 3 4", "0",
        "40 40 40 40 40 40", "1 1 1 1 1", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, false,
        "44 0 10 0 0 44", "11 10 10 10 10 8")]
    [InlineData(TrainingType.Speed, "演目稽古 ジュニア", Mood.Great, "1 3", "0",
        "100 100 100 100 40 40", "2 1 2 1 1", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, false,
        "67 0 25 0 0 55", "12 10 10 10 10 15")]
    [InlineData(TrainingType.Speed, "Lv1", Mood.Great, "1 3 5", "3",
        "100 100 100 100 40 40", "3 2 3 3 2", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, true,
        "60 0 24 0 0 60", "3 0 1 0 0 3")]
    [InlineData(TrainingType.Speed, "演目稽古 ジュニア", Mood.Great, "0 1 2 3", "0",
        "100 100 100 100 40 40", "3 3 3 3 3", "Speed=Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Bond", 0, false,
        "99 0 35 0 0 93", "13 10 11 10 10 32")]
    [InlineData(TrainingType.Stamina, "演目稽古 クラシック以降", Mood.Great, "2 3", "1 4",
        "100 100 100 100 100 40", "4 3 4 3 3", "Speed=Focus<Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Diligence<Bond", 5, false,
        "0 65 0 30 0 49", "10 40 10 15 10 26")]
    [InlineData(TrainingType.Guts, "演目稽古 クラシック以降", Mood.Great, "0 2", "3 3 4",
        "100 100 100 100 100 40", "4 4 4 3 3", "Speed=Focus<Specialty Stamina=Hint Power=Energy Guts=Assist Wisdom=Diligence<Bond", 5, false,
        "8 0 4 54 0 30", "13 10 11 47 10 23")]
    [InlineData(TrainingType.Stamina, "演目稽古 クラシック以降", Mood.Great, "0 1 2 4", "1",
        "100 100 100 100 100 40", "6 6 6 6 6", "Speed=Focus<Specialty Stamina=Energy Power=Hint Guts=Assist Wisdom=Diligence<Bond", 5, true,
        "0 91 0 41 0 79", "10 64 10 21 10 80")]
    [InlineData(TrainingType.Speed, "Lv4", Mood.Great, "1", "2 1",
        "100 100 100 100 100 40", "7 7 6 6 6", "Speed=Fortitude<Energy Stamina=Cooperation<Assist Power=Focus<Specialty Guts=Diligence<Bond Wisdom=Dual<Hint", 10, false,
        "36 0 11 0 0 22", "10 0 1 0 0 3")]
    [InlineData(TrainingType.Stamina, "Lv3", Mood.Great, "0 2 3", "",
        "100 100 100 100 100 40", "7 7 6 6 6", "Speed=Fortitude<Energy Stamina=Cooperation<Assist Power=Focus<Specialty Guts=Diligence<Bond Wisdom=Dual<Hint", 10, false,
        "0 45 0 18 0 39", "0 7 0 3 0 6")]
    [InlineData(TrainingType.Wisdom, "Lv4", Mood.Great, "4 5", "1 0 4",
        "100 100 100 100 100 40", "7 7 6 6 6", "Speed=Fortitude<Energy Stamina=Cooperation<Assist Power=Focus<Specialty Guts=Diligence<Bond Wisdom=Dual<Hint", 10, false,
        "8 0 0 0 41 26", "2 0 0 0 11 4")]
    public void 駿大祭の実測と合う(
        TrainingType type, string option, Mood mood, string supports, string guests, string bonds, string levels, string teachings,
        int bonus, bool isSupporting, string lower, string upper)
    {
        var performances = Catalog.Festival.Assign([.. Deck.Select(d => d.Card)]);
        var bond = Parse(bonds);
        var result = Calculator.Calculate(Create(15, type, option) with
        {
            Supports = [.. Parse(supports).Select(i => new TrainingSupport(Deck[i].Card, Deck[i].Stage, bond[i], Performance: performances[i]))],
            Guests = [.. Parse(guests).Select(g => (TrainingType?)g)],
            Growth = Cards.Characters.Single(c => c.Title == "[初うらら♪さくさくら]").Growth,
            Mood = mood,
            Situation = new() { DeckTypes = [.. Deck.Select(d => d.Card.Type)], TotalBond = bond.Sum(), TotalTrainingLevel = 5 },
            Festival = new()
            {
                Levels = Parse(levels).Index().ToDictionary(x => (TrainingType)x.Index, x => x.Item),
                Teachings = teachings.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => t.Split('=', '<')).ToDictionary(
                    t => Enum.Parse<TrainingType>(t[0]),
                    t => new TeachingSlot(Enum.Parse<TeachingKind>(t[1]), t.Length > 2 ? Enum.Parse<TeachingKind>(t[2]) : null)),
                BonusFriendship = bonus,
                IsSupporting = isSupporting,
            },
        });

        Assert.Equal((ParseGains(lower), ParseGains(upper)), (result.Base, result.Scenario));
    }

    [Fact]
    public void 参加者がいなければ基本の値になる()
    {
        foreach (var scenario in ScenarioCatalog.LoadDefault().Scenarios)
        {
            foreach (var type in TrainingTypes.All)
            {
                foreach (var option in Catalog.Find(scenario.Id)!.Get(type).Where(o => !o.IsPractice))
                {
                    var result = Calculator.Calculate(Create(scenario.Id, type, option.Name) with { Mood = Mood.Normal });
                    Assert.Equal(ParseGains(string.Join(' ', option.Gains.Take(6))), result.Base);
                    Assert.Equal((default, option.Energy, false), (result.Scenario, result.Energy, result.IsFriendship));
                }
            }
        }
    }

    [Fact]
    public void 上昇量は上限で止まる()
    {
        var support = new TrainingSupport(Find("[迫る熱に押されて]"));
        var result = Calculator.Calculate(Create(1, TrainingType.Speed, "Lv5") with { Supports = [support, support, support, support, support] });
        Assert.Equal(100, result.Base.Speed);
    }

    [Fact]
    public void 友人は友情トレーニングにならずグループは情熱のときだけ()
    {
        var friend = Cards.Supports.First(c => c.Type == SupportType.Friend);
        var group = Cards.Supports.First(c => c.Type == SupportType.Group);
        Assert.All(TrainingTypes.All, t => Assert.False(new TrainingSupport(friend, IsPassionate: true).IsFriendship(t, 80)));
        Assert.False(new TrainingSupport(group).IsFriendship(TrainingType.Speed, 80));
        Assert.True(new TrainingSupport(group, IsPassionate: true).IsFriendship(TrainingType.Speed, 80));
    }

    [Theory]
    [InlineData(SupportRarity.SSR, 0, 30)]
    [InlineData(SupportRarity.SSR, 4, 50)]
    [InlineData(SupportRarity.SR, 0, 25)]
    [InlineData(SupportRarity.SR, 4, 45)]
    [InlineData(SupportRarity.R, 4, 40)]
    public void 性能解放の段階から効果の表の位置を決める(SupportRarity rarity, int stage, int level) =>
        Assert.Equal(level, SupportPerformance.GetLevel(rarity, stage));

    [Fact]
    public void 固有効果は条件を満たしたときだけ付く()
    {
        // 絆 80 以上でスピードボーナス 2。
        var card = Cards.GetSupport(30037);
        Assert.Equal(0, SupportPerformance.GetConditionalUnique(card, SupportEffectTypes.Speed, 79, new()));
        Assert.Equal(2, SupportPerformance.GetConditionalUnique(card, SupportEffectTypes.Speed, 80, new()));

        // 速度スキル 1 つごとにトレーニング効果 4、5 つまで。
        card = Cards.GetSupport(30134);
        Assert.Equal([0, 8, 20, 20], new[] { 0, 2, 5, 9 }.Select(n =>
            SupportPerformance.GetConditionalUnique(card, SupportEffectTypes.Training, 0, new() { SpeedSkills = n })));

        // 体力が多いほど大きく、20 まで。
        card = Cards.GetSupport(30115);
        Assert.Equal([20, 10, 0], new[] { 120, 50, 0 }.Select(n =>
            SupportPerformance.GetConditionalUnique(card, SupportEffectTypes.Training, 0, new() { Energy = n })));
    }

    [Fact]
    public void 担当演目はリンクと得意から決まり溢れたら別に回る()
    {
        SupportCard Speed(int index) => Cards.Supports
            .Where(c => c.Type == SupportType.Speed && !Catalog.Festival.Performances.Any(p => p.LinkCharacterIds.Intersect(c.CharacterIds).Any())).ElementAt(index);
        var scarlet = Cards.Supports.First(c => c.CharacterIds.Contains(1009) && c.Type != SupportType.Speed);
        var friend = Cards.Supports.First(c => c.Type == SupportType.Friend);

        Assert.Equal(
            [TrainingType.Speed, TrainingType.Guts, TrainingType.Speed, null],
            Catalog.Festival.Assign([Speed(0), Speed(1), scarlet, friend]));
    }
}
