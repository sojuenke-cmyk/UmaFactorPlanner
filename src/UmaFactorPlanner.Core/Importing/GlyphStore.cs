using System.Globalization;

namespace UmaFactorPlanner.Core.Importing;

/// <summary>確定した枠から覚えた文字の形。ファイルは「文字コード-番号.glyph」で、幅と濃さを持つ。</summary>
public sealed class GlyphStore
{
    /// <summary>1 文字につき覚える数。超えたら古いものから捨てる。</summary>
    public const int Capacity = 4;

    private const int MaxWidth = 255;
    private const string Extension = ".glyph";

    private readonly string _folder;
    private readonly Lock _gate = new();
    private readonly Dictionary<char, List<TextMask>> _glyphs = [];

    public GlyphStore(string folder)
    {
        _folder = folder;
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var path in Directory.EnumerateFiles(folder, "*" + Extension).Order(StringComparer.Ordinal))
        {
            var code = Path.GetFileNameWithoutExtension(path).Split('-')[0];
            if (int.TryParse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
                && value <= char.MaxValue
                && Decode(File.ReadAllBytes(path)) is { } mask)
            {
                GetList((char)value).Add(mask);
            }
        }
    }

    /// <summary>その文字の形。</summary>
    public IReadOnlyList<TextMask> Get(char character)
    {
        lock (_gate)
        {
            return _glyphs.TryGetValue(character, out var list) ? [.. list] : [];
        }
    }

    /// <summary>文字の形を覚えて保存する。</summary>
    public void Add(char character, TextMask mask)
    {
        if (mask.Width > MaxWidth)
        {
            return;
        }

        lock (_gate)
        {
            var list = GetList(character);

            // 読み書きで値が変わらないよう、保存する形に揃える。
            list.Add(Decode(Encode(mask))!);
            if (list.Count > Capacity)
            {
                list.RemoveAt(0);
            }

            Directory.CreateDirectory(_folder);
            for (var i = 0; i < list.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(_folder, $"{(int)character:X4}-{i}{Extension}"), Encode(list[i]));
            }
        }
    }

    private static byte[] Encode(TextMask mask) =>
        [(byte)mask.Width, .. mask.Data.Select(v => (byte)Math.Round((Math.Clamp(v, -1, 1) + 1) * 127))];

    private static TextMask? Decode(byte[] bytes) =>
        bytes.Length > 1 && bytes.Length == 1 + bytes[0] * TextMask.Height
            ? new([.. bytes.Skip(1).Select(b => b / 127f - 1)], bytes[0], [])
            : null;

    private List<TextMask> GetList(char character)
    {
        if (!_glyphs.TryGetValue(character, out var list))
        {
            _glyphs[character] = list = [];
        }

        return list;
    }
}
