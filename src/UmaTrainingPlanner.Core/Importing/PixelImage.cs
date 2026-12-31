namespace UmaTrainingPlanner.Core.Importing;

/// <summary>画像の画素(BGRA、上から下)。</summary>
public sealed class PixelImage
{
    private readonly byte[] _pixels;

    public PixelImage(int width, int height, byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (pixels.Length != width * height * 4)
        {
            throw new ArgumentException("画素の数が大きさと合いません。", nameof(pixels));
        }

        Width = width;
        Height = height;
        _pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>画素の色。範囲外は端の色。</summary>
    public (byte R, byte G, byte B) Get(int x, int y)
    {
        var i = (Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)) * 4;
        return (_pixels[i + 2], _pixels[i + 1], _pixels[i]);
    }

    /// <summary>画素(BGRA)の写し。</summary>
    public byte[] GetPixels() => [.. _pixels];

    /// <summary>一部を切り出す。範囲外は端の色。</summary>
    public PixelImage Crop(int x, int y, int width, int height)
    {
        var result = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var (r, g, b) = Get(x + i % width, y + i / width);
            (result[i * 4], result[i * 4 + 1], result[i * 4 + 2], result[i * 4 + 3]) = (b, g, r, 255);
        }

        return new(width, height, result);
    }

    /// <summary>補間した明るさ(0〜255)。</summary>
    public float GetBrightness(double x, double y)
    {
        var (x0, y0) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (tx, ty) = ((float)(x - x0), (float)(y - y0));
        var top = At(x0, y0) * (1 - tx) + At(x0 + 1, y0) * tx;
        var bottom = At(x0, y0 + 1) * (1 - tx) + At(x0 + 1, y0 + 1) * tx;
        return top * (1 - ty) + bottom * ty;

        float At(int px, int py)
        {
            var (r, g, b) = Get(px, py);
            return r * 0.299f + g * 0.587f + b * 0.114f;
        }
    }
}

/// <summary>画像を読み込む。</summary>
public interface IImageLoader
{
    /// <exception cref="InvalidDataException">画像として読み込めない。</exception>
    PixelImage Load(string path);
}
