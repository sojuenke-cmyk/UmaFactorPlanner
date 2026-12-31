using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace UmaTrainingPlanner.Core.Updates;

/// <summary>データの確認の結果。</summary>
public enum DataUpdateStatus
{
    /// <summary>新しいデータは無い。</summary>
    UpToDate,

    /// <summary>新しいデータを取得した。次の起動で使う。</summary>
    Downloaded,

    /// <summary>GitHub に拒否された。</summary>
    Refused,

    /// <summary>GitHub につながらない。</summary>
    Unreachable,

    /// <summary>取得したデータが壊れているか、読み込めない。</summary>
    Invalid,
}

/// <summary>データの確認の結果。</summary>
/// <param name="Version">取得したデータの版。</param>
public sealed record DataUpdateResult(DataUpdateStatus Status, string? Version = null);

/// <summary>GitHub のリリースから、新しいデータを取得する。</summary>
public sealed class DataUpdater(HttpClient client, DataStore store)
{
    /// <summary>新しいデータがあれば取得する。形式が合わないものは飛ばす。</summary>
    public async Task<DataUpdateResult> UpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var releases = await GetAsync(new(DataPackage.Embedded.ReleasesUrl), cancellationToken).ConfigureAwait(false);
            foreach (var release in FindNewer(releases, store.LatestVersion))
            {
                var manifest = ReadManifest(await GetAsync(release.Manifest, cancellationToken).ConfigureAwait(false));
                if (manifest is null || manifest.Version != release.Version || !DataPackage.IsUsable(manifest))
                {
                    continue;
                }

                var archive = await GetAsync(release.Archive, cancellationToken).ConfigureAwait(false);
                store.Install(manifest, new MemoryStream(archive, writable: false));
                return new(DataUpdateStatus.Downloaded, manifest.Version);
            }

            return new(DataUpdateStatus.UpToDate);
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            return new(DataUpdateStatus.Refused);
        }
        catch (HttpRequestException)
        {
            return new(DataUpdateStatus.Unreachable);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(DataUpdateStatus.Unreachable);
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            return new(DataUpdateStatus.Invalid);
        }
    }

    /// <summary>手元より新しいデータのリリース。新しい順。</summary>
    internal static IEnumerable<(string Version, Uri Manifest, Uri Archive)> FindNewer(byte[] releases, string latest)
    {
        using var document = JsonDocument.Parse(releases);
        var result = new List<(string, Uri, Uri)>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean()
                || release.GetProperty("tag_name").GetString() is not { } tag
                || !tag.StartsWith(DataPackage.TagPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var version = tag[DataPackage.TagPrefix.Length..];
            var assets = release.GetProperty("assets").EnumerateArray()
                .Where(a => a.GetProperty("browser_download_url").GetString() is not null)
                .ToDictionary(a => a.GetProperty("name").GetString() ?? "", a => a.GetProperty("browser_download_url").GetString()!);
            if (DataPackage.IsVersion(version)
                && DataPackage.CompareVersions(version, latest) > 0
                && assets.TryGetValue(DataPackage.ManifestFileName, out var manifest)
                && assets.TryGetValue(DataPackage.ArchiveFileName, out var archive)
                && IsGitHub(manifest, out var manifestUri)
                && IsGitHub(archive, out var archiveUri))
            {
                result.Add((version, manifestUri, archiveUri));
            }
        }

        return result.OrderByDescending(r => r.Item1, Comparer<string>.Create(DataPackage.CompareVersions));
    }

    private static bool IsGitHub(string url, out Uri uri) =>
        Uri.TryCreate(url, UriKind.Absolute, out uri!) && uri is { Scheme: "https", Host: "github.com" };

    private static DataManifest? ReadManifest(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        return CoreJson.Read<DataManifest>(stream);
    }

    private async Task<byte[]> GetAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (uri.Host == "api.github.com")
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        }

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > DataStore.MaximumFileSize)
        {
            throw new InvalidDataException("取得したファイルが大きすぎます。");
        }

        return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
    }
}
