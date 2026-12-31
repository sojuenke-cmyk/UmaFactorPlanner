using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UmaTrainingPlanner.Core.Cards;
using UmaTrainingPlanner.Core.Images;
using UmaTrainingPlanner.Core.Racing;
using UmaTrainingPlanner.Core.Scenarios;
using UmaTrainingPlanner.Core.Skills;
using UmaTrainingPlanner.Core.Succession;
using UmaTrainingPlanner.Core.Training;

namespace UmaTrainingPlanner.Core.Updates;

/// <summary>同梱データの版と、データの取得元。</summary>
/// <param name="Format">データの形式の版。アプリが読める形式と同じものだけを使う。</param>
/// <param name="Version">データの版。日付(yyyy-MM-dd)で、同じ日に 2 回目以降は「.2」のように付ける。</param>
/// <param name="ReleasesUrl">データのリリースを探す GitHub の API。</param>
public sealed record DataPackageInfo(int Format, string Version, string ReleasesUrl);

/// <summary>データのリリースの内容。</summary>
/// <param name="Files">ファイル名と SHA-256(16 進)。</param>
public sealed record DataManifest(int Format, string Version, IReadOnlyDictionary<string, string> Files);

/// <summary>データだけのリリース(GitHub のリリースに置く zip と manifest)の決まり。</summary>
public static partial class DataPackage
{
    /// <summary>このアプリが読めるデータの形式。データの形を変えたら上げる。</summary>
    public const int SupportedFormat = 1;

    /// <summary>データのリリースのタグの頭。</summary>
    public const string TagPrefix = "data-";

    public const string ManifestFileName = "data-manifest.json";

    public const string ArchiveFileName = "data.zip";

    private const string InfoFileName = "data-package.json";

    private static readonly Lazy<DataPackageInfo> EmbeddedValue = new(() => CoreJson.ReadEmbedded<DataPackageInfo>(InfoFileName));

    /// <summary>同梱データの版。</summary>
    public static DataPackageInfo Embedded => EmbeddedValue.Value;

    /// <summary>データのリリースに入れるファイル。</summary>
    public static IReadOnlyList<string> FileNames { get; } =
        [.. CoreJson.EmbeddedFileNames.Where(n => n != InfoFileName).Order(StringComparer.Ordinal)];

    /// <summary>データの版として正しいか。</summary>
    public static bool IsVersion(string? version) => version is not null && TryParse(version, out _, out _);

    /// <summary>データの版を比べる。</summary>
    public static int CompareVersions(string x, string y)
    {
        if (!TryParse(x, out var dateX, out var revisionX) || !TryParse(y, out var dateY, out var revisionY))
        {
            throw new FormatException("データの版の形式が違います。");
        }

        var result = dateX.CompareTo(dateY);
        return result != 0 ? result : revisionX.CompareTo(revisionY);
    }

    /// <summary>ファイルの SHA-256(16 進の小文字)。</summary>
    public static string ComputeHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    /// <summary>manifest がこのアプリで使えるか。形式・版・ファイルの一覧を確かめる。</summary>
    public static bool IsUsable(DataManifest? manifest) =>
        manifest is { Format: SupportedFormat, Files: not null }
        && IsVersion(manifest.Version)
        && manifest.Files.Keys.Order(StringComparer.Ordinal).SequenceEqual(FileNames)
        && manifest.Files.Values.All(h => h is not null && HashPattern().IsMatch(h));

    /// <summary>フォルダーのファイルが manifest の SHA-256 と合うか。</summary>
    public static bool MatchesHashes(string directory, DataManifest manifest) =>
        manifest.Files.All(f =>
        {
            var path = Path.Combine(directory, f.Key);
            return File.Exists(path) && string.Equals(ComputeHash(path), f.Value, StringComparison.OrdinalIgnoreCase);
        });

    /// <summary>フォルダーのデータを、アプリと同じように読み込めるか試す。読めなければ例外。</summary>
    public static void Validate(string directory)
    {
        using var scope = CoreJson.UseDirectoryInScope(directory);
        if (CardCatalog.LoadDefault().Supports.Any(c => c.UniqueEffect is { Parameters: null }))
        {
            throw new InvalidDataException("固有効果の計算に使う値がありません。");
        }

        _ = TrainingEventCatalog.LoadDefault();
        _ = RaceEventCatalog.LoadDefault();
        _ = ScenarioCatalog.LoadDefault();
        _ = TrainingCatalog.LoadDefault();
        _ = CourseCatalog.LoadDefault();
        _ = SkillCatalog.LoadDefault();
        _ = AffinityCalculator.LoadDefault();
        _ = SuccessionParameters.LoadDefault();
        _ = ImageSources.LoadDefault();
        _ = CoreJson.ReadData<RaceParameters>("race-parameters.json");
    }

    /// <summary>以後の読み込みに、このフォルダーのデータを使う。起動時、データを読み込む前に呼ぶ。</summary>
    public static void Use(string directory) => CoreJson.UseDirectory(directory);

    private static bool TryParse(string version, out DateOnly date, out int revision)
    {
        date = default;
        revision = 1;
        var match = VersionPattern().Match(version);
        return match.Success
            && DateOnly.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            && (!match.Groups[2].Success || int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out revision));
    }

    [GeneratedRegex(@"^(\d{4}-\d{2}-\d{2})(?:\.([1-9]\d{0,2}))?$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex HashPattern();
}
