using System.Net;

namespace UmaTrainingPlanner.Core.Images;

/// <summary>取得の進み具合。</summary>
public readonly record struct ImageDownloadProgress(int Completed, int Total, int Failed);

/// <summary>取得が終わった理由。</summary>
public enum ImageDownloadStatus
{
    /// <summary>不足分をすべて試した。</summary>
    Completed,

    /// <summary>取得元に拒否されたため止めた。</summary>
    Refused,

    /// <summary>取得元につながらないため止めた。</summary>
    Unreachable,
}

/// <summary>取得の結果。</summary>
public sealed record ImageDownloadResult(ImageDownloadStatus Status, int Downloaded, int Failed);

/// <summary>不足している画像を、1 件ずつ間隔を空けて取得する。</summary>
public sealed class CardImageDownloader(
    HttpClient client, CardImageStore store, ImageSources sources, TimeProvider timeProvider)
{
    private const int MaximumConsecutiveErrors = 3;

    public async Task<ImageDownloadResult> DownloadMissingAsync(
        IProgress<ImageDownloadProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var missing = store.GetMissing();
        int downloaded = 0, failed = 0, consecutiveErrors = 0;
        progress?.Report(new(0, missing.Count, 0));

        for (var i = 0; i < missing.Count; i++)
        {
            if (i > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(sources.IntervalMilliseconds), timeProvider, cancellationToken)
                    .ConfigureAwait(false);
            }

            var status = await DownloadAsync(missing[i], cancellationToken).ConfigureAwait(false);
            switch (status)
            {
                case HttpStatusCode.OK:
                    downloaded++;
                    consecutiveErrors = 0;
                    break;
                case HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests:
                    return new(ImageDownloadStatus.Refused, downloaded, failed);
                case null:
                    failed++;
                    if (++consecutiveErrors >= MaximumConsecutiveErrors)
                    {
                        return new(ImageDownloadStatus.Unreachable, downloaded, failed);
                    }

                    break;
                default:
                    failed++;
                    consecutiveErrors = 0;
                    break;
            }

            progress?.Report(new(downloaded, missing.Count, failed));
        }

        return new(ImageDownloadStatus.Completed, downloaded, failed);
    }

    /// <summary>1 枚を取得する。接続できなければ null、内容が画像でなければ 204 を返す。</summary>
    private async Task<HttpStatusCode?> DownloadAsync(CardImage image, CancellationToken cancellationToken)
    {
        byte[] data;
        try
        {
            using var response = await client.GetAsync(image.Source, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return response.StatusCode;
            }

            data = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        if (!CardImageStore.IsCompletePng(data))
        {
            return HttpStatusCode.NoContent;
        }

        // 途中で止まっても壊れた画像が残らないように、別名で書いてから置き換える。
        Directory.CreateDirectory(Path.GetDirectoryName(image.Path)!);
        var temporary = image.Path + ".tmp";
        await File.WriteAllBytesAsync(temporary, data, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, image.Path, overwrite: true);
        return HttpStatusCode.OK;
    }
}
