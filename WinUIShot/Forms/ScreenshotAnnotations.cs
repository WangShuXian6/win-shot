using Drawing = System.Drawing;
using Drawing2D = System.Drawing.Drawing2D;
using DrawingImaging = System.Drawing.Imaging;

namespace WinUIShot.Forms;

internal enum AnnotationTool
{
    Selection,
    Rectangle,
    MosaicBrush,
    MosaicRectangle
}

internal abstract record ScreenshotAnnotation;

internal sealed record RectangleScreenshotAnnotation(
    Drawing.Rectangle Bounds,
    int ColorArgb,
    float StrokeWidth) : ScreenshotAnnotation;

internal sealed record MosaicRectangleScreenshotAnnotation(
    Drawing.Rectangle Bounds) : ScreenshotAnnotation;

internal sealed record MosaicStrokeScreenshotAnnotation(
    IReadOnlyList<Drawing.Point> Points,
    float Diameter) : ScreenshotAnnotation;

internal sealed class MosaicSourceCache : IDisposable
{
    private readonly Drawing.Bitmap _smallBitmap;
    private readonly int _blockSize;

    public MosaicSourceCache(Drawing.Bitmap source, int blockSize)
    {
        _blockSize = Math.Max(1, blockSize);

        int width = Math.Max(1, (source.Width + _blockSize - 1) / _blockSize);
        int height = Math.Max(1, (source.Height + _blockSize - 1) / _blockSize);
        _smallBitmap = new Drawing.Bitmap(width, height, DrawingImaging.PixelFormat.Format24bppRgb);

        using var graphics = Drawing.Graphics.FromImage(_smallBitmap);
        graphics.CompositingMode = Drawing2D.CompositingMode.SourceCopy;
        graphics.CompositingQuality = Drawing2D.CompositingQuality.HighSpeed;
        graphics.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBilinear;
        graphics.PixelOffsetMode = Drawing2D.PixelOffsetMode.HighQuality;
        graphics.DrawImage(
            source,
            new Drawing.Rectangle(0, 0, width, height),
            new Drawing.Rectangle(0, 0, source.Width, source.Height),
            Drawing.GraphicsUnit.Pixel);
    }

    public void Draw(Drawing.Graphics graphics)
    {
        var state = graphics.Save();

        try
        {
            graphics.CompositingMode = Drawing2D.CompositingMode.SourceCopy;
            graphics.CompositingQuality = Drawing2D.CompositingQuality.HighSpeed;
            graphics.InterpolationMode = Drawing2D.InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = Drawing2D.PixelOffsetMode.Half;
            graphics.DrawImage(
                _smallBitmap,
                new Drawing.Rectangle(
                    0,
                    0,
                    _smallBitmap.Width * _blockSize,
                    _smallBitmap.Height * _blockSize),
                new Drawing.Rectangle(0, 0, _smallBitmap.Width, _smallBitmap.Height),
                Drawing.GraphicsUnit.Pixel);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    public void Dispose()
    {
        _smallBitmap.Dispose();
    }
}

internal static class ScreenshotAnnotationRenderer
{
    public static void Draw(
        Drawing.Graphics graphics,
        Drawing.Rectangle selection,
        IReadOnlyList<ScreenshotAnnotation> annotations,
        ScreenshotAnnotation? preview,
        MosaicSourceCache? mosaicSource,
        Drawing.Point coordinateOffset)
    {
        if (selection.Width <= 0 || selection.Height <= 0)
            return;

        var state = graphics.Save();

        try
        {
            graphics.TranslateTransform(coordinateOffset.X, coordinateOffset.Y);
            graphics.SetClip(selection, Drawing2D.CombineMode.Intersect);
            graphics.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias;

            foreach (var annotation in annotations)
                DrawAnnotation(graphics, annotation, mosaicSource);

            if (preview is not null)
                DrawAnnotation(graphics, preview, mosaicSource);
        }
        finally
        {
            graphics.Restore(state);
        }
    }

    public static Drawing.Bitmap CreateSelectedBitmap(
        Drawing.Bitmap source,
        Drawing.Rectangle selection,
        IReadOnlyList<ScreenshotAnnotation> annotations,
        MosaicSourceCache? mosaicSource)
    {
        if (selection.Width <= 1 || selection.Height <= 1)
            throw new InvalidOperationException("截图区域无效。");

        var output = new Drawing.Bitmap(
            selection.Width,
            selection.Height,
            DrawingImaging.PixelFormat.Format24bppRgb);

        using var graphics = Drawing.Graphics.FromImage(output);
        graphics.DrawImage(
            source,
            new Drawing.Rectangle(0, 0, output.Width, output.Height),
            selection,
            Drawing.GraphicsUnit.Pixel);

        Draw(
            graphics,
            selection,
            annotations,
            preview: null,
            mosaicSource,
            new Drawing.Point(-selection.X, -selection.Y));

        return output;
    }

    private static void DrawAnnotation(
        Drawing.Graphics graphics,
        ScreenshotAnnotation annotation,
        MosaicSourceCache? mosaicSource)
    {
        switch (annotation)
        {
            case RectangleScreenshotAnnotation rectangle:
                DrawRectangle(graphics, rectangle);
                break;

            case MosaicRectangleScreenshotAnnotation mosaicRectangle when mosaicSource is not null:
                using (var region = new Drawing.Region(mosaicRectangle.Bounds))
                    DrawMosaic(graphics, mosaicSource, region);
                break;

            case MosaicStrokeScreenshotAnnotation mosaicStroke when mosaicSource is not null:
                using (var region = CreateStrokeRegion(mosaicStroke))
                    DrawMosaic(graphics, mosaicSource, region);
                break;
        }
    }

    private static void DrawRectangle(
        Drawing.Graphics graphics,
        RectangleScreenshotAnnotation rectangle)
    {
        if (rectangle.Bounds.Width <= 0 || rectangle.Bounds.Height <= 0)
            return;

        using var pen = new Drawing.Pen(
            Drawing.Color.FromArgb(rectangle.ColorArgb),
            rectangle.StrokeWidth)
        {
            LineJoin = Drawing2D.LineJoin.Round
        };

        graphics.DrawRectangle(pen, rectangle.Bounds);
    }

    private static Drawing.Region CreateStrokeRegion(MosaicStrokeScreenshotAnnotation stroke)
    {
        using var path = new Drawing2D.GraphicsPath();

        if (stroke.Points.Count == 0)
            return new Drawing.Region(path);

        if (stroke.Points.Count == 1)
        {
            float radius = stroke.Diameter / 2f;
            var point = stroke.Points[0];
            path.AddEllipse(point.X - radius, point.Y - radius, stroke.Diameter, stroke.Diameter);
            return new Drawing.Region(path);
        }

        var points = stroke.Points
            .Select(point => new Drawing.PointF(point.X, point.Y))
            .ToArray();

        path.AddLines(points);

        using (var pen = new Drawing.Pen(Drawing.Color.Black, stroke.Diameter)
        {
            StartCap = Drawing2D.LineCap.Round,
            EndCap = Drawing2D.LineCap.Round,
            LineJoin = Drawing2D.LineJoin.Round
        })
        {
            path.Widen(pen);
        }

        return new Drawing.Region(path);
    }

    private static void DrawMosaic(
        Drawing.Graphics graphics,
        MosaicSourceCache mosaicSource,
        Drawing.Region region)
    {
        var state = graphics.Save();

        try
        {
            graphics.SetClip(region, Drawing2D.CombineMode.Intersect);
            mosaicSource.Draw(graphics);
        }
        finally
        {
            graphics.Restore(state);
        }
    }
}
