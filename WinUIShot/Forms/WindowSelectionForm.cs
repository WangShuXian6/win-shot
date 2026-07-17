using System.Runtime.InteropServices;
using System.Text;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using WinUIShot.Interop;

namespace WinUIShot.Forms;

public sealed class WindowSelectionForm : WinForms.Form
{
    private readonly Drawing.Bitmap _backgroundBitmap;
    private readonly Drawing.Rectangle _virtualBounds;
    private WindowCandidate? _hoveredWindow;

    public WindowSelectionForm(Drawing.Bitmap backgroundBitmap, Drawing.Rectangle virtualBounds)
    {
        _backgroundBitmap = backgroundBitmap;
        _virtualBounds = virtualBounds;

        AutoScaleMode = WinForms.AutoScaleMode.None;
        FormBorderStyle = WinForms.FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = WinForms.FormStartPosition.Manual;
        Bounds = virtualBounds;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = WinForms.Cursors.Hand;

        SetStyle(
            WinForms.ControlStyles.AllPaintingInWmPaint |
            WinForms.ControlStyles.OptimizedDoubleBuffer |
            WinForms.ControlStyles.UserPaint, true);

        MouseMove += OnMouseMoveInternal;
        MouseDown += OnMouseDownInternal;
        KeyDown += OnKeyDownInternal;
    }

    public Drawing.Rectangle SelectedVirtualBounds { get; private set; }

    public string SelectedWindowTitle { get; private set; } = string.Empty;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UpdateHoveredWindow(PointToClient(WinForms.Cursor.Position));
    }

    protected override void OnPaint(WinForms.PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.DrawImage(_backgroundBitmap, 0, 0, _backgroundBitmap.Width, _backgroundBitmap.Height);

        using var dimBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(118, 0, 0, 0));
        e.Graphics.FillRectangle(dimBrush, ClientRectangle);

        if (_hoveredWindow is { } candidate)
        {
            Drawing.Rectangle localRect = ToLocalRectangle(candidate.Bounds);
            localRect.Intersect(ClientRectangle);

            if (localRect.Width > 1 && localRect.Height > 1)
            {
                e.Graphics.DrawImage(_backgroundBitmap, localRect, localRect, Drawing.GraphicsUnit.Pixel);

                using var outerPen = new Drawing.Pen(Drawing.Color.FromArgb(230, 42, 216, 255), 3);
                using var innerPen = new Drawing.Pen(Drawing.Color.FromArgb(210, 255, 255, 255), 1);
                e.Graphics.DrawRectangle(outerPen, Inset(localRect, 1));
                e.Graphics.DrawRectangle(innerPen, Inset(localRect, 5));

                DrawWindowLabel(e.Graphics, candidate, localRect);
            }
        }

        DrawHint(e.Graphics);
    }

    private void OnMouseMoveInternal(object? sender, WinForms.MouseEventArgs e)
    {
        UpdateHoveredWindow(e.Location);
    }

    private void OnMouseDownInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (e.Button == WinForms.MouseButtons.Right)
        {
            DialogResult = WinForms.DialogResult.Cancel;
            Close();
            return;
        }

        if (e.Button != WinForms.MouseButtons.Left)
            return;

        ConfirmHoveredWindow();
    }

    private void OnKeyDownInternal(object? sender, WinForms.KeyEventArgs e)
    {
        if (e.KeyCode == WinForms.Keys.Escape)
        {
            DialogResult = WinForms.DialogResult.Cancel;
            Close();
            return;
        }

        if (e.KeyCode == WinForms.Keys.Enter)
            ConfirmHoveredWindow();
    }

    private void ConfirmHoveredWindow()
    {
        if (_hoveredWindow is not { } candidate)
            return;

        var selected = candidate.Bounds;
        selected.Intersect(_virtualBounds);

        if (selected.Width <= 1 || selected.Height <= 1)
            return;

        SelectedVirtualBounds = selected;
        SelectedWindowTitle = candidate.Title;
        DialogResult = WinForms.DialogResult.OK;
        Close();
    }

    private void UpdateHoveredWindow(Drawing.Point localPoint)
    {
        var virtualPoint = new NativeMethods.POINT(
            localPoint.X + _virtualBounds.X,
            localPoint.Y + _virtualBounds.Y);

        var candidate = FindWindowAt(virtualPoint);

        if (candidate?.Hwnd == _hoveredWindow?.Hwnd &&
            candidate?.Bounds == _hoveredWindow?.Bounds)
        {
            return;
        }

        _hoveredWindow = candidate;
        Invalidate();
    }

    private WindowCandidate? FindWindowAt(NativeMethods.POINT point)
    {
        WindowCandidate? found = null;
        int currentProcessId = Environment.ProcessId;

        NativeMethods.EnumWindows((hWnd, _) =>
        {
            if (hWnd == Handle ||
                !NativeMethods.IsWindowVisible(hWnd) ||
                NativeMethods.IsIconic(hWnd) ||
                IsCloaked(hWnd))
            {
                return true;
            }

            NativeMethods.GetWindowThreadProcessId(hWnd, out uint processId);
            if (processId == currentProcessId)
                return true;

            if (!TryGetWindowBounds(hWnd, out var bounds) ||
                bounds.Width < 24 ||
                bounds.Height < 24 ||
                !bounds.Contains(point.X, point.Y))
            {
                return true;
            }

            found = new WindowCandidate(hWnd, bounds, GetWindowTitle(hWnd));
            return false;
        }, IntPtr.Zero);

        return found;
    }

    private static bool TryGetWindowBounds(IntPtr hWnd, out Drawing.Rectangle bounds)
    {
        bounds = Drawing.Rectangle.Empty;

        int result = NativeMethods.DwmGetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
            out NativeMethods.RECT rect,
            Marshal.SizeOf<NativeMethods.RECT>());

        if (result != 0 && !NativeMethods.GetWindowRect(hWnd, out rect))
            return false;

        bounds = Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return bounds.Width > 0 && bounds.Height > 0;
    }

    private static bool IsCloaked(IntPtr hWnd)
    {
        int result = NativeMethods.DwmGetWindowAttribute(
            hWnd,
            NativeMethods.DWMWA_CLOAKED,
            out int cloaked,
            sizeof(int));

        return result == 0 && cloaked != 0;
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        int length = NativeMethods.GetWindowTextLength(hWnd);
        if (length <= 0)
            return "窗口";

        var builder = new StringBuilder(length + 1);
        int written = NativeMethods.GetWindowText(hWnd, builder, builder.Capacity);
        return written > 0 ? builder.ToString() : "窗口";
    }

    private Drawing.Rectangle ToLocalRectangle(Drawing.Rectangle virtualRectangle)
    {
        var local = virtualRectangle;
        local.Offset(-_virtualBounds.X, -_virtualBounds.Y);
        return local;
    }

    private static Drawing.Rectangle Inset(Drawing.Rectangle rectangle, int amount)
    {
        rectangle.Inflate(-amount, -amount);
        return rectangle;
    }

    private static void DrawHint(Drawing.Graphics graphics)
    {
        using var hintFont = new Drawing.Font("Segoe UI", 10);
        using var hintBrush = new Drawing.SolidBrush(Drawing.Color.White);
        const string hint = "移动鼠标选择窗口；单击或 Enter 确认；Esc 或右键取消";
        graphics.DrawString(hint, hintFont, hintBrush, 16, 16);
    }

    private static void DrawWindowLabel(
        Drawing.Graphics graphics,
        WindowCandidate candidate,
        Drawing.Rectangle localRect)
    {
        string title = string.IsNullOrWhiteSpace(candidate.Title) ? "窗口" : candidate.Title;
        string info = $"{title}  {candidate.Bounds.Width} x {candidate.Bounds.Height}";
        using var font = new Drawing.Font("Segoe UI", 10, Drawing.FontStyle.Bold);
        var measured = graphics.MeasureString(info, font);

        int labelWidth = Math.Min((int)measured.Width + 16, Math.Max(160, localRect.Width));
        int labelHeight = (int)measured.Height + 8;
        int labelX = Math.Clamp(localRect.Left, 0, Math.Max(0, graphics.VisibleClipBounds.Width > labelWidth ? (int)graphics.VisibleClipBounds.Width - labelWidth : 0));
        int labelY = localRect.Top - labelHeight - 8;

        if (labelY < 8)
            labelY = Math.Min(localRect.Bottom + 8, (int)graphics.VisibleClipBounds.Height - labelHeight - 8);

        var labelRect = new Drawing.Rectangle(labelX, Math.Max(8, labelY), labelWidth, labelHeight);

        using var labelBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(224, 0, 0, 0));
        graphics.FillRectangle(labelBrush, labelRect);

        using var textBrush = new Drawing.SolidBrush(Drawing.Color.White);
        using var format = new Drawing.StringFormat
        {
            Trimming = Drawing.StringTrimming.EllipsisCharacter,
            FormatFlags = Drawing.StringFormatFlags.NoWrap
        };

        var textRect = new Drawing.RectangleF(labelRect.Left + 8, labelRect.Top + 4, labelRect.Width - 16, labelRect.Height - 8);
        graphics.DrawString(info, font, textBrush, textRect, format);
    }

    private sealed record WindowCandidate(IntPtr Hwnd, Drawing.Rectangle Bounds, string Title);
}
