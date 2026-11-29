using System.IO;
using UmaFactorPlanner.Core.Cards;
using UmaFactorPlanner.Core.Factors;
using UmaFactorPlanner.Core.Importing;
using UmaFactorPlanner.Services;

namespace UmaFactorPlanner.Tests.Importing;

public sealed class ReceiptReaderTests : IDisposable
{
    private static readonly FactorCatalog Factors = FactorCatalog.LoadDefault();

    private static readonly CachedRenderer Renderer = new();

    private static readonly Factor[][] Umas =
    [
        [Factor("根性", 2), Factor("ダート", 1), Factor("グッときて♪Chu", 2), Factor("有馬記念", 3), Factor("中距離の遺伝子", 2)],
        [Factor("スピード", 3), Factor("芝", 3), Factor("勝利の鼓動", 1), Factor("日本ダービー", 2), Factor("右回り○", 1), Factor("アオハル点火・賢", 3)],
        [Factor("賢さ", 1), Factor("追込", 2), Factor("プランチャ☆ガナドール", 3), Factor("東の雄", 1)],
    ];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "UmaFactorPlannerTests", Guid.NewGuid().ToString("N"));

    private readonly FactorNameMatcher _matcher;
    private readonly ReceiptReader _reader;

    public ReceiptReaderTests()
    {
        _matcher = new(Factors, Renderer, new(_folder));
        _reader = new(_matcher, CardCatalog.LoadDefault());
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, true);
        }
    }

    private static Factor Factor(string name, int stars) => new(Factors.FindByName(name)!, stars);

    private static void AssertFactors(IEnumerable<Factor> expected, ReadUma actual) => Assert.Equal(
        expected.Select(f => (f.Definition.Name, f.Stars)),
        actual.ToFactors().Select(f => (f.Definition.Name, f.Stars)));

    [Theory]
    [InlineData(1, 86)]
    [InlineData(1.7, 86)]
    [InlineData(1, 130)]
    public void 三人分の因子と星を読む(double scale, double left)
    {
        var result = _reader.Read(ReceiptImage.Create(Umas, scale, left));

        AssertFactors(Umas[0], result.Self);
        Assert.Equal(2, result.Parents.Count);
        AssertFactors(Umas[1], result.Parents[0]);
        AssertFactors(Umas[2], result.Parents[1]);
        Assert.Equal((100402, 100601, 101401), (result.Self.CharacterCardId, result.Parents[0].CharacterCardId, result.Parents[1].CharacterCardId));
        Assert.Equal(
            Umas.SelectMany(u => u).Select(f => f.Definition.Color),
            result.Parents.Prepend(result.Self).SelectMany(u => u.Factors).Select(f => f.Cell.Color));
    }

    [Fact]
    public void 似た名前は候補に並ぶ()
    {
        var result = _reader.Read(ReceiptImage.Create([[Factor("スピード", 1), Factor("芝", 1), Factor("春の目覚め", 1)]]));

        var candidates = result.Self.Factors[^1].Candidates;
        Assert.Equal("春の目覚め", candidates[0].Factor.Name);
        Assert.Contains(candidates.Take(6), c => c.Factor.Name == "夏の目覚め");
        Assert.Empty(result.Parents);
        Assert.Null(result.Self.CharacterCardId);
    }

    [Fact]
    public void 所持のデータにする()
    {
        var owned = _reader.Read(ReceiptImage.Create(Umas)).ToOwned(100402, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        Assert.Equal((100402, 100601, 101401), (owned.CharacterCardId, owned.Parent1?.CharacterCardId, owned.Parent2?.CharacterCardId));
        Assert.Equal(Umas[1].Length, owned.Parent1?.Factors.Count);
    }

    [Fact]
    public void 確定した文字を覚えると似る度合いが上がる()
    {
        var image = ReceiptImage.Create(Umas);
        var before = _reader.Read(image).Self.Factors[3];

        _matcher.Learn(before.Text!, Factors.FindByName("有馬記念")!);
        var after = _reader.Read(image).Self.Factors[3];

        Assert.Equal("有馬記念", after.Best?.Name);
        Assert.True(after.Candidates[0].Score >= before.Candidates[0].Score);

        // 読み直しても覚えている。
        Assert.Single(new GlyphStore(_folder).Get('馬'));
    }

    [Fact]
    public void 因子の枠が無ければ例外()
    {
        var pixels = Enumerable.Repeat((byte)255, 100 * 100 * 4).ToArray();

        Assert.Throws<InvalidDataException>(() => _reader.Read(new(100, 100, pixels)));
    }

    [Fact]
    public void 四人以上なら例外()
    {
        Assert.Throws<InvalidDataException>(() => _reader.Read(ReceiptImage.Create([.. Umas, Umas[0]])));
    }

    [Fact]
    public void 覚える数には上限がある()
    {
        var store = new GlyphStore(_folder);
        for (var i = 1; i <= GlyphStore.Capacity + 2; i++)
        {
            store.Add('芝', new(new float[i * TextMask.Height], i, []));
        }

        Assert.Equal([3, 4, 5, 6], store.Get('芝').Select(m => m.Width));
        Assert.Equal([3, 4, 5, 6], new GlyphStore(_folder).Get('芝').Select(m => m.Width));
        Assert.Empty(store.Get('砂'));
    }

    [Fact]
    public void 壊れた文字のファイルは無視する()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, "829D-0.glyph"), [10, 1, 2]);
        File.WriteAllBytes(Path.Combine(_folder, "zzzz-0.glyph"), []);

        Assert.Empty(new GlyphStore(_folder).Get('芝'));
    }

    [Fact]
    public void 画像でないファイルは例外()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "a.png");
        File.WriteAllText(path, "画像ではない");

        Assert.Throws<InvalidDataException>(() => new WpfImageLoader().Load(path));
    }

    /// <summary>描画に時間がかかるので、テストの間で使い回す。</summary>
    private sealed class CachedRenderer : ITextRenderer
    {
        private readonly Lazy<IReadOnlyList<IReadOnlyList<TextMask>>> _masks =
            new(() => new WpfTextRenderer().RenderAll([.. Factors.Factors.Select(f => f.Name)]));

        public IReadOnlyList<IReadOnlyList<TextMask>> RenderAll(IReadOnlyList<string> texts) => _masks.Value;
    }
}
