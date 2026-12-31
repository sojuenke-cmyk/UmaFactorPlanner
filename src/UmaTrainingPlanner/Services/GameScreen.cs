using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using UmaTrainingPlanner.Core.Importing;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace UmaTrainingPlanner.Services;

/// <summary>ゲームのウィンドウの画面。見るだけで、操作はしない。</summary>
public interface IGameScreen
{
    /// <summary>画面が変わるたびに、止めるかウィンドウが閉じるまで画像を返す。</summary>
    /// <exception cref="InvalidOperationException">ゲームのウィンドウが無いか、撮れない。</exception>
    IAsyncEnumerable<PixelImage> CaptureAsync(CancellationToken cancellationToken);
}

/// <summary>Windows の画面キャプチャーで、ゲームのウィンドウを撮る。ゲームが管理者として動いていても撮れる。</summary>
public sealed class GameScreen : IGameScreen
{
    // DMM 版と Steam 版は、どちらもこの名前で始まる。
    private const string ProcessNamePrefix = "umamusume";

    private const int HardwareDriver = 1;
    private const uint BgraSupport = 0x20;
    private const uint SdkVersion = 7;

    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(150);
    private static readonly Guid CaptureItemId = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid DxgiDeviceId = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        nint CreateForWindow(nint window, in Guid id);
    }

    public async IAsyncEnumerable<PixelImage> CaptureAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var item = Open();
        var isClosed = false;
        item.Closed += (_, _) => isClosed = true;
        using var device = CreateDevice();
        var size = item.Size;
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        session.IsBorderRequired = false;
        session.StartCapture();

        // Windows に渡した配列は、すぐには回収されない。1 枚ごとに作ると溜まるので、受け取る配列を使い回す。
        byte[] pixels = [];
        var buffer = pixels.AsBuffer();
        while (!isClosed)
        {
            await Task.Delay(Interval, cancellationToken);
            using var frame = pool.TryGetNextFrame();
            if (frame is null)
            {
                continue;
            }

            if (frame.ContentSize != size)
            {
                size = frame.ContentSize;
                pool.Recreate(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, size);
                continue;
            }

            using var bitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Ignore);
            var length = bitmap.PixelWidth * bitmap.PixelHeight * 4;
            if (pixels.Length != length)
            {
                pixels = new byte[length];
                buffer = pixels.AsBuffer();
            }

            bitmap.CopyToBuffer(buffer);
            yield return new(bitmap.PixelWidth, bitmap.PixelHeight, [.. pixels]);
        }
    }

    private static GraphicsCaptureItem Open()
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new InvalidOperationException("この Windows では、画面を読み取れません。");
        }

        var window = nint.Zero;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (window == 0 && process.ProcessName.StartsWith(ProcessNamePrefix, StringComparison.OrdinalIgnoreCase))
                {
                    window = process.MainWindowHandle;
                }
            }
        }

        if (window == 0)
        {
            throw new InvalidOperationException("ゲームのウィンドウが見つかりません。");
        }

        try
        {
            var item = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>().CreateForWindow(window, CaptureItemId);
            try
            {
                return GraphicsCaptureItem.FromAbi(item);
            }
            finally
            {
                Marshal.Release(item);
            }
        }
        catch (Exception e) when (e is COMException or ArgumentException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("ゲームのウィンドウを読み取れません。", e);
        }
    }

    private static IDirect3DDevice CreateDevice()
    {
        nint device = 0, dxgi = 0, result = 0;
        try
        {
            Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, HardwareDriver, 0, BgraSupport, 0, 0, SdkVersion, out device, 0, 0));
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in DxgiDeviceId, out dxgi));
            Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out result));
            return MarshalInterface<IDirect3DDevice>.FromAbi(result);
        }
        catch (Exception e) when (e is COMException or Win32Exception)
        {
            throw new InvalidOperationException("画面の読み取りを始められません。", e);
        }
        finally
        {
            foreach (var pointer in new[] { result, dxgi, device })
            {
                if (pointer != 0)
                {
                    Marshal.Release(pointer);
                }
            }
        }
    }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(
        nint adapter, int driverType, nint software, uint flags, nint levels, uint levelCount, uint sdkVersion,
        out nint device, nint level, nint context);

    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint device);
}
