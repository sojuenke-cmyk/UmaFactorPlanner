using System.Text.Json;
using System.Text.Json.Serialization;
using UmaFactorPlanner.Core.Racing;

namespace UmaFactorPlanner.Core;

/// <summary>同梱データの読み込み。</summary>
internal static class CoreJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(), new SegmentConverter(), new SlopeConverter() },
    };

    public static T Read<T>(Stream stream) =>
        JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException("データが空です。");

    public static T ReadEmbedded<T>(string fileName)
    {
        using var stream = typeof(CoreJson).Assembly.GetManifestResourceStream($"UmaFactorPlanner.Core.Data.{fileName}")
            ?? throw new FileNotFoundException("同梱データがありません。", fileName);
        return Read<T>(stream);
    }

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
}
