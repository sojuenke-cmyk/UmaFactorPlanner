using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Tests.Racing;

public class CourseCatalogTests
{
    private static readonly CourseCatalog Catalog = CourseCatalog.LoadDefault();

    [Fact]
    public void 全138コースを重複なく読み込める()
    {
        Assert.Equal(138, Catalog.Courses.Count);
        Assert.Equal(138, Catalog.Courses.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void 区間は正しい順で全長に収まる()
    {
        foreach (var course in Catalog.Courses)
        {
            Segment[] segments = [.. course.Corners, .. course.Straights, .. course.Slopes.Select(s => s.Segment)];
            Assert.All(segments, s => Assert.True(
                s.Start >= 0 && s.Start < s.End && s.End <= course.Distance, $"{course.Name} {s}"));
        }
    }

    [Fact]
    public void 区間の重なりは大井ダート1800mだけ()
    {
        var overlapped = Catalog.Courses.Where(c =>
        {
            Segment[] s = [.. c.Corners.Concat(c.Straights).OrderBy(x => x.Start)];
            return s.Zip(s.Skip(1)).Any(x => x.Second.Start < x.First.End);
        });

        Assert.Equal(["大井ダート1800m"], overlapped.Select(c => c.Name));
    }

    [Fact]
    public void 最後の区間は全長で終わる直線()
    {
        Assert.All(Catalog.Courses, c => Assert.Equal(c.Distance, c.Straights.Max(s => s.End)));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1700)]
    [InlineData(2400)]
    public void 函館のダートはダートとして扱う(int distance)
    {
        Assert.Single(Catalog.Courses, c => c.Track == "函館" && c.Surface == Surface.Dirt && c.Distance == distance);
    }

    [Fact]
    public void 修正したコースの値()
    {
        Assert.Equal(new Segment(1890, 2200), Catalog.Get("中山", Surface.Turf, 2200).Straights[^1]);
        Assert.Equal(new Segment(1650, 1890), Catalog.Get("中山", Surface.Turf, 2200).Corners[^1]);
        Assert.Equal([new(200, 1000, -1), new(1000, 1125, 1.5)], Catalog.Get("阪神", Surface.Dirt, 1200).Slopes);
        Assert.Equal(new Segment(0, 490), Catalog.Get("小倉", Surface.Turf, 2000).Straights[0]);
        Assert.Equal([new(0, 340), new(700, 1060), new(1409, 1700)], Catalog.Get("小倉", Surface.Dirt, 1700).Straights);
        Assert.Equal(new Segment(0, 341), Catalog.Get("デルマー", Surface.Turf, 2400).Straights[0]);
        Assert.DoesNotContain(Catalog.Courses, c => c.Track == "盛岡" && c.Distance == 2400);
    }

    [Fact]
    public void 裏付けのないコースは既定の検索に含めない()
    {
        Assert.True(Catalog.Get("サンタアニタパーク", Surface.Turf, 2000).IsVerified);
        Assert.Single(Catalog.Courses, c => !c.IsVerified);
    }
}
