using System.Text.Json;
using System.Text.Json.Serialization;
using UmaTrainingPlanner.Core.Racing;

namespace UmaTrainingPlanner.Core;

/// <summary>データの読み込み。取得したデータを使うときはそのフォルダーから、そうでなければ同梱データから読む。</summary>
internal static class CoreJson
{
    private const string ResourcePrefix = "UmaTrainingPlanner.Core.Data.";

    private const string BuiltInPrefix = "UmaTrainingPlanner.Core.BuiltIn.";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(), new SegmentConverter(), new SlopeConverter() },
    };

    private static readonly AsyncLocal<string?> ScopedDirectory = new();

    private static string? s_directory;

    /// <summary>同梱データのファイル名。</summary>
    public static IEnumerable<string> EmbeddedFileNames => typeof(CoreJson).Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Select(n => n[ResourcePrefix.Length..]);

    public static T Read<T>(Stream stream) =>
        JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException("データが空です。");

    public static void Write<T>(Stream stream, T value) =>
        JsonSerializer.Serialize(stream, value, new JsonSerializerOptions(Options) { WriteIndented = true });

    /// <summary>使っているデータを読む。</summary>
    public static T ReadData<T>(string fileName)
    {
        var directory = ScopedDirectory.Value ?? s_directory;
        using var stream = directory is null ? OpenEmbedded(fileName) : File.OpenRead(Path.Combine(directory, fileName));
        return Read<T>(stream);
    }

    /// <summary>同梱データを読む。</summary>
    public static T ReadEmbedded<T>(string fileName)
    {
        using var stream = OpenEmbedded(fileName);
        return Read<T>(stream);
    }

    /// <summary>データのリリースに入らない、アプリの一部のデータを読む。取得したデータがあっても、変わらない。</summary>
    public static T ReadBuiltIn<T>(string fileName)
    {
        using var stream = OpenEmbedded(fileName, BuiltInPrefix);
        return Read<T>(stream);
    }

    /// <summary>以後の読み込みに、このフォルダーのデータを使う。</summary>
    public static void UseDirectory(string directory) => s_directory = directory;

    /// <summary>この処理の流れの中だけ、このフォルダーのデータを読む。</summary>
    public static IDisposable UseDirectoryInScope(string directory)
    {
        var previous = ScopedDirectory.Value;
        ScopedDirectory.Value = directory;
        return new Restore(() => ScopedDirectory.Value = previous);
    }

    private static Stream OpenEmbedded(string fileName, string prefix = ResourcePrefix) =>
        typeof(CoreJson).Assembly.GetManifestResourceStream(prefix + fileName)
            ?? throw new FileNotFoundException("同梱データがありません。", fileName);

    private static double[] ReadNumbers(ref Utf8JsonReader reader, JsonSerializerOptions options, int count)
    {
        var values = JsonSerializer.Deserialize<double[]>(ref reader, options);
        return values?.Length == count ? values : throw new JsonException($"要素数が {count} ではありません。");
    }

    private sealed class SegmentConverter : JsonConverter<Segment>
    {
        public override Segment Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var v = ReadNumbers(ref reader, options, 2);
            return new(v[0], v[1]);
        }

        public override void Write(Utf8JsonWriter writer, Segment value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new[] { value.Start, value.End }, options);
    }

    private sealed class SlopeConverter : JsonConverter<Slope>
    {
        public override Slope Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var v = ReadNumbers(ref reader, options, 3);
            return new(v[0], v[1], v[2]);
        }

        public override void Write(Utf8JsonWriter writer, Slope value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, new[] { value.Start, value.End, value.Grade }, options);
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
