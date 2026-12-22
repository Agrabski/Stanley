using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Stanley.ProjectModel.Objects;
using Stanley.Rendering;

namespace Stanley.Editors;

/// <summary>A background kept in My Assets, filling this as it fills a panel: its tile in the Background picker and on File › My Assets.</summary>
public sealed class BackgroundSwatch : Control
{
    public static readonly StyledProperty<BackgroundAsset?> AssetProperty =
        AvaloniaProperty.Register<BackgroundSwatch, BackgroundAsset?>(nameof(Asset));

    static BackgroundSwatch() => AffectsRender<BackgroundSwatch>(AssetProperty);

    public BackgroundAsset? Asset
    {
        get => GetValue(AssetProperty);
        set => SetValue(AssetProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Asset is { } asset && Bounds is { Width: >= 1, Height: >= 1 } && ArtReading.Ready(this, asset.ArtFiles.Values))
            context.Custom(new DrawOperation(new Rect(Bounds.Size), asset));
    }

    private sealed class DrawOperation(Rect bounds, BackgroundAsset asset) : ICustomDrawOperation
    {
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
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            PageRenderer.DrawBackground(canvas, asset.Background, new(0, 0, bounds.Width, bounds.Height), asset.ArtFiles);
            canvas.Restore();
        }
    }
}
