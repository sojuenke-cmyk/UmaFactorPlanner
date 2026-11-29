using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Farming;
using UmaFactorPlanner.Core.Succession;

namespace UmaFactorPlanner.Tests.Succession;

public class PedigreePathTests
{
    private static readonly Factor Speed = new(FactorCatalog.LoadDefault().Get(1), 3);

    [Fact]
    public void 枠は31()
    {
        Assert.Equal(31, PedigreePath.All.Count);
        Assert.Equal(31, PedigreePath.All.Distinct().Count());
        Assert.Equal(["11", "12", "21", "22"], PedigreePath.GetGeneration(2));
    }

    [Fact]
    public void どの枠にも置ける()
    {
        var root = PedigreePath.All.Aggregate(
            new PedigreeNode(), (r, path) => PedigreePath.Update(r, path, n => n with { CharacterCardId = 100000 + path.Length }));

        Assert.All(PedigreePath.All, p => Assert.Equal(100000 + p.Length, PedigreePath.Get(root, p)?.CharacterCardId));
    }

    [Fact]
    public void 途中が空でも遠い枠に置ける()
    {
        var root = PedigreePath.Replace(new(), "1212", new() { Factors = [Speed] });

        Assert.Equal([Speed], PedigreePath.Get(root, "1212")!.Factors);
        Assert.NotNull(PedigreePath.Get(root, "121"));
        Assert.Null(PedigreePath.Get(root, "2"));
    }

    [Fact]
    public void 空にすると要らない途中の枠も消える()
    {
        var root = PedigreePath.Replace(new(), "1212", new() { Factors = [Speed] });

        Assert.True(PedigreePath.Replace(root, "1212", null).IsEmpty);

        // 中身のある枠は残る。
        root = PedigreePath.Update(root, "1", n => n with { CharacterCardId = 100101 });
        Assert.Equal(100101, PedigreePath.Replace(root, "1212", null).Parent1?.CharacterCardId);
        Assert.Null(PedigreePath.Replace(root, "1", null).Parent1);
    }

    [Fact]
    public void 中身だけ変えると継承元は残る()
    {
        var root = PedigreePath.Replace(new(), "1", new() { CharacterCardId = 100101, Parent1 = new() { CharacterCardId = 100201 } });

        root = PedigreePath.Update(root, "1", n => n with { CharacterCardId = 100301 });

        Assert.Equal((100301, 100201), (root.Parent1?.CharacterCardId, root.Parent1?.Parent1?.CharacterCardId));
    }

    [Fact]
    public void 所持は継承元も一緒に置く()
    {
        var owned = new OwnedUma
        {
            Id = Guid.NewGuid(),
            CharacterCardId = 100101,
            Factors = [Speed],
            Parent1 = new(100201, [Speed]),
            RegisteredAt = default,
        };

        var node = PedigreePath.FromOwned(owned);

        Assert.Equal((owned.Id, 100101, 100201), (node.OwnedId, node.CharacterCardId, node.Parent1?.CharacterCardId));
        Assert.Null(node.Parent2);

        // 最も遠い世代では、継承元を持たない。
        Assert.Null(PedigreePath.Trim(node, 0)!.Parent1);
        Assert.NotNull(PedigreePath.Trim(node, 1)!.Parent1);
    }

    [Fact]
    public void 遠すぎる枠には置けない()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PedigreePath.Replace(new(), "11111", new()));
    }
}
