using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;
using WinUIShot.Forms;
using WinUIShot.Models;
using WinUIShot.Services;

namespace WinUIShot;

public sealed partial class MainWindow : Window
{
    private readonly ScreenshotService _screenshotService = new();
    private readonly ClipboardService _clipboardService = new();

    private HotkeyService? _hotkeyService;
    private FloatingToolWindow? _floatingWindow;
    private AppWindow? _appWindow;
    private IntPtr _hwnd;
    private bool _initialized;
    private bool _isCapturing;
    private bool _isShuttingDown;

    public MainWindow()
    {
        InitializeComponent();

        AppWindow.SetIcon("Assets/AppIcon.ico");

        LoadSettingsToUi();
    }

    public void InitializeAfterActivation()
    {
        if (_initialized)
            return;

        _initialized = true;
        _hwnd = WindowNative.GetWindowHandle(this);

        _appWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd));
        _appWindow?.Resize(new Windows.Graphics.SizeInt32(900, 760));

        if (_appWindow is not null)
            _appWindow.Closing += MainWindow_Closing;

        _hotkeyService = new HotkeyService(_hwnd, DispatcherQueue, OnHotkeyTriggeredAsync);

        var settings = App.SettingsService.Settings;
        if (_hotkeyService.TryRegister(settings.Hotkey, out string error))
        {
            ShowStatus($"热键已注册：{settings.Hotkey}", false);
        }
        else
        {
            ShowStatus(error, true);
        }
    }

    public void AttachFloatingWindow(FloatingToolWindow floatingToolWindow)
    {
        _floatingWindow = floatingToolWindow;
    }

    public void ShowFromTray()
    {
        _appWindow?.Show();
        Activate();
    }

    public async Task TriggerCaptureAsync(CaptureMode? forcedMode)
    {
        if (_isCapturing)
            return;

        _isCapturing = true;
        bool mainWindowHidden = false;

        try
        {
            var settings = App.SettingsService.Settings;
            var mode = forcedMode ?? settings.DefaultCaptureMode;

            _floatingWindow?.HideTemporarily();
            if (mode == CaptureMode.Window)
            {
                _appWindow?.Hide();
                mainWindowHidden = true;
            }

            await Task.Delay(120);

            using var captured = _screenshotService.CaptureVirtualScreen();
            using var finalBitmap = BuildFinalBitmap(mode, captured);

            if (mainWindowHidden)
            {
                _appWindow?.Show();
                mainWindowHidden = false;
            }

            if (finalBitmap is null)
            {
                ShowStatus("已取消截图。", false);
                return;
            }

            byte[] jpegBytes = _screenshotService.EncodeJpeg(finalBitmap, settings.JpegQuality);

            string? savedPath = null;
            string? saveError = null;
            string? clipboardError = null;

            if (settings.SaveBehavior != SaveBehavior.ClipboardOnly)
            {
                try
                {
                    savedPath = settings.SaveBehavior switch
                    {
                        SaveBehavior.AutoSaveToDefaultFolder => await AutoSaveAsync(jpegBytes, settings.DefaultSaveFolder),
                        SaveBehavior.AskEveryTime => await AskSaveAsync(jpegBytes),
                        _ => null
                    };
                }
                catch (Exception ex)
                {
                    saveError = GetRootMessage(ex);
                }
            }

            try
            {
                await _clipboardService.CopyJpegAsync(
                    jpegBytes,
                    settings.CopyJpegFileToClipboard,
                    savedPath);
            }
            catch (Exception ex)
            {
                clipboardError = GetRootMessage(ex);
            }

            bool copied = clipboardError is null;
            bool saved = !string.IsNullOrWhiteSpace(savedPath);

            if (copied && saved)
            {
                ShowStatus($"{GetClipboardSuccessText(settings)}，并保存到：{savedPath}", InfoBarSeverity.Success);
                _floatingWindow?.ShowTransientStatus("已复制并保存");
                return;
            }

            if (copied && settings.SaveBehavior == SaveBehavior.ClipboardOnly)
            {
                ShowStatus(GetClipboardSuccessText(settings) + "。", InfoBarSeverity.Success);
                _floatingWindow?.ShowTransientStatus("已复制");
                return;
            }

            if (copied && settings.SaveBehavior == SaveBehavior.AskEveryTime && !saved && saveError is null)
            {
                ShowStatus(GetClipboardSuccessText(settings) + "；已取消另存为。", InfoBarSeverity.Success);
                _floatingWindow?.ShowTransientStatus("已复制");
                return;
            }

            if (saved)
            {
                ShowStatus($"截图已保存到：{savedPath}；但复制到剪贴板失败：{clipboardError}", InfoBarSeverity.Warning);
                _floatingWindow?.ShowTransientStatus("已保存");
                return;
            }

            if (copied && saveError is not null)
            {
                ShowStatus($"{GetClipboardSuccessText(settings)}；但保存失败：{saveError}", InfoBarSeverity.Warning);
                _floatingWindow?.ShowTransientStatus("已复制");
                return;
            }

            string detail = saveError is null
                ? clipboardError ?? "未知错误"
                : $"{clipboardError ?? "剪贴板未写入"}；保存失败：{saveError}";

            throw new InvalidOperationException(detail);
        }
        catch (Exception ex)
        {
            ShowStatus("截图失败：" + ex.Message, true);
            _floatingWindow?.ShowTransientStatus("截图失败");
        }
        finally
        {
            if (mainWindowHidden)
                _appWindow?.Show();

            _floatingWindow?.ShowTemporarily();
            _isCapturing = false;
        }
    }

    public void SafeShutdown()
    {
        if (_isShuttingDown)
            return;

        _isShuttingDown = true;

        try
        {
            _hotkeyService?.Dispose();
            App.TrayIconService?.Dispose();
        }
        catch
        {
            // The app is already shutting down.
        }

        Application.Current.Exit();
    }

    private global::System.Drawing.Bitmap? BuildFinalBitmap(CaptureMode mode, CapturedScreen captured)
    {
        if (mode == CaptureMode.FullScreen)
            return (global::System.Drawing.Bitmap)captured.Bitmap.Clone();

        if (mode == CaptureMode.Window)
            return BuildWindowBitmap(captured);

        using var selector = new RegionSelectionForm(
            captured.Bitmap,
            captured.VirtualBounds,
            App.SettingsService.Settings.AnnotationColorArgb);
        var result = selector.ShowDialog();

        PersistAnnotationColor(selector.SelectedAnnotationColorArgb);

        if (result != System.Windows.Forms.DialogResult.OK)
            return null;

        return selector.CreateSelectedBitmap();
    }

    private global::System.Drawing.Bitmap? BuildWindowBitmap(CapturedScreen captured)
    {
        using var selector = new WindowSelectionForm(captured.Bitmap, captured.VirtualBounds);
        var result = selector.ShowDialog();

        if (result != System.Windows.Forms.DialogResult.OK)
            return null;

        var selection = selector.SelectedVirtualBounds;
        if (selection.Width <= 1 || selection.Height <= 1)
            return null;

        return _screenshotService.Crop(captured, selection);
    }

    private static void PersistAnnotationColor(int annotationColorArgb)
    {
        var current = App.SettingsService.Settings;
        if (current.AnnotationColorArgb == annotationColorArgb)
            return;

        var updated = current.Clone();
        updated.AnnotationColorArgb = annotationColorArgb;
        App.SettingsService.Replace(updated);
    }

    private async Task<string?> AutoSaveAsync(byte[] bytes, string folder)
    {
        string path = _screenshotService.BuildAutoSavePath(folder);
        await _screenshotService.SaveToPathAsync(path, bytes);
        return path;
    }

    private async Task<string?> AskSaveAsync(byte[] bytes)
    {
        var picker = new FileSavePicker();
        InitializeWithWindow.Initialize(picker, _hwnd);

        picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        picker.SuggestedFileName = $"Screenshot_{DateTime.Now:yyyyMMdd_HHmmss}";
        picker.FileTypeChoices.Add("JPEG image", new List<string> { ".jpg" });

        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null)
            return null;

        await FileIO.WriteBytesAsync(file, bytes);
        return file.Path;
    }

    private void LoadSettingsToUi()
    {
        var settings = App.SettingsService.Settings;

        SelectComboItemByTag(DefaultModeComboBox, settings.DefaultCaptureMode.ToString());
        QualityNumberBox.Value = settings.JpegQuality;
        SaveFolderTextBox.Text = settings.DefaultSaveFolder;
        HotkeyTextBox.Text = settings.Hotkey.ToString();
        SelectComboItemByTag(SaveBehaviorComboBox, settings.SaveBehavior.ToString());
        CopyJpegFileToggle.IsOn = settings.CopyJpegFileToClipboard;
    }

    private bool ReadSettingsFromUi(out AppSettings updated, out string error)
    {
        error = string.Empty;
        var current = App.SettingsService.Settings;
        updated = current.Clone();

        if (!AppHotkey.TryParse(HotkeyTextBox.Text, out var hotkey, out error))
            return false;

        double qualityValue = double.IsNaN(QualityNumberBox.Value) ? 90 : QualityNumberBox.Value;

        updated.JpegQuality = (int)Math.Clamp(Math.Round(qualityValue), 0, 100);
        updated.Hotkey = hotkey;
        updated.DefaultSaveFolder = SaveFolderTextBox.Text;
        updated.DefaultCaptureMode = Enum.Parse<CaptureMode>(GetSelectedTag(DefaultModeComboBox));
        updated.SaveBehavior = Enum.Parse<SaveBehavior>(GetSelectedTag(SaveBehaviorComboBox));
        updated.CopyJpegFileToClipboard = CopyJpegFileToggle.IsOn;
        return true;
    }

    private async Task OnHotkeyTriggeredAsync()
    {
        await TriggerCaptureAsync(null);
    }

    private async void ChooseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            InitializeWithWindow.Initialize(picker, _hwnd);
            picker.FileTypeFilter.Add("*");

            StorageFolder? folder = await picker.PickSingleFolderAsync();
            if (folder is null)
                return;

            SaveFolderTextBox.Text = folder.Path;

            var updated = App.SettingsService.Settings.Clone();
            updated.DefaultSaveFolder = folder.Path;
            App.SettingsService.Replace(updated);

            ShowStatus("默认保存目录已更新。", false);
        }
        catch (Exception ex)
        {
            ShowStatus("选择目录失败：" + ex.Message, true);
        }
    }

    private void ApplySettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!ReadSettingsFromUi(out var updated, out string error))
        {
            ShowStatus(error, true);
            return;
        }

        if (_hotkeyService is not null)
        {
            var previousHotkey = App.SettingsService.Settings.Hotkey;
            if (!_hotkeyService.TryRegister(updated.Hotkey, out string registerError))
            {
                _hotkeyService.TryRegister(previousHotkey, out _);
                ShowStatus(registerError, true);
                return;
            }
        }

        App.SettingsService.Replace(updated);
        ShowStatus($"设置已保存，热键已更新为：{updated.Hotkey}", false);
    }

    private async void RectangleCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await TriggerCaptureAsync(CaptureMode.Rectangle);
    }

    private async void WindowCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await TriggerCaptureAsync(CaptureMode.Window);
    }

    private async void FullCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await TriggerCaptureAsync(CaptureMode.FullScreen);
    }

    private void MainWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isShuttingDown)
            return;

        args.Cancel = true;
        sender.Hide();
    }

    private void ShowStatus(string message, bool isError)
    {
        ShowStatus(message, isError ? InfoBarSeverity.Error : InfoBarSeverity.Success);
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        StatusInfoBar.IsOpen = true;
        StatusInfoBar.Message = message;
        StatusInfoBar.Severity = severity;
    }

    private static string GetRootMessage(Exception ex)
    {
        while (ex.InnerException is not null)
            ex = ex.InnerException;

        return ex.Message;
    }

    private static string GetClipboardSuccessText(AppSettings settings)
    {
        return settings.CopyJpegFileToClipboard
            ? "截图已复制为 JPG 文件"
            : "截图已复制到系统剪贴板";
    }

    private static void SelectComboItemByTag(ComboBox comboBox, string tag)
    {
        foreach (var item in comboBox.Items)
        {
            if (item is ComboBoxItem cbItem &&
                string.Equals(cbItem.Tag?.ToString(), tag, StringComparison.Ordinal))
            {
                comboBox.SelectedItem = cbItem;
                return;
            }
        }

        if (comboBox.Items.Count > 0)
            comboBox.SelectedIndex = 0;
    }

    private static string GetSelectedTag(ComboBox comboBox)
    {
        if (comboBox.SelectedItem is ComboBoxItem item && item.Tag is not null)
            return item.Tag.ToString()!;

        throw new InvalidOperationException("未选择有效项。");
    }
}
