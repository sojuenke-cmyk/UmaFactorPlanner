using System.IO;
using UmaTrainingPlanner.Core.Importing;
using UmaTrainingPlanner.Services;

namespace UmaTrainingPlanner.Tests.Importing;

public sealed class FactorReaderTests
{
    internal static readonly DrawnFactor[][] People =
    [
        [Blue("根性", 2), Red("ダート", 1), Green("グッときて♪Chu", 2), White("有馬記念", 3), White("中距離の遺伝子", 2)],
        [
            Blue("スピード", 3), Red("芝", 3), Green("勝利の鼓動", 1), White("日本ダービー", 2), White("右回り○", 1), White("アオハル点火・賢", 3),
            White("自信家", 2), White("折れない心", 1), White("春の目覚め", 1), White("しとやかな足取り", 2), White("戦略家", 3), White("阿吽の呼吸", 1),
        ],
        [
            Blue("賢さ", 1), Red("追込", 2), Green("プランチャ☆ガナドール", 3), White("東の雄", 1), White("右回り○", 2), White("ペースアップ", 1),
            White("ウマ好み", 1), White("押し切り準備", 2), White("地の加護", 2),
        ],
    ];

    private readonly FactorReader _reader = new(SharedMatcher.Instance);

    private static DrawnFactor Blue(string name, int stars) => new(FactorColor.Blue, name, stars);

    private static DrawnFactor Red(string name, int stars) => new(FactorColor.Red, name, stars);

    private static DrawnFactor Green(string name, int stars) => new(FactorColor.Green, name, stars);

    private static DrawnFactor White(string name, int stars) => new(FactorColor.White, name, stars);

    /// <summary>白因子は名前と星、他は色と星が合うか。</summary>
    private void AssertRead(IReadOnlyList<IReadOnlyList<DrawnFactor>> expected) => Assert.Equal(
        expected.Select(p => p.Select(f => (f.Color, f.Stars, Name: f.Color == FactorColor.White ? f.Name : null))),
        _reader.Sections.Select(p => p.Select(f => (f.Color, f.Stars, Name: f.Best?.Name))));

    [Theory]
    [InlineData(1, 86)]
    [InlineData(2.06, 86)]
    [InlineData(1, 130)]
    public void 結合した画像から三人分を読む(double scale, double left)
    {
        _reader.ReadImage(SheetImage.Create(People, scale, left));

        AssertRead(People);
        Assert.True(_reader.HasStart);
    }

    [Fact]
    public void スクロールした画面をつなげる()
    {
        var sheet = SheetImage.Create(People, 2.06);
        var height = 640;

        Assert.Equal(ScanResult.Added, _reader.AddScreen(Screen(0)));
        Assert.Equal(ScanResult.Unchanged, _reader.AddScreen(Screen(0)));
        for (var y = 137; y < sheet.Height - height; y += 137)
        {
            Assert.NotEqual(ScanResult.NotConnected, _reader.AddScreen(Screen(y)));
        }

        _reader.AddScreen(Screen(sheet.Height - height));
        AssertRead(People);

        // 戻しても増えない。
        Assert.Equal(ScanResult.Unchanged, _reader.AddScreen(Screen(400)));
        AssertRead(People);

        PixelImage Screen(int y) => sheet.Crop(0, y, sheet.Width, height);
    }

    [Fact]
    public void 途中から始めても上へ戻せばそろう()
    {
        var sheet = SheetImage.Create(People);
        _reader.AddScreen(sheet.Crop(0, 200, sheet.Width, 320));
        _reader.AddScreen(sheet.Crop(0, 100, sheet.Width, 320));
        Assert.False(_reader.HasStart);

        _reader.AddScreen(sheet.Crop(0, 0, sheet.Width, 320));

        Assert.True(_reader.HasStart);
        Assert.Equal(People[0].Length, _reader.Sections[0].Count);
    }

    [Fact]
    public void 重ならない画面はつなげない()
    {
        var sheet = SheetImage.Create(People);
        _reader.AddScreen(sheet.Crop(0, 0, sheet.Width, 200));
        var count = _reader.Sections.Sum(s => s.Count);

        Assert.Equal(ScanResult.NotConnected, _reader.AddScreen(sheet.Crop(0, 500, sheet.Width, 200)));
        Assert.Equal(count, _reader.Sections.Sum(s => s.Count));

        _reader.Clear();
        Assert.Empty(_reader.Sections);
    }

    [Fact]
    public void 下の端がどこで切れても読み終わる()
    {
        var sheet = SheetImage.Create(People, 2);
        for (var height = 300; height < 400; height++)
        {
            var rows = FactorSheet.Analyze(sheet.Crop(0, 0, sheet.Width, height), isWindow: true)!.Rows;

            Assert.InRange(rows.Count, 2, 3);
            Assert.All(rows.SelectMany(r => r).Zip(People[0]), x => Assert.Equal(x.Second.Stars, x.First.Stars));
        }
    }

    [Fact]
    public void 一覧の上に枠と似た灰色の部分があっても読める()
    {
        // ゲームの画面では、ウマ娘の絵などが、枠より少し高い灰色の部分に見えることがある。
        var sheet = SheetImage.Create(People, 2);
        var pixels = sheet.GetPixels();
        for (var y = 20; y < 20 + 72; y++)
        {
            Array.Fill(pixels, (byte)224, y * sheet.Width * 4, sheet.Width * 4);
        }

        var rows = FactorSheet.Analyze(new(sheet.Width, sheet.Height, pixels), isWindow: true)!.Rows;

        Assert.Equal(People.Sum(p => p.Length), rows.Sum(r => r.Count));
    }

    [Fact]
    public void 因子の画面でなければ何も読まない()
    {
        var blank = new PixelImage(100, 100, [.. Enumerable.Repeat((byte)255, 100 * 100 * 4)]);

        Assert.Equal(ScanResult.NoFactors, _reader.AddScreen(blank));
        Assert.Throws<InvalidDataException>(() => _reader.ReadImage(blank));
    }

    [Fact]
    public void 似た名前は候補に並ぶ()
    {
        _reader.ReadImage(SheetImage.Create([[Blue("スピード", 1), Red("芝", 1), White("春の目覚め", 1)]]));

        var candidates = _reader.Sections[0][2].Candidates;
        Assert.Equal("春の目覚め", candidates[0].Factor.Name);
        Assert.Contains(candidates.Take(6), c => c.Factor.Name == "夏の目覚め");
    }

    [Fact]
    public void 白因子の名前はスキルと他の一覧からなる()
    {
        var names = SharedMatcher.Names.Names;

        Assert.Equal(names.Count, names.Select(n => n.Name).Distinct().Count());
        Assert.Equal(200012, names.Single(n => n.Name == "右回り○").SkillId);
        Assert.Null(names.Single(n => n.Name == "有馬記念").SkillId);
        Assert.Equal(462, names.Count(n => n.SkillId is not null));
    }

    [Fact]
    public void 画像でないファイルは例外()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "画像ではない");
            Assert.Throws<InvalidDataException>(() => new WpfImageLoader().Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
