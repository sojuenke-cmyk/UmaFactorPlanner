using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Succession;

namespace UmaTrainingPlanner.Tests.Succession;

public class PedigreeTests
{
    private static readonly PedigreeCalculator Calculator =
        new(CardCatalog.LoadDefault(), AffinityCalculator.LoadDefault(), SuccessionParameters.LoadDefault());

    private static PedigreeNode Red(int stars, AptitudeKind kind = AptitudeKind.Dirt) => new() { Red = new(kind, stars) };

    /// <summary>継承元 6 人に、合計が指定の星になるように赤因子を置く。</summary>
    private static PedigreeNode WithStars(int stars)
    {
        PedigreeNode? Take()
        {
            var take = Math.Min(3, stars);
            stars -= take;
            return take > 0 ? Red(take) : null;
        }

        var (a, b) = (Take() ?? new(), Take() ?? new());
        return new()
        {
            // スペシャルウィーク。ダート G。
            CharacterCardId = 100101,
            Red = new(AptitudeKind.Dirt, 3),
            Parent1 = a with { Parent1 = Take(), Parent2 = Take() },
            Parent2 = b with { Parent1 = Take(), Parent2 = Take() },
        };
    }

    [Theory]
    [InlineData(0, Aptitude.G, GeneOutlook.None)]
    [InlineData(1, Aptitude.F, GeneOutlook.None)]
    [InlineData(4, Aptitude.E, GeneOutlook.None)]
    [InlineData(6, Aptitude.E, GeneOutlook.Chance)]
    [InlineData(7, Aptitude.D, GeneOutlook.Chance)]
    [InlineData(10, Aptitude.C, GeneOutlook.Chance)]
    [InlineData(12, Aptitude.C, GeneOutlook.Certain)]
    [InlineData(18, Aptitude.C, GeneOutlook.Certain)]
    public void 適性と遺伝子は継承元の赤因子の星で決まる(int stars, Aptitude expected, GeneOutlook gene)
    {
        var dirt = Calculator.GetAptitudes(WithStars(stars)).Single(a => a.Kind == AptitudeKind.Dirt);

        // 本人の赤因子は数えない。
        Assert.Equal((Aptitude.G, expected, stars, gene), (dirt.Base, dirt.Result, dirt.Stars, dirt.Gene));
        Assert.Equal(stars > 0, dirt.IsRaised);
    }

    [Fact]
    public void 開始時の適性はAまで()
    {
        var node = new PedigreeNode { CharacterCardId = 100101, Parent1 = Red(3, AptitudeKind.Mile), Parent2 = Red(3, AptitudeKind.Mile) };
        node = node with { Parent1 = node.Parent1! with { Parent1 = Red(3, AptitudeKind.Mile), Parent2 = Red(3, AptitudeKind.Mile) } };

        // マイル C。星 12。
        Assert.Equal(Aptitude.A, Calculator.GetAptitudes(node).Single(a => a.Kind == AptitudeKind.Mile).Result);
        Assert.Equal(Aptitude.A, Calculator.GetAptitudes(node).Single(a => a.Kind == AptitudeKind.Turf).Result);
    }

    [Fact]
    public void ウマ娘が未定でも遺伝子は分かる()
    {
        var aptitude = Calculator.GetAptitudes(WithStars(12) with { CharacterCardId = null }).Single(a => a.Kind == AptitudeKind.Dirt);

        Assert.Null(aptitude.Result);
        Assert.Equal(GeneOutlook.Certain, aptitude.Gene);
        Assert.Null(Calculator.GetAffinity(new()));
    }

    [Fact]
    public void 相性は育成ウマ娘から祖父母までで決まる()
    {
        PedigreeNode Node(int card, PedigreeNode? a = null, PedigreeNode? b = null) => new() { CharacterCardId = card, Parent1 = a, Parent2 = b };
        var root = Node(100101, Node(101601, Node(101501), Node(100801)), Node(106001, Node(100701), Node(101301, Node(100201))));

        Assert.Equal(212, Calculator.GetAffinity(root)?.Total);
        Assert.Equal(37, Calculator.GetPair(100101, 101601));
        Assert.Equal(0, Calculator.GetPair(100101, 100102));
    }

    [Fact]
    public void 選べない組み合わせ()
    {
        PedigreeNode Node(int card, int parent1, int parent2) => new()
        {
            CharacterCardId = card,
            Parent1 = new() { CharacterCardId = parent1 },
            Parent2 = new() { CharacterCardId = parent2 },
        };

        // 衣装違いも同じウマ娘。
        Assert.Equal([PedigreeProblem.ParentIsChild], Calculator.GetProblems(Node(100101, 100102, 100201)));
        Assert.Equal([PedigreeProblem.SameParents], Calculator.GetProblems(Node(100101, 100201, 100202)));
        Assert.Empty(Calculator.GetProblems(Node(100101, 100201, 100301)));
        Assert.Empty(Calculator.GetProblems(new()));
    }

    [Fact]
    public void 枠は31でどこにも置ける()
    {
        string[] all = [.. Enumerable.Range(0, PedigreePath.MaxGeneration + 1).SelectMany(PedigreePath.GetGeneration)];
        Assert.Equal(31, all.Distinct().Count());

        var root = all.Aggregate(new PedigreeNode(), (r, path) => PedigreePath.Update(r, path, n => n with { CharacterCardId = 100000 + path.Length }));

        Assert.All(all, p => Assert.Equal(100000 + p.Length, PedigreePath.Get(root, p)?.CharacterCardId));
        Assert.Throws<ArgumentOutOfRangeException>(() => PedigreePath.Replace(root, "11111", new()));
    }

    [Fact]
    public void 空にすると要らない途中の枠も消える()
    {
        var root = PedigreePath.Replace(new(), "1212", Red(3));
        Assert.NotNull(PedigreePath.Get(root, "121"));
        Assert.True(PedigreePath.Replace(root, "1212", null).IsEmpty);

        root = PedigreePath.Update(root, "1", n => n with { CharacterCardId = 100101 });
        Assert.Equal(100101, PedigreePath.Replace(root, "1212", null).Parent1?.CharacterCardId);
        Assert.NotNull(PedigreePath.Get(root, "1212"));
    }

    [Fact]
    public void コピーは継承元も写し遠すぎるものは切り落とす()
    {
        var from = new PedigreeNode { CharacterCardId = 100101, Parent1 = Red(3) with { Parent1 = Red(2) } };

        Assert.Equal(2, PedigreePath.Get(PedigreePath.Replace(new(), "22", from), "2211")?.Red?.Stars);
        Assert.Null(PedigreePath.Get(PedigreePath.Replace(new(), "222", from), "2221")!.Parent1);
        Assert.Null(PedigreePath.Get(PedigreePath.Replace(new(), "2222", from), "2222")!.Parent1);
    }
}
