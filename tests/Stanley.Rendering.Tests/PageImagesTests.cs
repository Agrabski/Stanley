using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>Pages as picture files (docs/export.md): sizes, the three formats, the long strip, and the guard on absurd sizes.</summary>
public class PageImagesTests
{
    private static readonly PageImage A4 = new(new Rect2D(0, 0, 210, 297), []);

    private static SKBitmap Written(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        return SKBitmap.Decode(stream.ToArray());
    }

    [Theory]
    [InlineData(PageImageFormat.Png, "png")]
    [InlineData(PageImageFormat.Jpeg, "jpg")]
    [InlineData(PageImageFormat.WebP, "webp")]
    public void APage_IsWrittenInEachFormat_AtTheSizeItsScaleGives(PageImageFormat format, string extension)
    {
        using var stream = new MemoryStream();
        PageImages.Write(stream, A4, 96 / 25.4, format);

        using var codec = SKCodec.Create(new MemoryStream(stream.ToArray()));
        Assert.Equal(extension == "jpg" ? SKEncodedImageFormat.Jpeg : extension == "webp" ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Png, codec.EncodedFormat);
        Assert.Equal((794, 1123), (codec.Info.Width, codec.Info.Height));
        Assert.Equal(extension, PageImages.Extension(format));
        Assert.Equal(format, PageImages.FormatOf("Some Page." + extension.ToUpperInvariant()));
    }

    [Fact]
    public void FormatOf_KnowsJpegsOtherSpelling_AndNothingElse()
    {
        Assert.Equal(PageImageFormat.Jpeg, PageImages.FormatOf("a.jpeg"));
        Assert.Null(PageImages.FormatOf("a.pdf"));
        Assert.Null(PageImages.FormatOf("a folder"));
    }

    [Fact]
    public void APage_IsDrawnOnWhitePaper_WithItsFolio()
    {
        var page = A4 with { Folio = new PageFolio("7", PageNumberPosition.BottomCenter, IsRightHandPage: true) };

        using var plain = Written(s => PageImages.Write(s, A4, 4));
        using var numbered = Written(s => PageImages.Write(s, page, 4));

        static bool HasInk(SKBitmap image, int top) =>
            Enumerable.Range(top, image.Height - top).Any(y => Enumerable.Range(0, image.Width).Any(x => image.GetPixel(x, y).Red < 128));
        Assert.Equal(SKColors.White, plain.GetPixel(10, 10));
        Assert.False(HasInk(plain, 0));
        Assert.True(HasInk(numbered, numbered.Height - 80)); // the number, in the bottom margin
    }

    [Fact]
    public void AStrip_SetsThePagesUnderEachOther_EachScaledToItsWidth()
    {
        // A wide page and a square one half as wide: the square one is scaled up to the strip's width.
        var wide = new PageImage(new Rect2D(0, 0, 200, 100), [], new PageFolio("1", PageNumberPosition.BottomCenter, true));
        var square = new PageImage(new Rect2D(0, 0, 100, 100), []);
        var drawn = new List<int>();

        Assert.Equal((800, 1200), PageImages.StripSize([wide, square], _ => 4));
        using var strip = Written(s => PageImages.WriteStrip(s, [wide, square], _ => 4, drawn: drawn.Add));

        Assert.Equal((800, 1200), (strip.Width, strip.Height));
        Assert.Equal([0, 1], drawn);
        // The first page's number is in its own bottom margin - above the second page, not at the foot of the strip.
        bool InkBetween(int top, int bottom) => Enumerable.Range(top, bottom - top).Any(y => Enumerable.Range(0, strip.Width).Any(x => strip.GetPixel(x, y).Red < 128));
        Assert.True(InkBetween(300, 400));
        Assert.False(InkBetween(400, 1200));
    }

    [Fact]
    public void APictureTooBigToMake_IsRefusedWithItsSize_BeforeAnythingIsAllocated()
    {
        var tooManyPixels = Assert.Throws<PageImageTooLargeException>(() => PageImages.Check(20_000, 20_000, PageImageFormat.Png, "Page 3"));
        Assert.Contains("Page 3 would be 20000 × 20000 px", tooManyPixels.Message, StringComparison.Ordinal);

        var tooLong = Assert.Throws<PageImageTooLargeException>(() => PageImages.Check(800, 70_000, PageImageFormat.Png, "The strip"));
        Assert.Contains("too long for one picture", tooLong.Message, StringComparison.Ordinal);

        var webp = Assert.Throws<PageImageTooLargeException>(() => PageImages.Check(800, 20_000, PageImageFormat.WebP, "The strip"));
        Assert.Contains("WebP", webp.Message, StringComparison.Ordinal);
        PageImages.Check(800, 20_000, PageImageFormat.Png, "The strip"); // fine as a PNG

        Assert.Throws<PageImageTooLargeException>(() => PageImages.Check(0, 10, PageImageFormat.Png, "The page"));
    }

    [Fact]
    public void WritingAnAbsurdlyBigPageOrStrip_Throws_AndWritesNothing()
    {
        using var stream = new MemoryStream();

        Assert.Throws<PageImageTooLargeException>(() => PageImages.Write(stream, A4, 2400 / 25.4));
        // 400 A4 pages at 300 dpi: 1.4 million pixels tall.
        Assert.Throws<PageImageTooLargeException>(() => PageImages.WriteStrip(stream, Enumerable.Repeat(A4, 400).ToList(), _ => 300 / 25.4));
        Assert.Equal(0, stream.Length);
        Assert.IsAssignableFrom<IOException>(new PageImageTooLargeException("x")); // what callers already catch for a failed write
    }
}
