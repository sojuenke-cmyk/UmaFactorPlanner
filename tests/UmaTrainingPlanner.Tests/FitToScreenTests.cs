using System.Windows;
using UmaTrainingPlanner.Views;

namespace UmaTrainingPlanner.Tests;

public class FitToScreenTests
{
    [Theory]
    // 収まるなら、大きさはそのままで中央に置く。
    [InlineData(0, 0, 1920, 1032, 100, 16, 1720, 1000)]
    // 狭ければ、画面の大きさにする。150% 表示の 1920×1080 など。
    [InlineData(0, 0, 1280, 672, 0, 0, 1280, 672)]
    // 高さだけ足りない。
    [InlineData(0, 0, 1920, 860, 100, 0, 1720, 860)]
    // タスクバーが左や上にある。
    [InlineData(60, 40, 1860, 1040, 130, 60, 1720, 1000)]
    public void 画面に収める(double left, double top, double width, double height, double x, double y, double w, double h) =>
        Assert.Equal(new Rect(x, y, w, h), FitToScreen.Fit(new(left, top, width, height), new(1720, 1000)));
}
