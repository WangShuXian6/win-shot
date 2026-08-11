using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using WinRT.Interop;
using WinUIShot.Interop;

namespace WinUIShot;

public sealed partial class FloatingToolWindow : Window
{
    private const int FloatingWindowSizeDip = 72;
    private const int DefaultDpi = 96;

    private IntPtr _hwnd;
    private AppWindow? _appWindow;

    private bool _pendingDrag;
    private bool _dragging;
    private bool _suppressNextClick;
    private NativeMethods.POINT _dragStartCursor;
    private PointInt32 _dragStartWindowPosition;
    private int _statusToken;

    public FloatingToolWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        RegisterDragHandlers();
    }

    public void InitializeAfterActivation()
    {
        _hwnd = WindowNative.GetWindowHandle(this);
        _appWindow = AppWindow.GetFromWindowId(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(_hwnd));

        if (_appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = true;
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        MakeWindowBorderlessToolWindow();

        var settings = App.SettingsService.Settings;
        int x = settings.FloatingWindowX ?? (NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN) +
                                             NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN) - 96);
        int y = settings.FloatingWindowY ?? (NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN) + 120);

        // AppWindow sizes use physical pixels, while the XAML surface is measured in DIPs.
        // Move first so GetDpiForWindow reports the DPI of the monitor that owns the
        // restored position, then size the HWND to exactly 72 DIPs on that monitor.
        _appWindow?.Move(new PointInt32(x, y));
        int physicalWindowSize = GetPhysicalWindowSize();
        PointInt32 visiblePosition = GetVisiblePosition(x, y, physicalWindowSize, physicalWindowSize);
        _appWindow?.MoveAndResize(new RectInt32(
            visiblePosition.X,
            visiblePosition.Y,
            physicalWindowSize,
            physicalWindowSize));

        if (settings.FloatingWindowX != visiblePosition.X ||
            settings.FloatingWindowY != visiblePosition.Y)
        {
            settings.FloatingWindowX = visiblePosition.X;
            settings.FloatingWindowY = visiblePosition.Y;
            App.SettingsService.Save();
        }

        ApplySmoothWindowCorners();
    }

    private PointInt32 GetVisiblePosition(int x, int y, int windowWidth, int windowHeight)
    {
        var point = new NativeMethods.POINT(x, y);
        IntPtr monitor = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new NativeMethods.MONITORINFO
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>()
        };

        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return new PointInt32(x, y);

        int maxX = Math.Max(info.rcWork.Left, info.rcWork.Right - windowWidth);
        int maxY = Math.Max(info.rcWork.Top, info.rcWork.Bottom - windowHeight);

        return new PointInt32(
            Math.Clamp(x, info.rcWork.Left, maxX),
            Math.Clamp(y, info.rcWork.Top, maxY));
    }

    private int GetPhysicalWindowSize()
    {
        uint dpi = _hwnd == IntPtr.Zero ? 0 : NativeMethods.GetDpiForWindow(_hwnd);
        if (dpi == 0)
            dpi = DefaultDpi;

        return Math.Max(
            FloatingWindowSizeDip,
            (int)Math.Round(
                FloatingWindowSizeDip * dpi / (double)DefaultDpi,
                MidpointRounding.AwayFromZero));
    }

    public void HideTemporarily()
    {
        _appWindow?.Hide();
    }

    public void ShowTemporarily()
    {
        _appWindow?.Show();
    }

    public async void ShowTransientStatus(string message)
    {
        bool isError = message.Contains("失败", StringComparison.Ordinal);
        SuccessStatusBadge.Visibility = isError ? Visibility.Collapsed : Visibility.Visible;
        ErrorStatusBadge.Visibility = isError ? Visibility.Visible : Visibility.Collapsed;

        int token = ++_statusToken;
        await Task.Delay(1500);

        if (token == _statusToken)
        {
            SuccessStatusBadge.Visibility = Visibility.Collapsed;
            ErrorStatusBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void MakeWindowBorderlessToolWindow()
    {
        IntPtr stylePtr = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE);
        long style = stylePtr.ToInt64();

        style &= ~NativeMethods.WS_CAPTION;
        style &= ~NativeMethods.WS_THICKFRAME;
        style &= ~NativeMethods.WS_MINIMIZEBOX;
        style &= ~NativeMethods.WS_MAXIMIZEBOX;
        style &= ~NativeMethods.WS_SYSMENU;

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE, new IntPtr(style));

        IntPtr exStylePtr = NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        long exStyle = exStylePtr.ToInt64();

        exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;

        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        NativeMethods.SetWindowPos(
            _hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE |
            NativeMethods.SWP_NOSIZE |
            NativeMethods.SWP_NOZORDER |
            NativeMethods.SWP_NOACTIVATE |
            NativeMethods.SWP_FRAMECHANGED);
    }

    private void ApplySmoothWindowCorners()
    {
        int preference = NativeMethods.DWMWCP_ROUND;

        NativeMethods.DwmSetWindowAttribute(
            _hwnd,
            NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
            ref preference,
            sizeof(int));
    }

    private void RegisterDragHandlers()
    {
        RootGrid.AddHandler(
            UIElement.PointerPressedEvent,
            new PointerEventHandler(RootGrid_PointerPressed),
            true);

        RootGrid.AddHandler(
            UIElement.PointerMovedEvent,
            new PointerEventHandler(RootGrid_PointerMoved),
            true);

        RootGrid.AddHandler(
            UIElement.PointerReleasedEvent,
            new PointerEventHandler(RootGrid_PointerReleased),
            true);

        RootGrid.AddHandler(
            UIElement.PointerCanceledEvent,
            new PointerEventHandler(RootGrid_PointerCanceled),
            true);
    }

    private async void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }

        await App.MainWindowInstance.TriggerCaptureAsync(null);
    }

    private async void CaptureMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await App.MainWindowInstance.TriggerCaptureAsync(null);
    }

    private void OpenSettingsMenuItem_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindowInstance.Activate();
    }

    private void ExitMenuItem_Click(object sender, RoutedEventArgs e)
    {
        App.MainWindowInstance.SafeShutdown();
    }

    private void RootGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_appWindow is null)
            return;

        var point = e.GetCurrentPoint(RootGrid);
        if (!point.Properties.IsLeftButtonPressed)
            return;

        _pendingDrag = true;
        _dragging = false;
        _suppressNextClick = false;
        NativeMethods.GetCursorPos(out _dragStartCursor);
        _dragStartWindowPosition = _appWindow.Position;
    }

    private void RootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_pendingDrag || _appWindow is null)
            return;

        NativeMethods.GetCursorPos(out var current);
        int dx = current.X - _dragStartCursor.X;
        int dy = current.Y - _dragStartCursor.Y;

        if (!_dragging)
        {
            if (Math.Abs(dx) < 4 && Math.Abs(dy) < 4)
                return;

            _dragging = true;
            _suppressNextClick = true;
            RootGrid.CapturePointer(e.Pointer);
        }

        _appWindow.Move(new PointInt32(
            _dragStartWindowPosition.X + dx,
            _dragStartWindowPosition.Y + dy));

        e.Handled = true;
    }

    private void RootGrid_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_pendingDrag || _appWindow is null)
            return;

        _pendingDrag = false;

        if (!_dragging)
            return;

        _dragging = false;
        RootGrid.ReleasePointerCapture(e.Pointer);
        e.Handled = true;

        DockToNearestEdge();
    }

    private void RootGrid_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        _pendingDrag = false;
        _dragging = false;
        RootGrid.ReleasePointerCapture(e.Pointer);
    }

    private void DockToNearestEdge()
    {
        if (_appWindow is null)
            return;

        var currentPos = _appWindow.Position;
        var pt = new NativeMethods.POINT(currentPos.X, currentPos.Y);
        IntPtr monitor = NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);

        var info = new NativeMethods.MONITORINFO
        {
            cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>()
        };

        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return;

        int physicalWindowSize = GetPhysicalWindowSize();
        int width = physicalWindowSize;
        int height = physicalWindowSize;

        int left = info.rcWork.Left;
        int top = info.rcWork.Top;
        int right = info.rcWork.Right;
        int bottom = info.rcWork.Bottom;

        int distLeft = Math.Abs(currentPos.X - left);
        int distRight = Math.Abs((right - width) - currentPos.X);
        int distTop = Math.Abs(currentPos.Y - top);
        int distBottom = Math.Abs((bottom - height) - currentPos.Y);

        int min = new[] { distLeft, distRight, distTop, distBottom }.Min();

        int newX = currentPos.X;
        int newY = currentPos.Y;

        if (min == distLeft) newX = left;
        else if (min == distRight) newX = right - width;
        else if (min == distTop) newY = top;
        else newY = bottom - height;

        newX = Math.Clamp(newX, left, right - width);
        newY = Math.Clamp(newY, top, bottom - height);

        _appWindow.MoveAndResize(new RectInt32(newX, newY, width, height));

        App.SettingsService.Settings.FloatingWindowX = newX;
        App.SettingsService.Settings.FloatingWindowY = newY;
        App.SettingsService.Save();
    }
}
