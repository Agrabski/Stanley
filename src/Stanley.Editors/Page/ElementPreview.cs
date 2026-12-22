using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors;

/// <summary>One element of a panel drawn to fit, centred, as the page would draw it: the tiles of <see cref="ElementGallery"/>. With no element, a "none" stroke.</summary>
public sealed class ElementPreview : Control
{
    public static readonly StyledProperty<PanelElement?> ElementProperty = AvaloniaProperty.Register<ElementPreview, PanelElement?>(nameof(Element));

    /// <summary>The box (page millimetres) to fit in place of the element's own, so previews side by side share a scale.</summary>
    public static readonly StyledProperty<Rect2D?> WithinProperty = AvaloniaProperty.Register<ElementPreview, Rect2D?>(nameof(Within));

    static ElementPreview() => AffectsRender<ElementPreview>(ElementProperty, WithinProperty);

    public PanelElement? Element { get => GetValue(ElementProperty); set => SetValue(ElementProperty, value); }

    public Rect2D? Within { get => GetValue(WithinProperty); set => SetValue(WithinProperty, value); }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width >= 2 && Bounds.Height >= 2)
            context.Custom(new DrawOperation(new Rect(Bounds.Size), Element, Within));
    }

    private sealed class DrawOperation(Rect bounds, PanelElement? element, Rect2D? within) : ICustomDrawOperation
    {
        private const double Inset = 3;

        public Rect Bounds => bounds;

        public void Dispose() { }

        public bool Equals(ICustomDrawOperation? other) => false;

        public bool HitTest(Point p) => bounds.Contains(p);

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
                return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            using var restore = new SKAutoCanvasRestore(canvas);
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            if (element is null)
            {
                using var none = new SKPaint { Color = new SKColor(0xc0, 0x39, 0x2b), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
                var (x, y, r) = ((float)bounds.Width / 2, (float)bounds.Height / 2, (float)Math.Min(bounds.Width, bounds.Height) / 4);
                canvas.DrawLine(x - r, y + r, x + r, y - r, none);
                return;
            }
            var box = within ?? PanelElements.VisualBounds(element);
            var scale = Math.Min((bounds.Width - 2 * Inset) / Math.Max(box.Width, 0.1), (bounds.Height - 2 * Inset) / Math.Max(box.Height, 0.1));
            canvas.Translate((float)(bounds.Width / 2 - box.MidX * scale), (float)(bounds.Height / 2 - box.MidY * scale));
            canvas.Scale((float)scale);
            ElementRenderer.Draw(canvas, element);
        }
    }
}
