using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using UmaTrainingPlanner.Core.Updates;
using UmaTrainingPlanner.Services;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Tests.Updates;

public sealed class DataUpdaterTests : IDisposable
{
    private const string ReleaseUrl = "https://github.com/owner/repo/releases/download/";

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
    public void 同梱データの版と形式()
    {
        Assert.Equal(DataPackage.SupportedFormat, DataPackage.Embedded.Format);
        Assert.True(DataPackage.IsVersion(DataPackage.Embedded.Version));
        Assert.StartsWith("https://api.github.com/", DataPackage.Embedded.ReleasesUrl, StringComparison.Ordinal);
        Assert.Contains("skills.json", DataPackage.FileNames);
        Assert.DoesNotContain("data-package.json", DataPackage.FileNames);
    }

    [Fact]
    public void 同じ形式の間はファイルの一覧を変えない()
    {
        // v1.3.0 は、一覧が完全に同じデータだけを取得する。ファイルを増減するなら、形式も上げる。
        Assert.Equal(1, DataPackage.SupportedFormat);
        Assert.Equal(
            [
                "character-cards.json", "courses.json", "image-sources.json", "race-events.json",
                "race-parameters.json", "scenarios.json", "skills.json", "succession-relations.json",
                "succession.json", "support-cards.json", "training-events.json",
            ],
            DataPackage.FileNames);
    }

    [Theory]
    [InlineData("2026-12-03", "2026-12-03.2")]
    [InlineData("2026-12-03.2", "2026-12-03.10")]
    [InlineData("2026-12-03.10", "2026-12-04")]
    [InlineData("2026-11-30", "2027-01-01")]
    public void 版は日付と回数で比べる(string older, string newer)
    {
        Assert.True(DataPackage.CompareVersions(older, newer) < 0);
        Assert.True(DataPackage.CompareVersions(newer, older) > 0);
        Assert.Equal(0, DataPackage.CompareVersions(newer, newer));
    }

    [Theory]
    [InlineData("2026-12-3")]
    [InlineData("2026-13-01")]
    [InlineData("2026-12-03.0")]
    [InlineData("v1.2.1")]
    [InlineData("")]
    public void 版の形式が違うものは使わない(string version) => Assert.False(DataPackage.IsVersion(version));

    [Fact]
    public async Task 新しいデータを取得して次の起動で使う()
    {
        AddRelease("2099-01-01", CreateFiles());

        var store = new DataStore(_root);
        var result = await new DataUpdater(new HttpClient(_handler), store).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.Downloaded, "2099-01-01"), result);
        Assert.Equal("2099-01-01", store.PendingVersion);
        Assert.Equal(DataPackage.Embedded.Version, store.ActiveVersion);
        Assert.Equal("2099-01-01", store.LatestVersion);

        var next = new DataStore(_root);
        Assert.Equal(next.CurrentDirectory, next.Activate());
        Assert.Equal("2099-01-01", next.ActiveVersion);
        Assert.Null(next.PendingVersion);
    }

    [Fact]
    public async Task 取得済みの版より新しくなければ取得しない()
    {
        AddRelease("2099-01-01", CreateFiles());
        var store = new DataStore(_root);
        await new DataUpdater(new HttpClient(_handler), store).UpdateAsync();
        _handler.Requests.Clear();

        var result = await new DataUpdater(new HttpClient(_handler), store).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.UpToDate), result);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task 同梱データより新しくなければ取得しない()
    {
        AddRelease(DataPackage.Embedded.Version, CreateFiles());

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.UpToDate), result);
        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task 形式の違うデータは飛ばす()
    {
        AddRelease("2099-02-01", CreateFiles(), format: DataPackage.SupportedFormat + 1);
        AddRelease("2099-01-01", CreateFiles());

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.Downloaded, "2099-01-01"), result);
    }

    [Fact]
    public async Task SHA256が合わなければ使わない()
    {
        var files = CreateFiles();
        AddRelease("2099-01-01", files, hashes: files.ToDictionary(f => f.Key, _ => new string('0', 64)));

        var store = new DataStore(_root);
        var result = await new DataUpdater(new HttpClient(_handler), store).UpdateAsync();

        Assert.Equal(DataUpdateStatus.Invalid, result.Status);
        Assert.Null(store.PendingVersion);
        Assert.False(Directory.Exists(Path.Combine(_root, "staging")));
    }

    [Fact]
    public async Task 読み込めないデータは使わない()
    {
        var files = CreateFiles();
        files["skills.json"] = "{}"u8.ToArray();
        AddRelease("2099-01-01", files);

        var store = new DataStore(_root);
        var result = await new DataUpdater(new HttpClient(_handler), store).UpdateAsync();

        Assert.Equal(DataUpdateStatus.Invalid, result.Status);
        Assert.Null(store.PendingVersion);
    }

    [Fact]
    public async Task ファイルが足りなければ使わない()
    {
        var files = CreateFiles();
        files.Remove("skills.json");
        AddRelease("2099-01-01", files);

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.UpToDate), result);
    }

    [Fact]
    public async Task GitHub以外からは取得しない()
    {
        AddRelease("2099-01-01", CreateFiles(), baseUrl: "https://example.com/");

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(new(DataUpdateStatus.UpToDate), result);
        Assert.Single(_handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, DataUpdateStatus.Refused)]
    [InlineData(HttpStatusCode.TooManyRequests, DataUpdateStatus.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, DataUpdateStatus.Unreachable)]
    public async Task 拒否やエラーを結果にする(HttpStatusCode status, DataUpdateStatus expected)
    {
        _handler.Respond = _ => new(status);

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task つながらなければ結果にする()
    {
        _handler.Respond = _ => throw new HttpRequestException();

        var result = await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();

        Assert.Equal(DataUpdateStatus.Unreachable, result.Status);
    }

    [Fact]
    public async Task 取得後に壊れたデータは使わない()
    {
        AddRelease("2099-01-01", CreateFiles());
        await new DataUpdater(new HttpClient(_handler), new DataStore(_root)).UpdateAsync();
        var store = new DataStore(_root);
        Assert.NotNull(store.Activate());

        await File.AppendAllTextAsync(Path.Combine(store.CurrentDirectory, "skills.json"), " ");

        var restarted = new DataStore(_root);
        Assert.Null(restarted.Activate());
        Assert.Equal(DataPackage.Embedded.Version, restarted.ActiveVersion);
    }

    [Fact]
    public async Task ViewModelは取得したら再起動できる()
    {
        AddRelease("2099-01-01", CreateFiles());
        var store = new DataStore(_root);
        var restart = new StubRestart();
        var viewModel = new DataUpdateViewModel(new DataUpdater(new HttpClient(_handler), store), store, restart);
        Assert.False(viewModel.RestartCommand.CanExecute(null));

        await viewModel.UpdateCommand.ExecuteAsync(null);

        Assert.Equal("新しいデータ 2099-01-01 を取得しました。再起動すると反映されます", viewModel.Message);
        Assert.True(viewModel.RestartCommand.CanExecute(null));
        viewModel.RestartCommand.Execute(null);
        Assert.True(restart.Restarted);
    }

    [Fact]
    public async Task ViewModelは最新なら版を表示する()
    {
        _handler.Respond = _ => StubHandler.CreateOk("[]"u8.ToArray());
        var store = new DataStore(_root);
        var viewModel = new DataUpdateViewModel(new DataUpdater(new HttpClient(_handler), store), store, new StubRestart());

        await viewModel.UpdateCommand.ExecuteAsync(null);

        Assert.Equal($"データ {DataPackage.Embedded.Version}(最新)", viewModel.Message);
        Assert.False(viewModel.CanRestart);
    }

    private static Dictionary<string, byte[]> CreateFiles()
    {
        var assembly = typeof(DataPackage).Assembly;
        return DataPackage.FileNames.ToDictionary(n => n, n =>
        {
            using var stream = assembly.GetManifestResourceStream("UmaTrainingPlanner.Core.Data." + n)!;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        });
    }

    private static string Hash(byte[] data) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));

    private void AddRelease(
        string version, Dictionary<string, byte[]> files, int format = DataPackage.SupportedFormat,
        Dictionary<string, string>? hashes = null, string baseUrl = ReleaseUrl)
    {
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            format,
            version,
            files = hashes ?? files.ToDictionary(f => f.Key, f => Hash(f.Value)),
        });
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, data) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(data);
            }
        }

        var tag = DataPackage.TagPrefix + version;
        _handler.Releases.Add(new
        {
            tag_name = tag,
            draft = false,
            assets = new[]
            {
                new { name = DataPackage.ManifestFileName, browser_download_url = $"{baseUrl}{tag}/{DataPackage.ManifestFileName}" },
                new { name = DataPackage.ArchiveFileName, browser_download_url = $"{baseUrl}{tag}/{DataPackage.ArchiveFileName}" },
            },
        });
        _handler.Files[$"{baseUrl}{tag}/{DataPackage.ManifestFileName}"] = manifest;
        _handler.Files[$"{baseUrl}{tag}/{DataPackage.ArchiveFileName}"] = memory.ToArray();
    }

    private sealed class StubRestart : IRestartService
    {
        public bool Restarted { get; private set; }

        public void Restart() => Restarted = true;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public StubHandler() => Respond = request =>
            request.RequestUri!.AbsoluteUri == DataPackage.Embedded.ReleasesUrl
                ? CreateOk(JsonSerializer.SerializeToUtf8Bytes(Releases))
                : Files.TryGetValue(request.RequestUri.AbsoluteUri, out var data) ? CreateOk(data) : new(HttpStatusCode.NotFound);

        public List<string> Requests { get; } = [];

        public List<object> Releases { get; } = [];

        public Dictionary<string, byte[]> Files { get; } = [];

        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; }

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
