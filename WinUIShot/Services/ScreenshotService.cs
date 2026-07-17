using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;
using System.ComponentModel;
using System.Runtime.InteropServices;
using WinUIShot.Interop;

namespace WinUIShot.Services;

public sealed class CapturedScreen : IDisposable
{
    public CapturedScreen(Drawing.Bitmap bitmap, Drawing.Rectangle virtualBounds)
    {
        Bitmap = bitmap;
        VirtualBounds = virtualBounds;
    }

    public Drawing.Bitmap Bitmap { get; }

    public Drawing.Rectangle VirtualBounds { get; }

    public void Dispose()
    {
        Bitmap.Dispose();
    }
}

public sealed class ScreenshotService
{
    public CapturedScreen CaptureVirtualScreen()
    {
        int x = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
        int y = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
        int width = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
        int height = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("无法获取有效的虚拟桌面尺寸。");

        var bitmap = new Drawing.Bitmap(width, height, DrawingImaging.PixelFormat.Format32bppArgb);

        using (var g = Drawing.Graphics.FromImage(bitmap))
        {
            IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法获取屏幕设备上下文。");

            IntPtr bitmapDc = g.GetHdc();

            try
            {
                bool copied = NativeMethods.BitBlt(
                    bitmapDc,
                    0,
                    0,
                    width,
                    height,
                    screenDc,
                    x,
                    y,
                    NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT);

                if (!copied)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "屏幕复制失败。");
            }
            finally
            {
                g.ReleaseHdc(bitmapDc);
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        return new CapturedScreen(bitmap, new Drawing.Rectangle(x, y, width, height));
    }

    public Drawing.Bitmap Crop(CapturedScreen source, Drawing.Rectangle virtualSelection)
    {
        var localRect = virtualSelection;
        localRect.Offset(-source.VirtualBounds.X, -source.VirtualBounds.Y);
        localRect.Intersect(new Drawing.Rectangle(0, 0, source.Bitmap.Width, source.Bitmap.Height));

        if (localRect.Width <= 0 || localRect.Height <= 0)
            throw new InvalidOperationException("截图区域无效。");

        var output = new Drawing.Bitmap(
            localRect.Width,
            localRect.Height,
            DrawingImaging.PixelFormat.Format24bppRgb);

        using (var g = Drawing.Graphics.FromImage(output))
        {
            g.DrawImage(
                source.Bitmap,
                new Drawing.Rectangle(0, 0, output.Width, output.Height),
                localRect,
                Drawing.GraphicsUnit.Pixel);
        }

        return output;
    }

    public byte[] EncodeJpeg(Drawing.Bitmap bitmap, int quality)
    {
        quality = Math.Clamp(quality, 0, 100);

        var codec = DrawingImaging.ImageCodecInfo
            .GetImageEncoders()
            .First(x => x.FormatID == DrawingImaging.ImageFormat.Jpeg.Guid);

        using var ms = new MemoryStream();
        var encoder = DrawingImaging.Encoder.Quality;
        using var encoderParam = new DrawingImaging.EncoderParameter(encoder, (long)quality);
        using var encoderParams = new DrawingImaging.EncoderParameters(1);
        encoderParams.Param[0] = encoderParam;

        bitmap.Save(ms, codec, encoderParams);
        return ms.ToArray();
    }

    public string BuildAutoSavePath(string folder)
    {
        Directory.CreateDirectory(folder);
        string fileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg";
        return Path.Combine(folder, fileName);
    }

    public async Task SaveToPathAsync(string path, byte[] bytes)
    {
        string? folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);

        await File.WriteAllBytesAsync(path, bytes);
    }
}
