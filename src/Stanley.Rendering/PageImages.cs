using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Storage;
using static Stanley.Localization.Loc;

namespace Stanley.Rendering;

/// <summary>The kinds of picture file a page can be exported as.</summary>
public enum PageImageFormat
{
    /// <summary>Lossless; the default.</summary>
    Png,

    /// <summary>Smaller, a little lossy; no side over 65,535 px.</summary>
    Jpeg,

    /// <summary>Smallest, a little lossy; no side over 16,383 px.</summary>
    WebP
}

/// <summary>One page as an export draws it: its box on the page, its panels from the back to the front, and the number it prints.</summary>
public sealed record PageImage(Rect2D Bounds, IReadOnlyList<Panel> PanelsInOrder, PageFolio? Folio = null);

/// <summary>What every page of a comic draws with: its characters, the issue's looks, its pictures and its fields (see <see cref="PageRenderer.Draw"/>).</summary>
public sealed record PageArt(
    IReadOnlyDictionary<CharacterId, CharacterDefinition>? Characters = null,
    IReadOnlyDictionary<CharacterId, CharacterRevisionId>? IssueLooks = null,
    IReadOnlyDictionary<string, ArtFile>? Pictures = null,
    TextFields? Fields = null)
{
    public static PageArt None { get; } = new();
}

/// <summary>
/// A picture that can't be made because it would be too big: for one picture file, for its
/// format, or for the computer's memory. The message says how big, and what to do about it.
/// </summary>
public sealed class PageImageTooLargeException(string message) : IOException(message);

/// <summary>
/// Pages as picture files (docs/export.md): one page at any scale as a PNG, JPEG or WebP, and
/// several pages under each other as one long strip, the way a webcomic is posted. Sizes are
/// checked before anything is allocated (<see cref="Check"/>), so asking for too much fails
/// with a message rather than taking the program down.
/// </summary>
public static class PageImages
{
    /// <summary>The most pixels one exported picture may hold: about 600 MB while it's drawn. A4 at 600 dpi is 35 million.</summary>
    public const long MaxPixels = 150_000_000;

    /// <summary>The longest side of an exported picture: what a JPEG can hold, and about what picture viewers open.</summary>
    public const int MaxSidePx = 65_535;

    /// <summary>WebP's own limit on a side.</summary>
    public const int MaxWebPSidePx = 16_383;

    /// <summary>The quality JPEG and WebP are written at: no visible loss on flat comic art, a fraction of a PNG's size.</summary>
    public const int LossyQuality = 92;

    /// <summary>The file extension (no dot) of <paramref name="format"/>.</summary>
    public static string Extension(PageImageFormat format) => format switch
    {
        PageImageFormat.Jpeg => "jpg",
        PageImageFormat.WebP => "webp",
        _ => "png"
    };

    /// <summary>The format a file name's extension asks for (<c>.png</c>, <c>.jpg</c>/<c>.jpeg</c>, <c>.webp</c>), or null if it's none of them.</summary>
    public static PageImageFormat? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => PageImageFormat.Png,
        ".jpg" or ".jpeg" => PageImageFormat.Jpeg,
        ".webp" => PageImageFormat.WebP,
        _ => null
    };

    /// <summary>How many pixels a page of <paramref name="bounds"/> (millimetres) is at <paramref name="pixelsPerMm"/>.</summary>
    public static (int Width, int Height) PixelSize(Rect2D bounds, double pixelsPerMm) =>
        (Pixels(bounds.Width * pixelsPerMm), Pixels(bounds.Height * pixelsPerMm));

    /// <summary>
    /// The size of <paramref name="pages"/> as one strip, each drawn at <paramref name="pixelsPerMm"/>:
    /// as wide as the widest of them, the narrower ones scaled up to that, one under the other.
    /// </summary>
    public static (int Width, int Height) StripSize(IReadOnlyList<PageImage> pages, Func<PageImage, double> pixelsPerMm)
    {
        var (width, heights) = StripLayout(pages, pixelsPerMm);
        return (width, (int)Math.Min(heights.Sum(h => (long)h), int.MaxValue));
    }

    /// <summary>The strip's width and each page's height in it. A page as wide as the strip keeps exactly the size it has on its own.</summary>
    private static (int Width, List<int> Heights) StripLayout(IReadOnlyList<PageImage> pages, Func<PageImage, double> pixelsPerMm)
    {
        var sizes = pages.Select(p => PixelSize(p.Bounds, pixelsPerMm(p))).ToList();
        var width = sizes.Count == 0 ? 0 : sizes.Max(s => s.Width);
        return (width, sizes.Select(s => s.Width == width || s.Width < 1 ? s.Height : Math.Max(Pixels((double)s.Height * width / s.Width), 1)).ToList());
    }

    /// <summary>
    /// Throws <see cref="PageImageTooLargeException"/> if a <paramref name="width"/> ×
    /// <paramref name="height"/> picture can't be written as <paramref name="format"/>;
    /// <paramref name="what"/> names it in the message ("Page 3", "The strip").
    /// </summary>
    public static void Check(int width, int height, PageImageFormat format, string what)
    {
        if (width < 1 || height < 1)
            throw new PageImageTooLargeException(T("{0} would be less than a pixel across. Choose a higher quality.", what));
        var maxSide = format == PageImageFormat.WebP ? MaxWebPSidePx : MaxSidePx;
        var size = FormattableString.Invariant($"{width} × {height} px");
        if (width > maxSide || height > maxSide)
        {
            throw new PageImageTooLargeException(format == PageImageFormat.WebP
                ? T("{0} would be {1}, and a WebP picture can't be over {2} px on a side. Choose PNG, fewer pages or a lower quality.", what, size, MaxWebPSidePx)
                : T("{0} would be {1}, too long for one picture (the most is {2} px on a side). Choose fewer pages or a lower quality.", what, size, MaxSidePx));
        }
        if ((long)width * height > MaxPixels)
            throw new PageImageTooLargeException(T("{0} would be {1}, too big for one picture. Choose fewer pages or a lower quality.", what, size));
    }

    /// <summary>Writes one page as a picture at <paramref name="pixelsPerMm"/>, on white paper.</summary>
    public static void Write(Stream output, PageImage page, double pixelsPerMm, PageImageFormat format = PageImageFormat.Png, PageArt? art = null, string? what = null)
    {
        what ??= T("The page");
        var (width, height) = PixelSize(page.Bounds, pixelsPerMm);
        Check(width, height, format, what);
        using var surface = NewSurface(width, height, what);
        DrawPage(surface.Canvas, page, 0, width, height, art ?? PageArt.None);
        Encode(surface, output, format);
    }

    /// <summary>
    /// Writes <paramref name="pages"/> as one long picture, each drawn at <paramref name="pixelsPerMm"/>
    /// and set straight under the one before - a webcomic's vertical scroll (see <see cref="StripSize"/>).
    /// <paramref name="drawn"/> is told after each page (its index), and may throw to stop.
    /// </summary>
    public static void WriteStrip(Stream output, IReadOnlyList<PageImage> pages, Func<PageImage, double> pixelsPerMm, PageImageFormat format = PageImageFormat.Png,
        PageArt? art = null, Action<int>? drawn = null)
    {
        if (pages.Count == 0)
            throw new ArgumentException("A strip needs at least one page.", nameof(pages));
        var (width, heights) = StripLayout(pages, pixelsPerMm);
        var height = (int)Math.Min(heights.Sum(h => (long)h), int.MaxValue);
        Check(width, height, format, T("The strip"));
        using var surface = NewSurface(width, height, T("The strip"));
        var top = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            DrawPage(surface.Canvas, pages[i], top, width, heights[i], art ?? PageArt.None);
            top += heights[i];
            drawn?.Invoke(i);
        }
        Encode(surface, output, format);
    }

    private static int Pixels(double value) => (int)Math.Min(Math.Round(value), int.MaxValue);

    private static SKSurface NewSurface(int width, int height, string what)
    {
        var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new PageImageTooLargeException(T("{0} would be {1}, more than this computer has the memory for. Choose fewer pages or a lower quality.", what, FormattableString.Invariant($"{width} × {height} px")));
        surface.Canvas.Clear(SKColors.White);
        return surface;
    }

    /// <summary>Draws <paramref name="page"/> into the <paramref name="width"/> × <paramref name="height"/> pixels starting <paramref name="top"/> down the canvas, and nowhere else.</summary>
    private static void DrawPage(SKCanvas canvas, PageImage page, int top, int width, int height, PageArt art)
    {
        canvas.Save();
        canvas.ClipRect(new SKRect(0, top, width, top + height));
        canvas.Translate(0, top);
        canvas.Scale((float)(width / page.Bounds.Width), (float)(height / page.Bounds.Height));
        canvas.Translate(-(float)page.Bounds.Left, -(float)page.Bounds.Top);
        PictureRenderer.InFull(() => PageRenderer.Draw(canvas, page.Bounds, page.PanelsInOrder, page.Folio, art.Characters, art.IssueLooks, art.Pictures, art.Fields));
        canvas.Restore();
    }

    private static void Encode(SKSurface surface, Stream output, PageImageFormat format)
    {
        using var image = surface.Snapshot();
        using var data = format switch
        {
            PageImageFormat.Jpeg => image.Encode(SKEncodedImageFormat.Jpeg, LossyQuality),
            PageImageFormat.WebP => image.Encode(SKEncodedImageFormat.Webp, LossyQuality),
            _ => image.Encode(SKEncodedImageFormat.Png, 100)
        } ?? throw new IOException(T("Couldn't write the picture as {0}.", Extension(format).ToUpperInvariant()));
        data.SaveTo(output);
    }
}
