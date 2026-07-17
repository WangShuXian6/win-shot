using Microsoft.UI.Dispatching;

namespace WinUIShot.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly Func<Task> _captureAsync;
    private readonly Action _showSettings;
    private readonly Action _exit;
    private readonly System.Windows.Forms.NotifyIcon _notifyIcon;
    private readonly System.Windows.Forms.ContextMenuStrip _contextMenu;
    private readonly System.Drawing.Icon? _ownedIcon;
    private bool _disposed;

    public TrayIconService(
        DispatcherQueue dispatcherQueue,
        Func<Task> captureAsync,
        Action showSettings,
        Action exit)
    {
        _dispatcherQueue = dispatcherQueue;
        _captureAsync = captureAsync;
        _showSettings = showSettings;
        _exit = exit;

        var captureItem = new System.Windows.Forms.ToolStripMenuItem("立即截图");
        captureItem.Click += CaptureItem_Click;

        var settingsItem = new System.Windows.Forms.ToolStripMenuItem("打开设置");
        settingsItem.Click += SettingsItem_Click;

        var exitItem = new System.Windows.Forms.ToolStripMenuItem("退出");
        exitItem.Click += ExitItem_Click;

        _contextMenu = new System.Windows.Forms.ContextMenuStrip();
        _contextMenu.Items.Add(captureItem);
        _contextMenu.Items.Add(settingsItem);
        _contextMenu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        _contextMenu.Items.Add(exitItem);

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        _ownedIcon = File.Exists(iconPath) ? new System.Drawing.Icon(iconPath) : null;

        _notifyIcon = new System.Windows.Forms.NotifyIcon
        {
            ContextMenuStrip = _contextMenu,
            Icon = _ownedIcon ?? System.Drawing.SystemIcons.Application,
            Text = "WinUIShot - 截图工具",
            Visible = true
        };

        _notifyIcon.MouseClick += NotifyIcon_MouseClick;
    }

    private void NotifyIcon_MouseClick(object? sender, System.Windows.Forms.MouseEventArgs e)
    {
        if (e.Button == System.Windows.Forms.MouseButtons.Left)
            Enqueue(_showSettings);
    }

    private void CaptureItem_Click(object? sender, EventArgs e)
    {
        _dispatcherQueue.TryEnqueue(async () => await _captureAsync());
    }

    private void SettingsItem_Click(object? sender, EventArgs e)
    {
        Enqueue(_showSettings);
    }

    private void ExitItem_Click(object? sender, EventArgs e)
    {
        Enqueue(_exit);
    }

    private void Enqueue(Action action)
    {
        _dispatcherQueue.TryEnqueue(() => action());
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.MouseClick -= NotifyIcon_MouseClick;
        _notifyIcon.Dispose();
        _contextMenu.Dispose();
        _ownedIcon?.Dispose();
    }
}
