using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
using Specialized = System.Collections.Specialized;
using WinForms = System.Windows.Forms;

namespace WinUIShot.Services;

public sealed class ClipboardService
{
    private static readonly string ClipboardDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinUIShot",
        "Clipboard");

    public async Task CopyJpegAsync(byte[] jpegBytes, bool copyAsJpegFile, string? existingJpegPath)
    {
        Exception? lastError = null;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                if (copyAsJpegFile)
                    await CopyJpegFileOnceAsync(jpegBytes, existingJpegPath);
                else
                    await CopyBitmapOnceAsync(jpegBytes);

                return;
            }
            catch (Exception ex) when (attempt < 3)
            {
                lastError = ex;
                await Task.Delay(80 * attempt);
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        string formatName = copyAsJpegFile ? "JPG 文件" : "图片";
        throw new InvalidOperationException($"无法将{formatName}写入系统剪贴板。剪贴板可能正被其他程序占用。", lastError);
    }

    private static async Task CopyJpegFileOnceAsync(byte[] jpegBytes, string? existingJpegPath)
    {
        string path = await GetClipboardJpegPathAsync(jpegBytes, existingJpegPath);
        var files = new Specialized.StringCollection
        {
            path
        };

        WinForms.Clipboard.SetFileDropList(files);
    }

    private static async Task<string> GetClipboardJpegPathAsync(byte[] jpegBytes, string? existingJpegPath)
    {
        if (!string.IsNullOrWhiteSpace(existingJpegPath) && File.Exists(existingJpegPath))
            return existingJpegPath;

        Directory.CreateDirectory(ClipboardDirectory);
        CleanupClipboardDirectory();

        string path = Path.Combine(ClipboardDirectory, $"WinUIShot_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
        await File.WriteAllBytesAsync(path, jpegBytes);
        return path;
    }

    private static void CleanupClipboardDirectory()
    {
        try
        {
            var directory = new DirectoryInfo(ClipboardDirectory);
            if (!directory.Exists)
                return;

            DateTime cutoff = DateTime.Now.AddDays(-2);
            foreach (var file in directory.EnumerateFiles("WinUIShot_*.jpg"))
            {
                if (file.LastWriteTime < cutoff)
                    file.Delete();
            }
        }
        catch
        {
            // Clipboard temp cleanup is best-effort only.
        }
    }

    private static async Task CopyBitmapOnceAsync(byte[] jpegBytes)
    {
        var stream = new InMemoryRandomAccessStream();
        var writer = new DataWriter(stream);

        writer.WriteBytes(jpegBytes);
        await writer.StoreAsync();
        await writer.FlushAsync();
        writer.DetachStream();
        writer.Dispose();

        stream.Seek(0);

        var package = new DataPackage
        {
            RequestedOperation = DataPackageOperation.Copy
        };

        package.SetBitmap(RandomAccessStreamReference.CreateFromStream(stream));
        Clipboard.SetContent(package);
        Clipboard.Flush();
    }
}
