using System.IO.Compression;
using System.Text.Json;

namespace UmaTrainingPlanner.Core.Updates;

/// <summary>
/// 取得したデータの置き場所。取得したものは next に置き、次の起動時に current と入れ替える。
/// 動いている間に読み込み元のファイルが変わらないようにするため。
/// </summary>
public sealed class DataStore(string root)
{
    /// <summary>取得したファイル 1 つの大きさの上限。</summary>
    public const long MaximumFileSize = 64L * 1024 * 1024;

    public string CurrentDirectory => Path.Combine(root, "current");

    private string NextDirectory => Path.Combine(root, "next");

    private string StagingDirectory => Path.Combine(root, "staging");

    /// <summary>この起動で使っているデータの版。</summary>
    public string ActiveVersion { get; private set; } = DataPackage.Embedded.Version;

    /// <summary>取得して、次の起動で使うデータの版。無ければ null。</summary>
    public string? PendingVersion => ReadUsableManifest(NextDirectory)?.Version;

    /// <summary>手元にある最も新しいデータの版。</summary>
    public string LatestVersion => PendingVersion is { } pending && DataPackage.CompareVersions(pending, ActiveVersion) > 0
        ? pending
        : ActiveVersion;

    /// <summary>
    /// 起動時に、取得済みのデータを使うか決める。使うなら、そのフォルダーを返す。
    /// 同梱データより新しく、形式が合い、ファイルが壊れていないときだけ使う。
    /// </summary>
    public string? Activate()
    {
        try
        {
            if (ReadUsableManifest(NextDirectory) is not null)
            {
                DeleteDirectory(CurrentDirectory);
                Directory.Move(NextDirectory, CurrentDirectory);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 入れ替えられなければ、今あるもので続ける。
        }

        ActiveVersion = DataPackage.Embedded.Version;
        try
        {
            if (ReadUsableManifest(CurrentDirectory) is not { } manifest
                || DataPackage.CompareVersions(manifest.Version, DataPackage.Embedded.Version) <= 0
                || !DataPackage.MatchesHashes(CurrentDirectory, manifest))
            {
                return null;
            }

            ActiveVersion = manifest.Version;
            return CurrentDirectory;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// 取得した zip を展開して確かめ、次の起動で使うデータにする。
    /// manifest のファイルだけを取り出し、SHA-256 と読み込みを確かめる。合わなければ InvalidDataException。
    /// </summary>
    public void Install(DataManifest manifest, Stream archive)
    {
        if (!DataPackage.IsUsable(manifest))
        {
            throw new InvalidDataException("このアプリでは使えないデータです。");
        }

        DeleteDirectory(StagingDirectory);
        Directory.CreateDirectory(StagingDirectory);
        try
        {
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Read))
            {
                foreach (var name in manifest.Files.Keys)
                {
                    var entry = zip.GetEntry(name) ?? throw new InvalidDataException($"{name} がありません。");
                    if (entry.Length > MaximumFileSize)
                    {
                        throw new InvalidDataException($"{name} が大きすぎます。");
                    }

                    entry.ExtractToFile(Path.Combine(StagingDirectory, name));
                }
            }

            if (!DataPackage.MatchesHashes(StagingDirectory, manifest))
            {
                throw new InvalidDataException("ファイルの SHA-256 が合いません。");
            }

            try
            {
                DataPackage.Validate(StagingDirectory);
            }
            catch (Exception e) when (e is not (OutOfMemoryException or IOException or UnauthorizedAccessException))
            {
                // データの中身の誤りは、どの例外になるか決まらないので、まとめて扱う。
                throw new InvalidDataException("データを読み込めません。", e);
            }

            using (var stream = File.Create(Path.Combine(StagingDirectory, DataPackage.ManifestFileName)))
            {
                CoreJson.Write(stream, manifest);
            }

            DeleteDirectory(NextDirectory);
            Directory.Move(StagingDirectory, NextDirectory);
        }
        catch
        {
            DeleteDirectory(StagingDirectory);
            throw;
        }
    }

    private static DataManifest? ReadUsableManifest(string directory)
    {
        var path = Path.Combine(directory, DataPackage.ManifestFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var manifest = CoreJson.Read<DataManifest>(stream);
            return DataPackage.IsUsable(manifest) ? manifest : null;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException)
        {
            return null;
        }
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
