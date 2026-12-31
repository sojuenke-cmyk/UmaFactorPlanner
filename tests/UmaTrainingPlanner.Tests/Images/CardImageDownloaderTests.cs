using System.IO;
using System.Net;
using System.Net.Http;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Tests.Images;

public sealed class CardImageDownloaderTests : IDisposable
{
    private static readonly CardCatalog Full = CardCatalog.LoadDefault();

    // 衣装の ID がカードの ID と違うものを含める。
    private static readonly CardCatalog Catalog =
        new([Full.GetCharacter(100101), Full.GetCharacter(104002)], [Full.GetSupport(30028)]);

    private static readonly ImageSources Sources = ImageSources.LoadDefault() with { IntervalMilliseconds = 0 };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "UmaTrainingPlanner.Tests", Guid.NewGuid().ToString("N"));
    private readonly StubHandler _handler = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task 不足分だけを取得して保存する()
    {
        var store = CreateStore();
        Directory.CreateDirectory(Path.GetDirectoryName(store.GetCharacterPath(100101))!);
        await File.WriteAllBytesAsync(store.GetCharacterPath(100101), CreatePng());

        var result = await CreateDownloader(store).DownloadMissingAsync();

        Assert.Equal(new(ImageDownloadStatus.Completed, 2, 0), result);
        Assert.Equal(
            [
                "https://static.kouryaku.tools/umamusume/images/cards/104043/chara_stand.png",
                "https://static.kouryaku.tools/umamusume/images/supports/30028/thumb.png",
            ],
            _handler.Requests);
        Assert.True(File.Exists(store.GetCharacterPath(104002)));
        Assert.True(File.Exists(store.GetSupportPath(30028)));
        Assert.Empty(store.GetMissing());
    }

    [Fact]
    public async Task 揃っていれば通信しない()
    {
        var store = CreateStore();
        await CreateDownloader(store).DownloadMissingAsync();
        _handler.Requests.Clear();

        var result = await CreateDownloader(store).DownloadMissingAsync();

        Assert.Equal(new(ImageDownloadStatus.Completed, 0, 0), result);
        Assert.Empty(_handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task 拒否されたらすぐに止める(HttpStatusCode status)
    {
        _handler.Respond = _ => new(status);

        var result = await CreateDownloader(CreateStore()).DownloadMissingAsync();

        Assert.Equal(ImageDownloadStatus.Refused, result.Status);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task 無い画像は飛ばして続ける()
    {
        _handler.Respond = r => r.RequestUri!.AbsolutePath.Contains("104043")
            ? new(HttpStatusCode.NotFound)
            : StubHandler.CreateOk(CreatePng());
        var store = CreateStore();

        var result = await CreateDownloader(store).DownloadMissingAsync();

        Assert.Equal(new(ImageDownloadStatus.Completed, 2, 1), result);
        Assert.Single(store.GetMissing());
    }

    [Fact]
    public async Task 壊れた画像は保存しない()
    {
        _handler.Respond = _ => StubHandler.CreateOk(CreatePng()[..^4]);
        var store = CreateStore();

        var result = await CreateDownloader(store).DownloadMissingAsync();

        Assert.Equal(new(ImageDownloadStatus.Completed, 0, 3), result);
        Assert.Equal(3, store.GetMissing().Count);
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task つながらなければ止める()
    {
        _handler.Respond = _ => throw new HttpRequestException();

        var result = await CreateDownloader(CreateStore()).DownloadMissingAsync();

        Assert.Equal(new(ImageDownloadStatus.Unreachable, 0, 3), result);
    }

    [Fact]
    public async Task 中断しても次回に続きから取得できる()
    {
        using var cancellation = new CancellationTokenSource();
        var store = CreateStore();
        _handler.Respond = _ =>
        {
            cancellation.Cancel();
            return StubHandler.CreateOk(CreatePng());
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateDownloader(store).DownloadMissingAsync(null, cancellation.Token));
        _handler.Respond = _ => StubHandler.CreateOk(CreatePng());

        await CreateDownloader(store).DownloadMissingAsync();

        Assert.Empty(store.GetMissing());
        Assert.Empty(Directory.GetFiles(_root, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ViewModelは結果を表示する()
    {
        var viewModel = new ImageUpdateViewModel(CreateDownloader(CreateStore()));

        await viewModel.UpdateCommand.ExecuteAsync(null);

        Assert.Equal("画像を 3 件取得しました", viewModel.Message);
    }

    private static byte[] CreatePng() =>
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        .. new byte[64],
        0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
    ];

    private CardImageStore CreateStore() => new(_root, Catalog, Sources);

    private CardImageDownloader CreateDownloader(CardImageStore store) =>
        new(new HttpClient(_handler), store, Sources, TimeProvider.System);

    private sealed class StubHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => CreateOk(CreatePng());

        public static HttpResponseMessage CreateOk(byte[] data) =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(Respond(request));
        }
    }
}
