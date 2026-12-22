using System.Runtime.CompilerServices;
using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;

namespace Stanley.Rendering;

/// <summary>
/// Draws imported pictures - a panel's background picture, picture elements - in page
/// space. A PNG, JPEG, WebP, GIF or BMP is decoded once per file value and kept for as long
/// as the value lives (art files are immutable); an SVG is read through
/// <see cref="StickerSvg"/> and replayed as vectors, so it stays sharp at any zoom and in
/// the PDF. One that takes long to draw - a traced photo of thousands of shapes - is drawn once
/// and shown on screen as the picture of that, so its page still scrolls and drags; exports
/// (<see cref="InFull"/>) draw it as vectors all the same (docs/sticker-system.md §6.5).
/// </summary>
public static class PictureRenderer
{
    private sealed class Decoded(SKImage? image, SKPicture? unitPicture, SKSize size)
    {
        public SKImage? Image { get; } = image;

        /// <summary>An SVG's drawing, its view box scaled to the unit square. With an <see cref="Image"/> too, that stands in for it on screen.</summary>
        public SKPicture? UnitPicture { get; } = unitPicture;

        public SKSize Size { get; } = size;
    }

    /// <summary>What an SVG may take to draw, in nanoseconds (<see cref="DrawingCost"/>), and still be drawn afresh every time.</summary>
    internal const double QuickDrawing = 100_000_000;

    /// <summary>What drawing the stand-in may take at its full size; smaller, if it would be more.</summary>
    private const double StandInDrawing = 3_000_000_000;

    private static readonly ConditionalWeakTable<ArtFile, Decoded> Cache = new();

    [ThreadStatic]
    private static bool _inFull;

    /// <summary>Runs <paramref name="draw"/> with every SVG drawn as vectors, however long that takes: for what's exported.</summary>
    public static void InFull(Action draw)
    {
        var before = _inFull;
        _inFull = true;
        try
        {
            draw();
        }
        finally
        {
            _inFull = before;
        }
    }

    /// <summary>
    /// Whether <paramref name="file"/> is shown on screen as a picture of itself, being slow to draw.
    /// </summary>
    internal static bool HasStandIn(ArtFile file) => Decode(file) is { Image: not null, UnitPicture: not null };

    private static readonly Decoded Unreadable = new(null, null, SKSize.Empty);

    private static readonly ConditionalWeakTable<ArtFile, Task> PicturesStarted = new();
    private static readonly ConditionalWeakTable<ArtFile, Task> StickersStarted = new();

    /// <summary>
    /// Reads files on other threads, so that using or drawing them after this is done takes no time: an SVG
    /// can take seconds (docs/sticker-system.md §6.5). What's found is kept with the <see cref="ArtFile"/>
    /// itself, so it must be the same object that's used then. A file that can't be read is no
    /// error here: whoever uses it finds that out as ever, only sooner.
    /// </summary>
    /// <param name="pictures">Files drawn as pictures.</param>
    /// <param name="stickers">Files drawn on characters: sticker art and pattern tiles.</param>
    public static Task ReadAhead(IEnumerable<ArtFile> pictures, IEnumerable<ArtFile>? stickers = null)
    {
        var reading = pictures.Where(f => !Cache.TryGetValue(f, out _)).Select(f => PicturesStarted.GetValue(f, static f => Started(() => Decode(f))))
            .Concat((stickers ?? []).Where(f => !StickerSvg.IsRead(f)).Select(f => StickersStarted.GetValue(f, static f => Started(() => StickerSvg.Parse(f)))))
            .Where(t => !t.IsCompleted).Distinct().ToList();
        return reading.Count == 0 ? Task.CompletedTask : Task.WhenAll(reading);

        static Task Started(Action read) => Task.Run(() =>
        {
            try
            {
                read();
            }
            catch (Exception)
            {
                // It happens again, where it can be told, when the file is used.
            }
        });
    }

    /// <summary>The picture's own size (pixels, or an SVG's view box units) - its shape, for placing it without squashing it; null if it can't be read.</summary>
    public static (double Width, double Height)? Size(ArtFile file) =>
        Decode(file) is { Size: { Width: > 0, Height: > 0 } size } ? (size.Width, size.Height) : null;

    public static bool CanRead(ArtFile file) => Size(file) is not null;

    /// <summary>
    /// Draws <paramref name="file"/> into <paramref name="dest"/>: stretched to fill it, or,
    /// with <paramref name="cover"/>, scaled to cover it without squashing, centred, and
    /// cropped to it. A missing or unreadable picture draws as a grey placeholder, so a
    /// panel never silently loses what should be there.
    /// </summary>
    public static void Draw(SKCanvas canvas, ArtFile? file, Rect2D dest, bool cover)
    {
        var rect = new SKRect((float)dest.Left, (float)dest.Top, (float)dest.Right, (float)dest.Bottom);
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        if (file is null || Decode(file) is not { Size: { Width: > 0, Height: > 0 } size } decoded)
        {
            DrawMissing(canvas, rect);
            return;
        }

        var target = rect;
        if (cover)
        {
            var scale = Math.Max(rect.Width / size.Width, rect.Height / size.Height);
            target = SKRect.Create(rect.MidX - size.Width * scale / 2, rect.MidY - size.Height * scale / 2, size.Width * scale, size.Height * scale);
        }

        canvas.Save();
        canvas.ClipRect(rect, antialias: true);
        if (decoded.Image is { } image && !(_inFull && decoded.UnitPicture is not null))
        {
            using var paint = new SKPaint { IsAntialias = true };
            // Between two sizes of it is a little smoother for a photo, but takes Skia a tenth of a second for one the size of a stand-in.
            var mipmaps = decoded.UnitPicture is null ? SKMipmapMode.Linear : SKMipmapMode.Nearest;
            canvas.DrawImage(image, target, new SKSamplingOptions(SKFilterMode.Linear, mipmaps), paint);
        }
        else if (decoded.UnitPicture is { } picture)
        {
            canvas.Translate(target.Left, target.Top);
            canvas.Scale(target.Width, target.Height);
            canvas.DrawPicture(picture);
        }
        canvas.Restore();
    }

    /// <summary>A light grey box with a cross - "a picture belongs here, but its file is missing".</summary>
    private static void DrawMissing(SKCanvas canvas, SKRect rect)
    {
        using var fill = new SKPaint { Color = new SKColor(0xE5, 0xE7, 0xE9), IsAntialias = true };
        using var line = new SKPaint { Color = new SKColor(0x95, 0xA5, 0xA6), Style = SKPaintStyle.Stroke, StrokeWidth = Math.Min(rect.Width, rect.Height) / 80, IsAntialias = true };
        canvas.DrawRect(rect, fill);
        canvas.DrawRect(rect, line);
        canvas.DrawLine(rect.Left, rect.Top, rect.Right, rect.Bottom, line);
        canvas.DrawLine(rect.Right, rect.Top, rect.Left, rect.Bottom, line);
    }

    /// <summary>The picture shown in place of <paramref name="drawing"/>, or null if that's quick enough to draw itself.</summary>
    private static SKImage? StandIn(ParsedArt art, SKPicture drawing)
    {
        if (art.DrawingWork <= QuickDrawing)
            return null;
        var pixels = DrawingCost.Of(art, 2048) <= StandInDrawing ? 2048 : 1024;
        var (width, height) = (art.ViewBox.Width, art.ViewBox.Height);
        var scale = pixels / Math.Max(width, height);
        var size = new SKImageInfo(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
        using var surface = SKSurface.Create(size);
        if (surface is null)
            return null;
        surface.Canvas.Scale(size.Width, size.Height);
        surface.Canvas.DrawPicture(drawing);
        return surface.Snapshot();
    }

    private static Decoded? Decode(ArtFile file)
    {
        var decoded = Cache.GetValue(file, static f =>
        {
            if (f.IsSvg)
            {
                return StickerSvg.Parse(f) is { } art && ArtPictures.Tile(f) is { } unit
                    ? new Decoded(StandIn(art, unit), unit, art.ViewBox.Size)
                    : Unreadable;
            }
            if (f.Bytes is not { Length: > 0 } bytes)
                return Unreadable;
            var encoded = SKImage.FromEncodedData(bytes);
            if (encoded is null)
                return Unreadable;
            // Decode now, once, rather than on every frame the page is drawn.
            var raster = encoded.ToRasterImage(ensurePixelData: true) ?? encoded;
            if (!ReferenceEquals(raster, encoded))
                encoded.Dispose();
            return new Decoded(raster, null, new SKSize(raster.Width, raster.Height));
        });
        return ReferenceEquals(decoded, Unreadable) ? null : decoded;
    }
}
