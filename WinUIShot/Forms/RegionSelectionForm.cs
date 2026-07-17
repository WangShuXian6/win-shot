using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace WinUIShot.Forms;

public sealed class RegionSelectionForm : WinForms.Form
{
    private const int Grip = 6;

    private readonly Drawing.Bitmap _backgroundBitmap;
    private readonly Drawing.Rectangle _virtualBounds;

    private Drawing.Rectangle _selection;
    private Drawing.Point _dragStartPoint;
    private Drawing.Rectangle _selectionAtDragStart;
    private DragMode _dragMode = DragMode.None;

    public RegionSelectionForm(Drawing.Bitmap backgroundBitmap, Drawing.Rectangle virtualBounds)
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
        Cursor = WinForms.Cursors.Cross;

        SetStyle(
            WinForms.ControlStyles.AllPaintingInWmPaint |
            WinForms.ControlStyles.OptimizedDoubleBuffer |
            WinForms.ControlStyles.UserPaint, true);

        MouseDown += OnMouseDownInternal;
        MouseMove += OnMouseMoveInternal;
        MouseUp += OnMouseUpInternal;
        MouseDoubleClick += OnMouseDoubleClickInternal;
        KeyDown += OnKeyDownInternal;
    }

    private enum DragMode
    {
        None,
        Creating,
        Move,
        ResizeLeft,
        ResizeTop,
        ResizeRight,
        ResizeBottom,
        ResizeTopLeft,
        ResizeTopRight,
        ResizeBottomLeft,
        ResizeBottomRight
    }

    public Drawing.Rectangle SelectedVirtualBounds =>
        new(_selection.X + _virtualBounds.X, _selection.Y + _virtualBounds.Y, _selection.Width, _selection.Height);

    protected override void OnPaint(WinForms.PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.DrawImage(_backgroundBitmap, 0, 0, _backgroundBitmap.Width, _backgroundBitmap.Height);

        using var dimBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(110, 0, 0, 0));
        e.Graphics.FillRectangle(dimBrush, ClientRectangle);

        if (_selection.Width > 0 && _selection.Height > 0)
        {
            e.Graphics.DrawImage(_backgroundBitmap, _selection, _selection, Drawing.GraphicsUnit.Pixel);

            using var borderPen = new Drawing.Pen(Drawing.Color.DeepSkyBlue, 2);
            e.Graphics.DrawRectangle(borderPen, _selection);

            using var gripBrush = new Drawing.SolidBrush(Drawing.Color.White);
            foreach (var gripRect in GetGripRects(_selection))
            {
                e.Graphics.FillRectangle(gripBrush, gripRect);
                e.Graphics.DrawRectangle(Drawing.Pens.DeepSkyBlue, gripRect);
            }

            DrawSelectionSizeLabel(e.Graphics);
        }

        DrawHint(e.Graphics);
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

        _dragStartPoint = e.Location;
        _selectionAtDragStart = _selection;

        if (_selection.Width <= 0 || _selection.Height <= 0)
        {
            _dragMode = DragMode.Creating;
            _selection = new Drawing.Rectangle(e.X, e.Y, 0, 0);
        }
        else
        {
            _dragMode = HitTestDragMode(e.Location);

            if (_dragMode == DragMode.None)
            {
                _dragMode = DragMode.Creating;
                _selection = new Drawing.Rectangle(e.X, e.Y, 0, 0);
            }
        }

        Capture = true;
        Invalidate();
    }

    private void OnMouseMoveInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (_dragMode == DragMode.None)
        {
            Cursor = CursorForDragMode(HitTestDragMode(e.Location));
            return;
        }

        var current = e.Location;
        int dx = current.X - _dragStartPoint.X;
        int dy = current.Y - _dragStartPoint.Y;

        _selection = _dragMode switch
        {
            DragMode.Creating => NormalizeRect(_dragStartPoint, current),
            DragMode.Move => new Drawing.Rectangle(
                _selectionAtDragStart.X + dx,
                _selectionAtDragStart.Y + dy,
                _selectionAtDragStart.Width,
                _selectionAtDragStart.Height),
            DragMode.ResizeLeft => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top),
                new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Bottom)),
            DragMode.ResizeRight => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Bottom)),
            DragMode.ResizeTop => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Bottom),
                new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top + dy)),
            DragMode.ResizeBottom => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Bottom + dy)),
            DragMode.ResizeTopLeft => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Bottom),
                new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Top + dy)),
            DragMode.ResizeTopRight => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Bottom),
                new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Top + dy)),
            DragMode.ResizeBottomLeft => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Right, _selectionAtDragStart.Top),
                new Drawing.Point(_selectionAtDragStart.Left + dx, _selectionAtDragStart.Bottom + dy)),
            DragMode.ResizeBottomRight => NormalizeRect(
                new Drawing.Point(_selectionAtDragStart.Left, _selectionAtDragStart.Top),
                new Drawing.Point(_selectionAtDragStart.Right + dx, _selectionAtDragStart.Bottom + dy)),
            _ => _selection
        };

        _selection = ClampToClient(_selection);
        Invalidate();
    }

    private void OnMouseUpInternal(object? sender, WinForms.MouseEventArgs e)
    {
        _dragMode = DragMode.None;
        Capture = false;
        Cursor = CursorForDragMode(HitTestDragMode(e.Location));
        Invalidate();
    }

    private void OnMouseDoubleClickInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (_selection.Width > 1 && _selection.Height > 1 && _selection.Contains(e.Location))
        {
            DialogResult = WinForms.DialogResult.OK;
            Close();
        }
    }

    private void OnKeyDownInternal(object? sender, WinForms.KeyEventArgs e)
    {
        if (e.KeyCode == WinForms.Keys.Escape)
        {
            DialogResult = WinForms.DialogResult.Cancel;
            Close();
            return;
        }

        if (e.KeyCode == WinForms.Keys.Enter && _selection.Width > 1 && _selection.Height > 1)
        {
            DialogResult = WinForms.DialogResult.OK;
            Close();
        }
    }

    private void DrawSelectionSizeLabel(Drawing.Graphics graphics)
    {
        string info = $"{_selection.Width} x {_selection.Height}";
        using var font = new Drawing.Font("Segoe UI", 10, Drawing.FontStyle.Bold);
        var size = graphics.MeasureString(info, font);
        var labelRect = new Drawing.Rectangle(
            _selection.Left,
            Math.Max(0, _selection.Top - (int)size.Height - 8),
            (int)size.Width + 12,
            (int)size.Height + 4);

        using var labelBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(210, 0, 0, 0));
        graphics.FillRectangle(labelBrush, labelRect);
        graphics.DrawString(info, font, Drawing.Brushes.White, labelRect.Left + 6, labelRect.Top + 2);
    }

    private static void DrawHint(Drawing.Graphics graphics)
    {
        using var hintFont = new Drawing.Font("Segoe UI", 10);
        using var hintBrush = new Drawing.SolidBrush(Drawing.Color.White);
        const string hint = "拖动框选；框选后可拖动边缘/角点调整；Enter 确认；Esc 或右键取消";
        graphics.DrawString(hint, hintFont, hintBrush, 16, 16);
    }

    private DragMode HitTestDragMode(Drawing.Point p)
    {
        if (_selection.Width <= 0 || _selection.Height <= 0)
            return DragMode.None;

        var grips = GetGripRects(_selection).ToArray();

        if (grips[0].Contains(p)) return DragMode.ResizeTopLeft;
        if (grips[1].Contains(p)) return DragMode.ResizeTop;
        if (grips[2].Contains(p)) return DragMode.ResizeTopRight;
        if (grips[3].Contains(p)) return DragMode.ResizeLeft;
        if (grips[4].Contains(p)) return DragMode.ResizeRight;
        if (grips[5].Contains(p)) return DragMode.ResizeBottomLeft;
        if (grips[6].Contains(p)) return DragMode.ResizeBottom;
        if (grips[7].Contains(p)) return DragMode.ResizeBottomRight;

        var leftRect = new Drawing.Rectangle(
            _selection.Left - Grip,
            _selection.Top + Grip,
            Grip * 2,
            Math.Max(0, _selection.Height - Grip * 2));
        var rightRect = new Drawing.Rectangle(
            _selection.Right - Grip,
            _selection.Top + Grip,
            Grip * 2,
            Math.Max(0, _selection.Height - Grip * 2));
        var topRect = new Drawing.Rectangle(
            _selection.Left + Grip,
            _selection.Top - Grip,
            Math.Max(0, _selection.Width - Grip * 2),
            Grip * 2);
        var bottomRect = new Drawing.Rectangle(
            _selection.Left + Grip,
            _selection.Bottom - Grip,
            Math.Max(0, _selection.Width - Grip * 2),
            Grip * 2);

        if (leftRect.Contains(p)) return DragMode.ResizeLeft;
        if (rightRect.Contains(p)) return DragMode.ResizeRight;
        if (topRect.Contains(p)) return DragMode.ResizeTop;
        if (bottomRect.Contains(p)) return DragMode.ResizeBottom;

        return _selection.Contains(p) ? DragMode.Move : DragMode.None;
    }

    private static IEnumerable<Drawing.Rectangle> GetGripRects(Drawing.Rectangle r)
    {
        yield return new Drawing.Rectangle(r.Left - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left + r.Width / 2 - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Top - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left - Grip, r.Top + r.Height / 2 - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Top + r.Height / 2 - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Left + r.Width / 2 - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
        yield return new Drawing.Rectangle(r.Right - Grip, r.Bottom - Grip, Grip * 2, Grip * 2);
    }

    private static WinForms.Cursor CursorForDragMode(DragMode mode)
    {
        return mode switch
        {
            DragMode.Move => WinForms.Cursors.SizeAll,
            DragMode.ResizeLeft or DragMode.ResizeRight => WinForms.Cursors.SizeWE,
            DragMode.ResizeTop or DragMode.ResizeBottom => WinForms.Cursors.SizeNS,
            DragMode.ResizeTopLeft or DragMode.ResizeBottomRight => WinForms.Cursors.SizeNWSE,
            DragMode.ResizeTopRight or DragMode.ResizeBottomLeft => WinForms.Cursors.SizeNESW,
            _ => WinForms.Cursors.Cross
        };
    }

    private Drawing.Rectangle ClampToClient(Drawing.Rectangle rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return rect;

        int width = Math.Min(rect.Width, ClientSize.Width);
        int height = Math.Min(rect.Height, ClientSize.Height);
        int x = Math.Clamp(rect.X, 0, Math.Max(0, ClientSize.Width - width));
        int y = Math.Clamp(rect.Y, 0, Math.Max(0, ClientSize.Height - height));

        return new Drawing.Rectangle(x, y, width, height);
    }

    private static Drawing.Rectangle NormalizeRect(Drawing.Point p1, Drawing.Point p2)
    {
        int x = Math.Min(p1.X, p2.X);
        int y = Math.Min(p1.Y, p2.Y);
        int width = Math.Abs(p1.X - p2.X);
        int height = Math.Abs(p1.Y - p2.Y);

        return new Drawing.Rectangle(x, y, width, height);
    }
}

