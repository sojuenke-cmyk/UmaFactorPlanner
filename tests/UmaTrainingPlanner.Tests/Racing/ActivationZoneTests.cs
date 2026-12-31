using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Tests.Racing;

public class ActivationZoneTests
{
    private static readonly CourseCatalog Catalog = CourseCatalog.LoadDefault();
    private static readonly RaceCourse Longchamp = Catalog.Get("ロンシャン", Surface.Turf, 2400);

    [Fact]
    public void 参照値と同じ発動位置になる()
    {
        Assert.Equal(1000, ActivationZone.FinalThirdCorner(Longchamp).At(0));
        Assert.Equal(1417, ActivationZone.FinalCorner(Longchamp).At(0));
        Assert.Equal(1867, ActivationZone.FinalStraight(Longchamp).At(0));
        Assert.Equal(1600, ActivationZone.LateCorners(Longchamp).At(0));
        Assert.Equal(1617, ActivationZone.LateStraights(Longchamp).At(0));
        Assert.Equal(1600, ActivationZone.FinalCorner(Longchamp).From(Longchamp.FinalStart).At(0));
        Assert.Equal(400, ActivationZone.Nth(Longchamp, CourseFeature.Uphill, 1).At(0));
        Assert.Equal(1017, ActivationZone.Feature(Longchamp, CourseFeature.Downhill).At(0));
        Assert.Equal(1200, ActivationZone.Section(Longchamp, 13).At(0));
    }

    [Theory]
    [InlineData(0, 1600)]
    [InlineData(0.5, 1800)]
    [InlineData(1, 2000)]
    public void 割合で区間内の位置が決まる(double ratio, double expected)
    {
        Assert.Equal(expected, ActivationZone.Phase(Longchamp, RacePhase.Final).At(ratio)!.Value, 9);
    }

    [Fact]
    public void 終盤直線の途中の位置はコーナーに入らない()
    {
        double[] ratios = [0, 1 / 16.0, 1 / 8.0, 0.25, 0.5, 0.75];
        foreach (var course in Catalog.Courses)
        {
            var zone = ActivationZone.LateStraights(course);
            foreach (var ratio in ratios)
            {
                var position = zone.At(ratio)!.Value;
                Assert.True(course.Straights.Any(s => s.Contains(position)), $"{course.Name} {position}");
                Assert.True(position >= course.FinalStart);
            }
        }
    }

    [Fact]
    public void 無い地形は発動しない()
    {
        var straightCourse = Catalog.Get("新潟", Surface.Turf, 1000);

        Assert.Null(ActivationZone.FinalCorner(straightCourse).At(0));
        Assert.Null(ActivationZone.FinalThirdCorner(straightCourse).At(0));
        Assert.Null(ActivationZone.Nth(Longchamp, CourseFeature.Uphill, 2).At(0));
    }

    [Fact]
    public void 直線でもコーナーでもない区間には発動しない()
    {
        var course = Catalog.Get("京都", Surface.Turf, 1600, "外");

        Assert.Equal(200, ActivationZone.Feature(course, CourseFeature.Straight).At(0));
    }
}
