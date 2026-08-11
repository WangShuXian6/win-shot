using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using WinForms = System.Windows.Forms;

namespace WinUIShot.Forms;

public sealed class RegionSelectionForm : WinForms.Form
{
    private const int BaseGripSize = 6;
    private const int BaseRectangleStrokeWidth = 3;
    private const int BaseMosaicBrushDiameter = 28;
    private const int BaseMosaicBlockSize = 10;
    private const int BaseToolbarGap = 8;
    private const int BaseToolbarButtonSize = 36;
    private const int BaseToolbarIconSize = 20;

    private readonly Drawing.Bitmap _backgroundBitmap;
    private readonly Drawing.Rectangle _virtualBounds;
    private readonly List<ScreenshotAnnotation> _annotations = [];
    private readonly List<Drawing.Point> _currentStrokePoints = [];
    private readonly WinForms.ToolStrip _toolStrip;

    private WinForms.ToolStripButton _selectionToolButton = null!;
    private WinForms.ToolStripButton _rectangleToolButton = null!;
    private WinForms.ToolStripButton _mosaicBrushToolButton = null!;
    private WinForms.ToolStripButton _mosaicRectangleToolButton = null!;
    private WinForms.ToolStripDropDownButton _colorDropDownButton = null!;
    private WinForms.ToolStripButton _undoButton = null!;
    private MosaicSourceCache? _mosaicSource;

    private Drawing.Rectangle _selection;
    private Drawing.Point _dragStartPoint;
    private Drawing.Rectangle _selectionAtDragStart;
    private DragMode _dragMode = DragMode.None;
    private AnnotationTool _activeTool = AnnotationTool.Selection;
    private Drawing.Color _annotationColor;
    private bool _isAnnotationDrawing;
    private Drawing.Point _annotationStartPoint;
    private Drawing.Point _annotationCurrentPoint;
    private int _annotationDragColorArgb;

    public RegionSelectionForm(
        Drawing.Bitmap backgroundBitmap,
        Drawing.Rectangle virtualBounds,
        int annotationColorArgb)
    {
        _backgroundBitmap = backgroundBitmap;
        _virtualBounds = virtualBounds;
        _annotationColor = ToOpaqueColor(annotationColorArgb);

        AutoScaleMode = WinForms.AutoScaleMode.None;
        AccessibleName = "截图区域选择与标注";
        Text = "截图区域选择与标注";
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

        _toolStrip = CreateToolStrip();
        Controls.Add(_toolStrip);
        _toolStrip.BringToFront();

        MouseDown += OnMouseDownInternal;
        MouseMove += OnMouseMoveInternal;
        MouseUp += OnMouseUpInternal;
        MouseDoubleClick += OnMouseDoubleClickInternal;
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

    private enum ToolIcon
    {
        Selection,
        Rectangle,
        MosaicBrush,
        MosaicRectangle,
        Undo,
        Cancel,
        Confirm
    }

    public Drawing.Rectangle SelectedVirtualBounds =>
        new(_selection.X + _virtualBounds.X, _selection.Y + _virtualBounds.Y, _selection.Width, _selection.Height);

    public int SelectedAnnotationColorArgb => _annotationColor.ToArgb();

    public Drawing.Bitmap CreateSelectedBitmap()
    {
        if (_annotations.Any(IsMosaicAnnotation))
            EnsureMosaicSource();

        return ScreenshotAnnotationRenderer.CreateSelectedBitmap(
            _backgroundBitmap,
            _selection,
            _annotations,
            _mosaicSource);
    }

    protected override void OnPaint(WinForms.PaintEventArgs e)
    {
        base.OnPaint(e);

        e.Graphics.DrawImage(_backgroundBitmap, 0, 0, _backgroundBitmap.Width, _backgroundBitmap.Height);

        using var dimBrush = new Drawing.SolidBrush(Drawing.Color.FromArgb(110, 0, 0, 0));
        e.Graphics.FillRectangle(dimBrush, ClientRectangle);

        if (HasValidSelection)
        {
            e.Graphics.DrawImage(_backgroundBitmap, _selection, _selection, Drawing.GraphicsUnit.Pixel);

            ScreenshotAnnotationRenderer.Draw(
                e.Graphics,
                _selection,
                _annotations,
                BuildPreviewAnnotation(),
                _mosaicSource,
                Drawing.Point.Empty);

            DrawSelectionChrome(e.Graphics);
            DrawSelectionSizeLabel(e.Graphics);
        }

        DrawHint(e.Graphics);
    }

    protected override bool ProcessCmdKey(ref WinForms.Message msg, WinForms.Keys keyData)
    {
        if ((keyData & WinForms.Keys.Control) == WinForms.Keys.Control &&
            (keyData & WinForms.Keys.KeyCode) == WinForms.Keys.Z)
        {
            UndoLastAnnotation();
            return true;
        }

        return (keyData & WinForms.Keys.KeyCode) switch
        {
            WinForms.Keys.Escape => CancelSelection(),
            WinForms.Keys.Enter => ConfirmSelection(),
            _ => base.ProcessCmdKey(ref msg, keyData)
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _mosaicSource?.Dispose();
            _mosaicSource = null;

            foreach (WinForms.ToolStripItem item in _toolStrip.Items)
                DisposeToolStripImages(item);
        }

        base.Dispose(disposing);
    }

    private WinForms.ToolStrip CreateToolStrip()
    {
        bool highContrast = WinForms.SystemInformation.HighContrast;
        int iconSize = ScaleValue(BaseToolbarIconSize);

        var toolStrip = new WinForms.ToolStrip
        {
            AccessibleName = "截图标注工具栏",
            AccessibleRole = WinForms.AccessibleRole.ToolBar,
            AllowItemReorder = false,
            AutoSize = true,
            BackColor = highContrast ? Drawing.SystemColors.Control : Drawing.Color.FromArgb(32, 32, 32),
            CanOverflow = false,
            Dock = WinForms.DockStyle.None,
            ForeColor = highContrast ? Drawing.SystemColors.ControlText : Drawing.Color.White,
            GripStyle = WinForms.ToolStripGripStyle.Hidden,
            ImageScalingSize = new Drawing.Size(iconSize, iconSize),
            LayoutStyle = WinForms.ToolStripLayoutStyle.HorizontalStackWithOverflow,
            Padding = new WinForms.Padding(ScaleValue(4), ScaleValue(3), ScaleValue(4), ScaleValue(3)),
            ShowItemToolTips = true,
            TabStop = true,
            Visible = false
        };

        toolStrip.Renderer = highContrast
            ? new WinForms.ToolStripSystemRenderer()
            : new WinForms.ToolStripProfessionalRenderer(new OverlayToolStripColorTable())
            {
                RoundedEdges = true
            };

        _selectionToolButton = CreateToolButton(ToolIcon.Selection, "选择/调整选区", "选择、移动或缩放截图区域");
        _selectionToolButton.Click += (_, _) => SetActiveTool(AnnotationTool.Selection);

        _rectangleToolButton = CreateToolButton(ToolIcon.Rectangle, "矩形标注", "按住左键拖动绘制矩形标注");
        _rectangleToolButton.Click += (_, _) => SetActiveTool(AnnotationTool.Rectangle);

        _mosaicBrushToolButton = CreateToolButton(ToolIcon.MosaicBrush, "涂抹马赛克", "按住左键自由涂抹马赛克");
        _mosaicBrushToolButton.Click += (_, _) => SetActiveTool(AnnotationTool.MosaicBrush);

        _mosaicRectangleToolButton = CreateToolButton(ToolIcon.MosaicRectangle, "矩形马赛克", "按住左键拖动绘制矩形马赛克区域");
        _mosaicRectangleToolButton.Click += (_, _) => SetActiveTool(AnnotationTool.MosaicRectangle);

        _colorDropDownButton = CreateColorDropDown();

        _undoButton = CreateToolButton(ToolIcon.Undo, "撤销", "撤销最近一次标注（Ctrl+Z）");
        _undoButton.Enabled = false;
        _undoButton.Click += (_, _) => UndoLastAnnotation();

        var cancelButton = CreateToolButton(ToolIcon.Cancel, "取消", "取消截图（Esc 或右键）");
        cancelButton.Click += (_, _) => CancelSelection();

        var confirmButton = CreateToolButton(ToolIcon.Confirm, "确认", "确认截图（Enter）");
        confirmButton.Click += (_, _) => ConfirmSelection();

        toolStrip.Items.AddRange([
            _selectionToolButton,
            _rectangleToolButton,
            _mosaicBrushToolButton,
            _mosaicRectangleToolButton,
            _colorDropDownButton,
            _undoButton,
            new WinForms.ToolStripSeparator(),
            cancelButton,
            confirmButton
        ]);

        toolStrip.MouseDown += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Right)
                CancelSelection();
        };

        UpdateToolButtonStates();
        return toolStrip;
    }

    private WinForms.ToolStripButton CreateToolButton(
        ToolIcon icon,
        string accessibleName,
        string description)
    {
        int buttonSize = ScaleValue(BaseToolbarButtonSize);
        return new WinForms.ToolStripButton
        {
            AccessibleDescription = description,
            AccessibleName = accessibleName,
            AutoSize = false,
            CheckOnClick = false,
            DisplayStyle = WinForms.ToolStripItemDisplayStyle.Image,
            Image = CreateToolIcon(icon),
            ImageScaling = WinForms.ToolStripItemImageScaling.None,
            Overflow = WinForms.ToolStripItemOverflow.Never,
            Size = new Drawing.Size(buttonSize, buttonSize),
            ToolTipText = description
        };
    }

    private WinForms.ToolStripDropDownButton CreateColorDropDown()
    {
        int buttonSize = ScaleValue(BaseToolbarButtonSize);
        bool highContrast = WinForms.SystemInformation.HighContrast;
        var button = new WinForms.ToolStripDropDownButton
        {
            AccessibleDescription = "选择矩形标注颜色",
            AccessibleName = "矩形标注颜色",
            AutoSize = false,
            DisplayStyle = WinForms.ToolStripItemDisplayStyle.Image,
            Image = CreateColorSwatch(_annotationColor, BaseToolbarIconSize),
            ImageScaling = WinForms.ToolStripItemImageScaling.None,
            Overflow = WinForms.ToolStripItemOverflow.Never,
            Size = new Drawing.Size(buttonSize, buttonSize),
            ToolTipText = "选择矩形标注颜色"
        };
        button.DropDown.AccessibleName = "矩形标注颜色选项";
        button.DropDown.BackColor = highContrast ? Drawing.SystemColors.Control : Drawing.Color.FromArgb(32, 32, 32);
        button.DropDown.ForeColor = highContrast ? Drawing.SystemColors.ControlText : Drawing.Color.White;

        var presets = new (string Name, Drawing.Color Color)[]
        {
            ("红色", Drawing.Color.FromArgb(230, 55, 55)),
            ("黄色", Drawing.Color.FromArgb(230, 190, 20)),
            ("绿色", Drawing.Color.FromArgb(38, 166, 91)),
            ("蓝色", Drawing.Color.FromArgb(0, 120, 212)),
            ("白色", Drawing.Color.White),
            ("黑色", Drawing.Color.Black)
        };

        foreach (var preset in presets)
        {
            var item = new WinForms.ToolStripMenuItem(preset.Name)
            {
                AccessibleName = preset.Name,
                Image = CreateColorSwatch(preset.Color, 16),
                ImageScaling = WinForms.ToolStripItemImageScaling.None
            };
            item.Click += (_, _) => SetAnnotationColor(preset.Color);
            button.DropDownItems.Add(item);
        }

        button.DropDownItems.Add(new WinForms.ToolStripSeparator());

        var moreColorsItem = new WinForms.ToolStripMenuItem("更多颜色…")
        {
            AccessibleName = "更多颜色"
        };
        moreColorsItem.Click += (_, _) => ShowColorDialog();
        button.DropDownItems.Add(moreColorsItem);

        return button;
    }

    private Drawing.Bitmap CreateToolIcon(ToolIcon icon)
    {
        int size = ScaleValue(BaseToolbarIconSize);
        var bitmap = new Drawing.Bitmap(size, size, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Drawing.Graphics.FromImage(bitmap);
        graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;

        Drawing.Color foreground = WinForms.SystemInformation.HighContrast
            ? Drawing.SystemColors.ControlText
            : Drawing.Color.White;
        float unit = size / 20f;
        using var pen = new Drawing.Pen(foreground, Math.Max(1.5f, 1.8f * unit))
        {
            StartCap = Drawing2D.LineCap.Round,
            EndCap = Drawing2D.LineCap.Round,
            LineJoin = Drawing2D.LineJoin.Round
        };
        using var brush = new Drawing.SolidBrush(foreground);

        switch (icon)
        {
            case ToolIcon.Selection:
                using (var path = new Drawing2D.GraphicsPath())
                {
                    path.AddPolygon([
                        new Drawing.PointF(4 * unit, 2 * unit),
                        new Drawing.PointF(15 * unit, 11 * unit),
                        new Drawing.PointF(10.5f * unit, 12 * unit),
                        new Drawing.PointF(13.5f * unit, 17 * unit),
                        new Drawing.PointF(10.8f * unit, 18.5f * unit),
                        new Drawing.PointF(8 * unit, 13.2f * unit),
                        new Drawing.PointF(4 * unit, 16 * unit)
                    ]);
                    graphics.FillPath(brush, path);
                }
                break;

            case ToolIcon.Rectangle:
                graphics.DrawRectangle(pen, 3 * unit, 4 * unit, 14 * unit, 12 * unit);
                break;

            case ToolIcon.MosaicBrush:
                for (int row = 0; row < 3; row++)
                {
                    for (int column = 0; column < 3; column++)
                    {
                        float x = (3 + column * 4) * unit;
                        float y = (3 + row * 4) * unit;
                        graphics.FillRectangle(brush, x, y, 2.5f * unit, 2.5f * unit);
                    }
                }
                graphics.DrawLine(pen, 11 * unit, 16 * unit, 17 * unit, 10 * unit);
                break;

            case ToolIcon.MosaicRectangle:
                graphics.DrawRectangle(pen, 2.5f * unit, 3 * unit, 15 * unit, 14 * unit);
                for (int i = 1; i < 3; i++)
                {
                    graphics.DrawLine(pen, (2.5f + i * 5) * unit, 3 * unit, (2.5f + i * 5) * unit, 17 * unit);
                    graphics.DrawLine(pen, 2.5f * unit, (3 + i * 4.7f) * unit, 17.5f * unit, (3 + i * 4.7f) * unit);
                }
                break;

            case ToolIcon.Undo:
                graphics.DrawArc(pen, 4 * unit, 4 * unit, 13 * unit, 12 * unit, 205, 250);
                graphics.DrawLine(pen, 4.5f * unit, 4.5f * unit, 4.5f * unit, 10 * unit);
                graphics.DrawLine(pen, 4.5f * unit, 4.5f * unit, 10 * unit, 4.5f * unit);
                break;

            case ToolIcon.Cancel:
                graphics.DrawLine(pen, 4 * unit, 4 * unit, 16 * unit, 16 * unit);
                graphics.DrawLine(pen, 16 * unit, 4 * unit, 4 * unit, 16 * unit);
                break;

            case ToolIcon.Confirm:
                graphics.DrawLines(pen, [
                    new Drawing.PointF(3 * unit, 10 * unit),
                    new Drawing.PointF(8 * unit, 15 * unit),
                    new Drawing.PointF(17 * unit, 5 * unit)
                ]);
                break;
        }

        return bitmap;
    }

    private Drawing.Bitmap CreateColorSwatch(Drawing.Color color, int logicalSize)
    {
        int size = ScaleValue(logicalSize);
        var bitmap = new Drawing.Bitmap(size, size, Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var graphics = Drawing.Graphics.FromImage(bitmap);
        graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;

        float inset = Math.Max(1, size * 0.12f);
        using var brush = new Drawing.SolidBrush(ToOpaqueColor(color.ToArgb()));
        using var borderPen = new Drawing.Pen(
            WinForms.SystemInformation.HighContrast ? Drawing.SystemColors.ControlText : Drawing.Color.White,
            Math.Max(1f, size * 0.08f));
        graphics.FillEllipse(brush, inset, inset, size - inset * 2, size - inset * 2);
        graphics.DrawEllipse(borderPen, inset, inset, size - inset * 2, size - inset * 2);
        return bitmap;
    }

    private void OnMouseDownInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (e.Button == WinForms.MouseButtons.Right)
        {
            CancelSelection();
            return;
        }

        if (e.Button != WinForms.MouseButtons.Left)
            return;

        if (!HasValidSelection || _activeTool == AnnotationTool.Selection)
            BeginSelectionInteraction(e.Location);
        else
            BeginAnnotationInteraction(e.Location);
    }

    private void OnMouseMoveInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (_isAnnotationDrawing)
        {
            UpdateAnnotationInteraction(e.Location);
            return;
        }

        if (_dragMode == DragMode.None)
        {
            UpdateCursor(e.Location);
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
        UpdateToolbarPlacement();
        Invalidate();
    }

    private void OnMouseUpInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (_isAnnotationDrawing)
        {
            CompleteAnnotationInteraction(e.Location);
            return;
        }

        _dragMode = DragMode.None;
        Capture = false;
        UpdateToolbarPlacement();
        UpdateCursor(e.Location);
        Invalidate();
    }

    private void OnMouseDoubleClickInternal(object? sender, WinForms.MouseEventArgs e)
    {
        if (_activeTool == AnnotationTool.Selection &&
            HasValidSelection &&
            _selection.Contains(e.Location))
        {
            ConfirmSelection();
        }
    }

    private void BeginSelectionInteraction(Drawing.Point location)
    {
        _dragStartPoint = location;
        _selectionAtDragStart = _selection;

        if (!HasValidSelection)
        {
            _dragMode = DragMode.Creating;
            _selection = new Drawing.Rectangle(location.X, location.Y, 0, 0);
        }
        else
        {
            _dragMode = HitTestDragMode(location);

            if (_dragMode == DragMode.None)
            {
                _dragMode = DragMode.Creating;
                _selection = new Drawing.Rectangle(location.X, location.Y, 0, 0);
            }
        }

        Capture = true;
        UpdateToolbarPlacement();
        Invalidate();
    }

    private void BeginAnnotationInteraction(Drawing.Point location)
    {
        if (!_selection.Contains(location))
            return;

        if (_activeTool is AnnotationTool.MosaicBrush or AnnotationTool.MosaicRectangle)
            EnsureMosaicSource();

        _isAnnotationDrawing = true;
        _annotationStartPoint = ClampPointToSelection(location);
        _annotationCurrentPoint = _annotationStartPoint;
        _annotationDragColorArgb = _annotationColor.ToArgb();
        _currentStrokePoints.Clear();

        if (_activeTool == AnnotationTool.MosaicBrush)
            _currentStrokePoints.Add(_annotationStartPoint);

        Capture = true;
        Invalidate(_selection);
    }

    private void UpdateAnnotationInteraction(Drawing.Point location)
    {
        _annotationCurrentPoint = ClampPointToSelection(location);

        if (_activeTool == AnnotationTool.MosaicBrush &&
            (_currentStrokePoints.Count == 0 ||
             DistanceSquared(_currentStrokePoints[^1], _annotationCurrentPoint) >= 4))
        {
            _currentStrokePoints.Add(_annotationCurrentPoint);
        }

        Invalidate(_selection);
    }

    private void CompleteAnnotationInteraction(Drawing.Point location)
    {
        UpdateAnnotationInteraction(location);

        switch (_activeTool)
        {
            case AnnotationTool.Rectangle:
            {
                var bounds = NormalizeRect(_annotationStartPoint, _annotationCurrentPoint);
                if (bounds.Width > 1 && bounds.Height > 1)
                {
                    _annotations.Add(new RectangleScreenshotAnnotation(
                        bounds,
                        _annotationDragColorArgb,
                        ScaleValue(BaseRectangleStrokeWidth)));
                }
                break;
            }

            case AnnotationTool.MosaicBrush when _currentStrokePoints.Count > 0:
                _annotations.Add(new MosaicStrokeScreenshotAnnotation(
                    _currentStrokePoints.ToArray(),
                    ScaleValue(BaseMosaicBrushDiameter)));
                break;

            case AnnotationTool.MosaicRectangle:
            {
                var bounds = NormalizeRect(_annotationStartPoint, _annotationCurrentPoint);
                if (bounds.Width > 1 && bounds.Height > 1)
                    _annotations.Add(new MosaicRectangleScreenshotAnnotation(bounds));
                break;
            }
        }

        _isAnnotationDrawing = false;
        _currentStrokePoints.Clear();
        Capture = false;
        UpdateUndoButton();
        UpdateCursor(location);
        Invalidate(_selection);
    }

    private ScreenshotAnnotation? BuildPreviewAnnotation()
    {
        if (!_isAnnotationDrawing)
            return null;

        return _activeTool switch
        {
            AnnotationTool.Rectangle => new RectangleScreenshotAnnotation(
                NormalizeRect(_annotationStartPoint, _annotationCurrentPoint),
                _annotationDragColorArgb,
                ScaleValue(BaseRectangleStrokeWidth)),
            AnnotationTool.MosaicBrush when _currentStrokePoints.Count > 0 =>
                new MosaicStrokeScreenshotAnnotation(_currentStrokePoints, ScaleValue(BaseMosaicBrushDiameter)),
            AnnotationTool.MosaicRectangle =>
                new MosaicRectangleScreenshotAnnotation(NormalizeRect(_annotationStartPoint, _annotationCurrentPoint)),
            _ => null
        };
    }

    private void SetActiveTool(AnnotationTool tool)
    {
        if (!HasValidSelection && tool != AnnotationTool.Selection)
            return;

        if (tool is AnnotationTool.MosaicBrush or AnnotationTool.MosaicRectangle)
            EnsureMosaicSource();

        _activeTool = tool;
        UpdateToolButtonStates();
        UpdateCursor(PointToClient(WinForms.Cursor.Position));
        Focus();
        Invalidate();
    }

    private void UpdateToolButtonStates()
    {
        _selectionToolButton.Checked = _activeTool == AnnotationTool.Selection;
        _rectangleToolButton.Checked = _activeTool == AnnotationTool.Rectangle;
        _mosaicBrushToolButton.Checked = _activeTool == AnnotationTool.MosaicBrush;
        _mosaicRectangleToolButton.Checked = _activeTool == AnnotationTool.MosaicRectangle;
    }

    private void UndoLastAnnotation()
    {
        if (_isAnnotationDrawing || _annotations.Count == 0)
            return;

        _annotations.RemoveAt(_annotations.Count - 1);
        UpdateUndoButton();
        Invalidate(_selection);
    }

    private void UpdateUndoButton()
    {
        _undoButton.Enabled = _annotations.Count > 0 && !_isAnnotationDrawing;
    }

    private bool ConfirmSelection()
    {
        if (!HasValidSelection || _isAnnotationDrawing)
            return true;

        DialogResult = WinForms.DialogResult.OK;
        Close();
        return true;
    }

    private bool CancelSelection()
    {
        DialogResult = WinForms.DialogResult.Cancel;
        Close();
        return true;
    }

    private void ShowColorDialog()
    {
        using var dialog = new WinForms.ColorDialog
        {
            AllowFullOpen = true,
            AnyColor = true,
            Color = _annotationColor,
            FullOpen = true,
            SolidColorOnly = true
        };

        if (dialog.ShowDialog(this) == WinForms.DialogResult.OK)
            SetAnnotationColor(dialog.Color);
    }

    private void SetAnnotationColor(Drawing.Color color)
    {
        _annotationColor = ToOpaqueColor(color.ToArgb());
        var previousImage = _colorDropDownButton.Image;
        _colorDropDownButton.Image = CreateColorSwatch(_annotationColor, BaseToolbarIconSize);
        previousImage?.Dispose();
        _colorDropDownButton.ToolTipText = $"矩形标注颜色：{GetColorDisplayText(_annotationColor)}";
        Focus();
    }

    private void EnsureMosaicSource()
    {
        _mosaicSource ??= new MosaicSourceCache(
            _backgroundBitmap,
            ScaleValue(BaseMosaicBlockSize));
    }

    private void DrawSelectionChrome(Drawing.Graphics graphics)
    {
        Drawing.Color selectionColor = WinForms.SystemInformation.HighContrast
            ? Drawing.SystemColors.Highlight
            : Drawing.Color.DeepSkyBlue;

        using var borderPen = new Drawing.Pen(selectionColor, ScaleValue(2));
        graphics.DrawRectangle(borderPen, _selection);

        using var gripBrush = new Drawing.SolidBrush(
            WinForms.SystemInformation.HighContrast ? Drawing.SystemColors.Window : Drawing.Color.White);
        using var gripPen = new Drawing.Pen(selectionColor, ScaleValue(1));

        foreach (var gripRect in GetGripRects(_selection))
        {
            graphics.FillRectangle(gripBrush, gripRect);
            graphics.DrawRectangle(gripPen, gripRect);
        }
    }

    private void DrawSelectionSizeLabel(Drawing.Graphics graphics)
    {
        string info = $"{_selection.Width} x {_selection.Height}";
        using var font = new Drawing.Font("Segoe UI", 10, Drawing.FontStyle.Bold);
        var size = graphics.MeasureString(info, font);
        var labelRect = new Drawing.Rectangle(
            _selection.Left,
            Math.Max(0, _selection.Top - (int)size.Height - ScaleValue(8)),
            (int)size.Width + ScaleValue(12),
            (int)size.Height + ScaleValue(4));

        Drawing.Color background = WinForms.SystemInformation.HighContrast
            ? Drawing.SystemColors.Window
            : Drawing.Color.FromArgb(220, 0, 0, 0);
        Drawing.Color foreground = WinForms.SystemInformation.HighContrast
            ? Drawing.SystemColors.WindowText
            : Drawing.Color.White;

        using var labelBrush = new Drawing.SolidBrush(background);
        using var textBrush = new Drawing.SolidBrush(foreground);
        graphics.FillRectangle(labelBrush, labelRect);
        graphics.DrawString(info, font, textBrush, labelRect.Left + ScaleValue(6), labelRect.Top + ScaleValue(2));
    }

    private static void DrawHint(Drawing.Graphics graphics)
    {
        using var hintFont = new Drawing.Font("Segoe UI", 10);
        Drawing.Color foreground = WinForms.SystemInformation.HighContrast
            ? Drawing.SystemColors.HighlightText
            : Drawing.Color.White;
        using var hintBrush = new Drawing.SolidBrush(foreground);
        const string hint = "拖动框选；使用工具条调整、标注或添加马赛克；Enter 确认；Esc 或右键取消";
        graphics.DrawString(hint, hintFont, hintBrush, 16, 16);
    }

    private void UpdateToolbarPlacement()
    {
        if (!HasValidSelection || _dragMode == DragMode.Creating)
        {
            _toolStrip.Visible = false;
            return;
        }

        _toolStrip.PerformLayout();
        Drawing.Size toolbarSize = _toolStrip.PreferredSize;
        if (toolbarSize.Width <= 0 || toolbarSize.Height <= 0)
            toolbarSize = _toolStrip.Size;

        int anchorX = Math.Clamp(_selection.Right - 1, 0, Math.Max(0, ClientSize.Width - 1));
        int anchorY = Math.Clamp(_selection.Bottom - 1, 0, Math.Max(0, ClientSize.Height - 1));
        var screenPoint = new Drawing.Point(anchorX + _virtualBounds.X, anchorY + _virtualBounds.Y);
        var screenBounds = WinForms.Screen.FromPoint(screenPoint).Bounds;
        var localScreenBounds = new Drawing.Rectangle(
            screenBounds.X - _virtualBounds.X,
            screenBounds.Y - _virtualBounds.Y,
            screenBounds.Width,
            screenBounds.Height);
        localScreenBounds.Intersect(ClientRectangle);

        if (localScreenBounds.Width <= 0 || localScreenBounds.Height <= 0)
            localScreenBounds = ClientRectangle;

        int gap = ScaleValue(BaseToolbarGap);
        int minX = localScreenBounds.Left;
        int maxX = Math.Max(minX, localScreenBounds.Right - toolbarSize.Width);
        int x = Math.Clamp(_selection.Right - toolbarSize.Width, minX, maxX);

        int belowY = _selection.Bottom + gap;
        int aboveY = _selection.Top - gap - toolbarSize.Height;
        int y;

        if (belowY + toolbarSize.Height <= localScreenBounds.Bottom)
        {
            y = belowY;
        }
        else if (aboveY >= localScreenBounds.Top)
        {
            y = aboveY;
        }
        else
        {
            int insideY = _selection.Bottom - gap - toolbarSize.Height;
            int maxY = Math.Max(localScreenBounds.Top, localScreenBounds.Bottom - toolbarSize.Height);
            y = Math.Clamp(insideY, localScreenBounds.Top, maxY);
        }

        _toolStrip.Location = new Drawing.Point(x, y);
        _toolStrip.Visible = true;
        _toolStrip.BringToFront();
    }

    private DragMode HitTestDragMode(Drawing.Point point)
    {
        if (!HasValidSelection)
            return DragMode.None;

        var grips = GetGripRects(_selection).ToArray();

        if (grips[0].Contains(point)) return DragMode.ResizeTopLeft;
        if (grips[1].Contains(point)) return DragMode.ResizeTop;
        if (grips[2].Contains(point)) return DragMode.ResizeTopRight;
        if (grips[3].Contains(point)) return DragMode.ResizeLeft;
        if (grips[4].Contains(point)) return DragMode.ResizeRight;
        if (grips[5].Contains(point)) return DragMode.ResizeBottomLeft;
        if (grips[6].Contains(point)) return DragMode.ResizeBottom;
        if (grips[7].Contains(point)) return DragMode.ResizeBottomRight;

        int grip = ScaleValue(BaseGripSize);
        var leftRect = new Drawing.Rectangle(
            _selection.Left - grip,
            _selection.Top + grip,
            grip * 2,
            Math.Max(0, _selection.Height - grip * 2));
        var rightRect = new Drawing.Rectangle(
            _selection.Right - grip,
            _selection.Top + grip,
            grip * 2,
            Math.Max(0, _selection.Height - grip * 2));
        var topRect = new Drawing.Rectangle(
            _selection.Left + grip,
            _selection.Top - grip,
            Math.Max(0, _selection.Width - grip * 2),
            grip * 2);
        var bottomRect = new Drawing.Rectangle(
            _selection.Left + grip,
            _selection.Bottom - grip,
            Math.Max(0, _selection.Width - grip * 2),
            grip * 2);

        if (leftRect.Contains(point)) return DragMode.ResizeLeft;
        if (rightRect.Contains(point)) return DragMode.ResizeRight;
        if (topRect.Contains(point)) return DragMode.ResizeTop;
        if (bottomRect.Contains(point)) return DragMode.ResizeBottom;

        return _selection.Contains(point) ? DragMode.Move : DragMode.None;
    }

    private IEnumerable<Drawing.Rectangle> GetGripRects(Drawing.Rectangle rectangle)
    {
        int grip = ScaleValue(BaseGripSize);
        yield return new Drawing.Rectangle(rectangle.Left - grip, rectangle.Top - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Left + rectangle.Width / 2 - grip, rectangle.Top - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Right - grip, rectangle.Top - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Left - grip, rectangle.Top + rectangle.Height / 2 - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Right - grip, rectangle.Top + rectangle.Height / 2 - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Left - grip, rectangle.Bottom - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Left + rectangle.Width / 2 - grip, rectangle.Bottom - grip, grip * 2, grip * 2);
        yield return new Drawing.Rectangle(rectangle.Right - grip, rectangle.Bottom - grip, grip * 2, grip * 2);
    }

    private void UpdateCursor(Drawing.Point location)
    {
        Cursor = _activeTool switch
        {
            AnnotationTool.Selection => CursorForDragMode(HitTestDragMode(location)),
            AnnotationTool.Rectangle or AnnotationTool.MosaicRectangle => WinForms.Cursors.Cross,
            AnnotationTool.MosaicBrush => WinForms.Cursors.Cross,
            _ => WinForms.Cursors.Default
        };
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

    private Drawing.Rectangle ClampToClient(Drawing.Rectangle rectangle)
    {
        if (rectangle.Width <= 0 || rectangle.Height <= 0)
            return rectangle;

        int width = Math.Min(rectangle.Width, ClientSize.Width);
        int height = Math.Min(rectangle.Height, ClientSize.Height);
        int x = Math.Clamp(rectangle.X, 0, Math.Max(0, ClientSize.Width - width));
        int y = Math.Clamp(rectangle.Y, 0, Math.Max(0, ClientSize.Height - height));

        return new Drawing.Rectangle(x, y, width, height);
    }

    private Drawing.Point ClampPointToSelection(Drawing.Point point)
    {
        return new Drawing.Point(
            Math.Clamp(point.X, _selection.Left, _selection.Right),
            Math.Clamp(point.Y, _selection.Top, _selection.Bottom));
    }

    private int ScaleValue(int logicalPixels)
    {
        float scale = Math.Max(1f, DeviceDpi / 96f);
        return Math.Max(1, (int)Math.Round(logicalPixels * scale));
    }

    private bool HasValidSelection => _selection.Width > 1 && _selection.Height > 1;

    private static bool IsMosaicAnnotation(ScreenshotAnnotation annotation)
    {
        return annotation is MosaicStrokeScreenshotAnnotation or MosaicRectangleScreenshotAnnotation;
    }

    private static Drawing.Rectangle NormalizeRect(Drawing.Point first, Drawing.Point second)
    {
        int x = Math.Min(first.X, second.X);
        int y = Math.Min(first.Y, second.Y);
        int width = Math.Abs(first.X - second.X);
        int height = Math.Abs(first.Y - second.Y);

        return new Drawing.Rectangle(x, y, width, height);
    }

    private static long DistanceSquared(Drawing.Point first, Drawing.Point second)
    {
        long dx = first.X - second.X;
        long dy = first.Y - second.Y;
        return dx * dx + dy * dy;
    }

    private static Drawing.Color ToOpaqueColor(int argb)
    {
        var color = Drawing.Color.FromArgb(argb);
        return Drawing.Color.FromArgb(255, color.R, color.G, color.B);
    }

    private static string GetColorDisplayText(Drawing.Color color)
    {
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }

    private static void DisposeToolStripImages(WinForms.ToolStripItem item)
    {
        var image = item.Image;
        item.Image = null;
        image?.Dispose();

        if (item is not WinForms.ToolStripDropDownItem dropDownItem)
            return;

        foreach (WinForms.ToolStripItem child in dropDownItem.DropDownItems)
            DisposeToolStripImages(child);
    }

    private sealed class OverlayToolStripColorTable : WinForms.ProfessionalColorTable
    {
        private static readonly Drawing.Color Surface = Drawing.Color.FromArgb(32, 32, 32);
        private static readonly Drawing.Color Hover = Drawing.Color.FromArgb(58, 58, 58);
        private static readonly Drawing.Color Active = Drawing.Color.FromArgb(0, 120, 212);
        private static readonly Drawing.Color Border = Drawing.Color.FromArgb(82, 82, 82);

        public override Drawing.Color ToolStripGradientBegin => Surface;
        public override Drawing.Color ToolStripGradientMiddle => Surface;
        public override Drawing.Color ToolStripGradientEnd => Surface;
        public override Drawing.Color ToolStripBorder => Border;
        public override Drawing.Color ToolStripDropDownBackground => Surface;
        public override Drawing.Color ImageMarginGradientBegin => Surface;
        public override Drawing.Color ImageMarginGradientMiddle => Surface;
        public override Drawing.Color ImageMarginGradientEnd => Surface;
        public override Drawing.Color ButtonSelectedGradientBegin => Hover;
        public override Drawing.Color ButtonSelectedGradientMiddle => Hover;
        public override Drawing.Color ButtonSelectedGradientEnd => Hover;
        public override Drawing.Color ButtonSelectedBorder => Border;
        public override Drawing.Color ButtonPressedGradientBegin => Active;
        public override Drawing.Color ButtonPressedGradientMiddle => Active;
        public override Drawing.Color ButtonPressedGradientEnd => Active;
        public override Drawing.Color ButtonPressedBorder => Active;
        public override Drawing.Color ButtonCheckedGradientBegin => Active;
        public override Drawing.Color ButtonCheckedGradientMiddle => Active;
        public override Drawing.Color ButtonCheckedGradientEnd => Active;
        public override Drawing.Color ButtonCheckedHighlight => Active;
        public override Drawing.Color ButtonCheckedHighlightBorder => Active;
        public override Drawing.Color MenuItemSelected => Hover;
        public override Drawing.Color MenuItemBorder => Border;
        public override Drawing.Color MenuBorder => Border;
        public override Drawing.Color SeparatorDark => Border;
        public override Drawing.Color SeparatorLight => Drawing.Color.FromArgb(110, 110, 110);
    }
}
