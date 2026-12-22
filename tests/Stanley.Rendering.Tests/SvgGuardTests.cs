using System.Buffers.Binary;
using System.Text;
using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>
/// SVGs that would hang the reader, or overflow its stack - which kills the test run, as it did the app -
/// are refused; everything else, however odd, is still drawn (docs/sticker-system.md §6.5).
/// </summary>
public class SvgGuardTests
{
    private const int Hangs = 60_000;

    private static string Doc(string body) =>
        $"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" viewBox="0 0 10 10">{body}</svg>""";

    private static string Many(int count, Func<int, string> one) => string.Concat(Enumerable.Range(0, count).Select(one));

    private static string Many(int count, string one) => string.Concat(Enumerable.Repeat(one, count));

    /// <summary>On a thread of its own, so a test that hangs is reported instead of holding up the rest.</summary>
    private static Task<T> Run<T>(Func<T> work) => Task.Factory.StartNew(work, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static async Task Refused(string svg)
    {
        var file = ArtFile.Svg(svg);
        Assert.Null(await Run(() => StickerSvg.Parse(file)));
        Assert.Contains("can't be used", StickerSvg.Problem(file), StringComparison.Ordinal);
    }

    private static async Task<ParsedArt> Drawn(string svg)
    {
        var file = ArtFile.Svg(svg);
        var art = await Run(() => StickerSvg.Parse(file));
        Assert.Null(StickerSvg.Problem(file));
        Assert.NotEmpty(art!.Layers.Values.SelectMany(l => l));
        return art;
    }

    private const string Square = """<rect width="9" height="9"/>""";

    [Theory(Timeout = Hangs)]
    [InlineData("""<g id="a"><use href="#a"/></g>""")]
    [InlineData("""<g id="a"><use xlink:href="#a"/></g>""")]
    [InlineData("""<use id="a" href="#a"/>""")]
    [InlineData("""<g><g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g></g>""")]
    [InlineData("""<defs><symbol id="a"><use href="#b"/></symbol><g id="b"><use href="#c"/></g><g id="c"><use href="#a"/></g></defs><use href="#b"/>""")]
    [InlineData("""<g inkscape:label="front"><g id="a"><use href="#a"/></g></g>""")] // a layer of its own
    [InlineData("""<defs><g id="a"><use href="#a"/></g></defs><g inkscape:label="back"><rect width="9" height="9"/></g><g inkscape:label="front"><use href="#a"/></g>""")]
    [InlineData("""<defs><mask id="m"><g id="a"><use href="#a"/></g></mask></defs>""")] // drawn whether it's used or not
    [InlineData("""<clipPath id="c"><path clip-path="url(#c)" d="M0,0h9v9z"/></clipPath><rect clip-path="url(#c)" width="9" height="9"/>""")]
    [InlineData("""<clipPath id="c" clip-path="url(#c)"><rect width="9" height="9"/></clipPath><rect clip-path="url(#c)" width="9" height="9"/>""")]
    [InlineData("""<clipPath id="c"><path style="fill:red; clip-path:url(#d)" d="M0,0h9v9z"/></clipPath><clipPath id="d"><path style="clip-path: url(#c)" d="M0,0h9v9z"/></clipPath><rect style="clip-path:url(#c)" width="9" height="9"/>""")]
    // The style only counts once the reader has been past it: the second time round it's a loop.
    [InlineData("""<rect id="b" width="9" height="9"/><g id="a"><use href="#b" style="href:#a"/></g><use href="#a"/>""")]
    // The name goes into an XPath: this one asks for the whole drawing.
    [InlineData("""<g id="a"><use href="#x' or 'a'='a"/></g>""")]
    // The first "a" in the file is harmless, but a copy brings the second before it.
    [InlineData("""<use href="#b"/><rect id="a" width="1" height="1"/><g id="b"><g id="a"><use href="#a"/></g></g>""")]
    public async Task A_drawing_that_contains_itself_is_refused(string body) => await Refused(Doc(body));

    [Fact(Timeout = Hangs)]
    public async Task A_drawing_nested_too_deep_is_refused()
    {
        await Refused(Doc(Many(20_000, "<g>") + Square + Many(20_000, "</g>")));
        await Refused(Doc("<metadata>" + Many(20_000, "<g>") + Many(20_000, "</g>") + "</metadata>" + Square));
        await Refused(Doc("""<text font-size="5" font-family="serif">""" + Many(5_000, "<tspan>") + "a" + Many(5_000, "</tspan>") + "</text>"));
        // Flat in the file, deep once the references are followed.
        await Refused(Doc("<defs>" + Many(3_000, n => $"""<g id="u{n}"><use href="#u{n + 1}"/></g>""") + """</defs><use href="#u0"/>"""));
        await Refused(Doc(Many(3_000, n => $"""<clipPath id="c{n}"><path clip-path="url(#c{n + 1})" d="M0,0h9v9z"/></clipPath>""") + """<rect clip-path="url(#c0)" width="9" height="9"/>"""));
        await Refused(Doc("<style>" + Many(20_000, "@media all{") + "</style>" + Square));
        await Refused(Doc("<style>" + Many(20_000, ":not(") + "</style>" + Square));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_drawing_deeper_than_anyones_is_still_drawn_if_the_reader_can()
    {
        await Drawn(Doc(Many(900, """<g transform="scale(1)">""") + Square + Many(900, "</g>")));
        await Drawn(Doc("<defs>" + Many(300, n => $"""<g id="u{n}"><use href="#u{n + 1}"/></g>""") + $"""<g id="u300">{Square}</g></defs><use href="#u0"/>"""));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_small_drawing_that_unfolds_into_a_huge_one_is_refused()
    {
        // Ten of the one before, twelve times over.
        await Refused(Doc($"""<g><g id="l0">{Square}</g>""" + Many(12, n => $"""<g id="l{n + 1}">{Many(10, $"""<use href="#l{n}"/>""")}</g>""") + "</g>"));
        // Only ever one of the one before - but the reader leaves its copies in, and copies those.
        await Refused(Doc($"""<g><g id="l0">{Square}</g>""" + Many(45, n => $"""<g id="l{n + 1}"><use href="#l{n}"/></g>""") + "</g>"));
        // The same clip over and over.
        await Refused(Doc($"""<clipPath id="c"><path d="M0,0{Many(20_000, " L1.5,2.5")}"/></clipPath>""" + Many(20_000, """<rect clip-path="url(#c)" width="9" height="9"/>""")));
        // Entities.
        await Refused("<!DOCTYPE svg [<!ENTITY a \"" + Many(1_000, "<rect/>") + "\"><!ENTITY b \"" + Many(1_100, "&a;") + "\">]>" + Doc("&b;"));
        // One endless number.
        await Refused(Doc($"""<path d="M0,0L{new string('1', 2_000_000)},1"/>"""));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_drawing_inside_the_drawing_is_looked_over_too()
    {
        static string Inside(string svg) => Doc($"""<image width="9" height="9" xlink:href="data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}"/>""");
        await Refused(Inside(Doc("""<g id="a"><use href="#a"/></g>""")));
        await Refused(Inside(Inside(Doc("""<g id="a"><use href="#a"/></g>"""))));
        await Refused(Doc($"""<image width="9" height="9" href="data:image/svg+xml;utf8,{Uri.EscapeDataString(Doc("""<g id="a"><use href="#a"/></g>"""))}"/>"""));
        await Drawn(Inside(Doc(Square)));
        await Drawn(Inside("<?xml version=\"1.0\"?>\n<!DOCTYPE svg [<!ENTITY red \"#ff0000\">]>\n" + Doc("""<rect width="9" height="9" fill="&red;"/>""")));
    }

    [Fact(Timeout = Hangs)]
    public async Task An_embedded_font_without_an_end_is_refused()
    {
        await Refused(Doc("<style>@font-face{font-family:x</style>" + Square));
        await Refused(Doc("<style>@font-face{font-family:\"x}</style>" + Square));
        await Drawn(Doc("""<style>@import url(http://example.com/f.css); @font-face{font-family:"x"; src:url("data:font/woff2;base64,AAAA") format("woff2")} .a{fill:red}</style><rect class="a" width="9" height="9"/>"""));
    }

    /// <summary>The reader doesn't follow these, so they never did any harm - and still draw as they did.</summary>
    [Theory(Timeout = Hangs)]
    [InlineData("""<pattern id="p"><rect width="9" height="9" fill="url(#p)"/></pattern><rect width="9" height="9" fill="url(#p)"/>""")]
    [InlineData("""<mask id="m"><rect width="5" height="5" mask="url(#m)"/></mask><rect width="9" height="9" mask="url(#m)"/>""")]
    [InlineData("""<linearGradient id="g" xlink:href="#h"><stop stop-color="red"/></linearGradient><linearGradient id="h" xlink:href="#g"/><rect width="9" height="9" fill="url(#g)"/>""")]
    [InlineData("""<style>.x{clip-path:url(#c)}</style><clipPath id="c"><path class="x" d="M0,0h9v9z"/></clipPath><rect class="x" width="9" height="9"/>""")]
    [InlineData("""<symbol id="i"><rect width="9" height="9"/></symbol><g id="i"><use href="#i"/></g>""")] // two of one name, as icon sheets have
    [InlineData("""<g id="a"><rect width="9" height="9"/><metadata><use href="#a"/></metadata></g>""")]
    [InlineData("""<use href="#gone"/><use href="other.svg#a"/><rect width="9" height="9" clip-path="url(#gone)"/>""")]
    public async Task A_loop_the_reader_never_goes_round_is_let_be(string body) => await Drawn(Doc(body));

    [Fact(Timeout = Hangs)]
    public async Task An_ordinary_editors_file_is_drawn_whatever_else_is_in_it()
    {
        var art = await Drawn("""
            <?xml version="1.0" encoding="utf-8"?>
            <?xml-stylesheet href="style.css" type="text/css"?>
            <!-- Generator: Adobe Illustrator -->
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [ <!ENTITY ns_svg "http://www.w3.org/2000/svg"> <!ENTITY ns_ai "http://ns.adobe.com/AdobeIllustrator/10.0/"> ]>
            <svg xmlns="&ns_svg;" xmlns:i="&ns_ai;" xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:sodipodi="http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd" viewBox="0 0 10 10" onload="start()">
            <metadata><i:pgf id="adobe_illustrator_pgf">eJzs</i:pgf></metadata>
            <sodipodi:namedview pagecolor="#fff"/>
            <script>alert(1)</script>
            <style type="text/css">@import url(http://example.com/x.css); .st0{clip-path:url(#SVGID_2_);} .st1{fill:url(#SVGID_3_);} .\73t2{fill:u\72l(#SVGID_3_)}</style>
            <defs><rect id="SVGID_1_" width="10" height="10"/></defs><clipPath id="SVGID_2_"><use xlink:href="#SVGID_1_" style="overflow:visible;"/></clipPath>
            <linearGradient id="SVGID_3_"><stop offset="0" style="stop-color:#FFFFFF"/><stop offset="1" style="stop-color:#ff0000"/></linearGradient>
            <a xlink:href="http://example.com/"><path d="M0,0h1v1z"/></a>
            <image width="2" height="2" xlink:href="data:image/png;base64,iVBORw0KGgo="/><image width="2" height="2" xlink:href="photo.jpg"/>
            <g class="st0" style="font-family:'\41 rial'"><path class="st1" style="fill:url(#SVGID_3_)" onclick="go()" d="M0,0h9v9z"/><rect class="st2" width="2" height="2"/></g></svg>
            """.TrimStart());
        Assert.Contains(art.Part(""), e => e.Fill?.Gradient is not null);
    }

    [Fact]
    public void The_whole_starter_library_is_drawn()
    {
        var files = StickerLibrary.StickerLibrary.All.SelectMany(s => s.Asset.Files.Select(f => (Name: s.Key + "/" + f.Key, File: f.Value)))
            .Concat(StickerLibrary.StickerLibrary.PatternTiles.Select(t => (Name: t.Key, File: t.Value)))
            .Where(f => f.File.IsSvg).ToList();
        Assert.True(files.Count > 300);
        Assert.All(files, f => Assert.True(StickerSvg.Problem(f.File) is null, f.Name));
    }

    [Fact]
    public void The_whole_starter_library_takes_a_thousandth_of_what_a_drawing_may()
    {
        foreach (var file in StickerLibrary.StickerLibrary.All.SelectMany(s => s.Asset.Files.Values).Concat(StickerLibrary.StickerLibrary.PatternTiles.Values).Where(f => f.IsSvg))
        {
            var art = StickerSvg.Parse(file)!;
            Assert.InRange(art.ReadingWork, 1, SvgGuard.MaxWork / 1_000);
            Assert.InRange(art.DrawingWork, 1, SvgGuard.MaxDrawing / 1_000);
        }
    }

    // ---------------------------------------------------------------- slow to draw

    private static string Wander(Random random, int curves, double step)
    {
        double x = random.NextDouble() * 10, y = random.NextDouble() * 10;
        string Next() => FormattableString.Invariant($"{x = Math.Clamp(x + (random.NextDouble() - 0.5) * step, 0, 10):0.##},{y = Math.Clamp(y + (random.NextDouble() - 0.5) * step, 0, 10):0.##}");
        return "M" + Next() + Many(curves, _ => $"C{Next()} {Next()} {Next()}");
    }

    /// <summary>Ten thousand outlined shapes: a photo traced in far more detail than most.</summary>
    private static string Traced()
    {
        var random = new Random(1);
        return Doc(Many(10_000, n => $"""<path fill="#a{n % 10}c" stroke="#000" stroke-width="0.03" d="{Wander(random, 12, 0.3)}Z"/>"""));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_traced_photo_is_drawn_with_plenty_to_spare()
    {
        var art = await Drawn(Traced());
        Assert.InRange(art.ReadingWork, 0, SvgGuard.MaxWork / 4);
        Assert.InRange(art.DrawingWork, 0, SvgGuard.MaxDrawing / 4);
        Assert.InRange(art.DrawingWork, 0, SvgGuard.MaxWornDrawing / 3);
        // An engraving, and hatching right across the page: a great many lines, but not much to draw.
        var random = new Random(1);
        await Drawn(Doc($"""<path fill="none" stroke="#000" stroke-width="0.01" d="{Many(20_000, _ => Wander(random, 2, 0.3))}"/>"""));
        await Drawn(Doc($"""<path fill="none" stroke="#000" stroke-width="0.01" d="{Many(3_000, n => FormattableString.Invariant($"M{n % 1000 / 100.0:0.##},0L{n % 991 / 100.0:0.##},10"))}"/>"""));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_small_file_that_takes_ages_to_draw_is_refused()
    {
        var random = new Random(1);
        // A megabyte that's read in no time - and then took over ten seconds each time the page was drawn.
        await Refused(Doc($"""<path fill="none" stroke="#000" stroke-width="0.1" d="{Wander(random, 40_000, 20)}"/>"""));
        await Refused(Doc($"""<path fill="none" stroke="#000" stroke-width="1" stroke-dasharray="0.001 0.001" d="{Wander(random, 60, 20)}"/>"""));
        await Refused(Doc("<g>" + $"""<g id="a">{Many(300, Square)}</g>""" + Many(300, """<use href="#a"/>""") + "</g>"));
    }

    [Fact(Timeout = Hangs)]
    public async Task Whats_too_slow_to_draw_for_a_character_is_still_a_picture()
    {
        var file = ArtFile.Svg(Doc(Many(20_000, Square)));
        var art = await Run(() => StickerSvg.Parse(file));
        Assert.InRange(art!.DrawingWork, SvgGuard.MaxWornDrawing, SvgGuard.MaxDrawing);
        Assert.True(PictureRenderer.CanRead(file));
        var worn = StickerImport.FromFile(StickerSlots.Accessory, "Heavy", file, ViewAngle.Front);
        Assert.Null(worn.Asset);
        Assert.Contains("too complicated to wear", worn.Error, StringComparison.Ordinal);
        // One that's in a comic already isn't drawn, as if it couldn't be read.
        var light = StickerImport.FromFile(StickerSlots.Accessory, "Light", ArtFile.Svg(Doc(Square)), ViewAngle.Front).Asset!;
        Assert.NotNull(StickerArtPieces.ArtFor(light, "default", ViewAngle.Front));
        Assert.Null(StickerArtPieces.ArtFor(light with { Files = light.Files.ToDictionary(f => f.Key, _ => file) }, "default", ViewAngle.Front));
    }

    [Fact(Timeout = Hangs)]
    public async Task Clips_in_clips_over_and_over_are_refused()
    {
        var random = new Random(1);
        await Refused(Doc(Many(20, n => $"""<clipPath id="c{n}"><path d="{Wander(random, 1_000, 20)}"/></clipPath>""") + "<g>"
            + Many(100, Many(20, n => $"""<g clip-path="url(#c{n})">""") + Square + Many(20, "</g>")) + "</g>"));
        // A thousand ordinary ones are nothing.
        await Drawn(Doc("""<clipPath id="a"><circle cx="5" cy="5" r="4"/></clipPath><clipPath id="b"><rect x="1" width="7" height="9"/></clipPath><g>"""
            + Many(1_000, $"""<g clip-path="url(#a)"><g clip-path="url(#b)">{Square}</g></g>""") + "</g>"));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_slow_drawing_is_shown_as_a_picture_of_itself_and_exported_as_drawn()
    {
        var simple = ArtFile.Svg(Doc(Square));
        Assert.False(PictureRenderer.HasStandIn(simple));
        var slow = ArtFile.Svg(Traced());
        Assert.True(await Run(() => PictureRenderer.HasStandIn(slow)));

        SKBitmap Shown(bool inFull)
        {
            var bitmap = new SKBitmap(200, 200);
            using var canvas = new SKCanvas(bitmap);
            void Draw() => PictureRenderer.Draw(canvas, slow, new(0, 0, 200, 200), cover: false);
            if (inFull)
                PictureRenderer.InFull(Draw);
            else
                Draw();
            return bitmap;
        }
        using var stoodIn = Shown(inFull: false);
        using var drawn = Shown(inFull: true);
        Assert.InRange(stoodIn.Pixels.Zip(drawn.Pixels, (a, b) => Math.Abs(a.Green - b.Green) + Math.Abs(a.Alpha - b.Alpha)).Average(), 0.0001, 12);

        var panel = new ProjectModel.Issues.Panel(ProjectModel.Ids.PanelId.New(), ProjectModel.Geometry.PanelShapes.Rectangle(new(0, 0, 100, 100)), new ProjectModel.Issues.InlineBackground("slow.svg"), [], []);
        using var pdf = new MemoryStream();
        PageRenderer.ExportPdf(pdf, new(0, 0, 100, 100), [panel], pictures: new Dictionary<string, ArtFile> { ["slow.svg"] = slow });
        Assert.DoesNotContain("/Subtype /Image", Encoding.Latin1.GetString(pdf.ToArray()), StringComparison.Ordinal);
    }

    [Fact(Timeout = Hangs)]
    public async Task Files_read_ahead_have_their_answer_ready()
    {
        ArtFile[] files = [ArtFile.Svg(Doc(Square)), ArtFile.Svg(Doc("""<g id="a"><use href="#a"/></g>""")), ArtFile.Svg("<svg"), ArtFile.Png([1, 2, 3])];
        await PictureRenderer.ReadAhead(files.Take(2), files);
        Assert.All(files, f => Assert.True(StickerSvg.IsRead(f)));
        Assert.True(PictureRenderer.ReadAhead(files.Take(2), files).IsCompleted);
        Assert.True(PictureRenderer.CanRead(files[0]));
        Assert.Contains("can't be used", StickerSvg.Problem(files[1]), StringComparison.Ordinal);
    }

    [Fact]
    public void What_an_element_follows_comes_from_its_own_class_first_and_then_its_groups()
    {
        var art = StickerSvg.Parse(Doc("""
            <g class="slot-hair side-left"><g class="solid"><rect width="1" height="1"/><rect class="slot-eyes side-right" width="2" height="2"/></g><rect width="3" height="3"/></g>
            <g data-stanley-guide="1"><g><rect filter="url(#f)" width="4" height="4"/></g></g><rect filter="url(#f)" width="5" height="5"/>
            """));
        Assert.Equal([("hair", true, LimbSide.Left), ("eyes", true, LimbSide.Right), ("hair", false, LimbSide.Left), (null, false, null)],
            art.Part("").Select(e => (e.Slot, e.Solid, e.Side)));
        Assert.Equal(["filter (blur, shadow) ignored"], art.Report);
    }

    [Fact]
    public void What_cant_be_drawn_is_looked_at_once()
    {
        var file = ArtFile.Svg(Doc("""<g id="a"><use href="#a"/></g>"""));
        Assert.Same(StickerSvg.Problem(file), StickerSvg.Problem(file));
        Assert.Equal("not an SVG file Stanley can read", StickerSvg.Problem(ArtFile.Svg("<svg")));
        // Thrown by the reader itself, and once let through to whoever was drawing the page.
        Assert.Null(StickerSvg.Parse(ArtFile.Svg(Doc("""<clipPath id="c"><rect clip-path="url(#d)" width="9" height="9"/></clipPath><clipPath id="d"><rect width="9" height="9"/></clipPath><rect clip-path="url(#c)" width="9" height="9"/>"""))));
    }

    [Fact(Timeout = Hangs)]
    public async Task A_picture_with_a_loop_is_drawn_as_a_missing_one()
    {
        var loop = ArtFile.Svg(Doc("""<g id="a"><use href="#a"/></g>"""));
        Assert.Null(await Run(() => PictureRenderer.Size(loop)));
    }

    // ---------------------------------------------------------------- outlines

    [Fact(Timeout = Hangs)]
    public async Task Clips_and_shapes_of_a_thousand_crossing_lines_dont_take_hours()
    {
        static string Star(double shift) => "M" + string.Join(" L", Enumerable.Range(0, 1_500).Select(i => FormattableString.Invariant($"{5 + 4 * Math.Cos(i * 2.4) + shift:0.###},{5 + 4 * Math.Sin(i * 2.4):0.###}"))) + "Z";
        var art = await Drawn(Doc($"""<clipPath id="a"><path d="{Star(0)}"/></clipPath><clipPath id="b"><path d="{Star(0.3)}"/></clipPath><g clip-path="url(#a)"><g clip-path="url(#b)">{Square}</g></g>"""));
        var clip = art.Part("").Single().Clip!;
        Assert.False(clip.IsEmpty);

        using var one = SKPath.ParseSvgPathData(Star(0));
        using var other = SKPath.ParseSvgPathData(Star(0.3));
        using var union = await Run(() => FigureGeometry.Union(FigureGeometry.Copy(one), FigureGeometry.Copy(other)));
        Assert.InRange(union.TightBounds.Width, 8.2f, 8.4f);
        using var left = await Run(() => FigureGeometry.Combine(one, other, SKPathOp.Difference));
        Assert.True(left.TightBounds.Width <= one.TightBounds.Width + 0.1f);
    }

    [Fact]
    public void Ordinary_outlines_are_still_combined_exactly()
    {
        using var ring = SKPath.ParseSvgPathData("M" + string.Join(" L", Enumerable.Range(0, 5_000).Select(i => FormattableString.Invariant($"{Math.Cos(i * Math.Tau / 5_000):0.#####},{Math.Sin(i * Math.Tau / 5_000):0.#####}"))) + "Z");
        Assert.False(FigureGeometry.Tangled(ring, ring));
    }

    // ---------------------------------------------------------------- fonts

    [Fact(Timeout = Hangs)]
    public async Task A_font_with_a_letter_made_of_itself_is_not_used()
    {
        Assert.True(SvgFonts.IsSound(Font(component: 1)));
        Assert.False(SvgFonts.IsSound(Font(component: 2)));
        await Run(() => StickerSvg.Parse(ArtFile.Svg(Doc($"""<style>@font-face{"{"}font-family:"x";src:url("data:font/ttf;base64,{Convert.ToBase64String(Font(component: 2))}"){"}"}</style>{Square}<text font-family="x" font-size="5">a</text>"""))));
    }

    [Fact]
    public void Text_in_an_embedded_font_is_still_drawn_in_it()
    {
        var assembly = typeof(VectSharp.FontFamily).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("Cousine-Bold.ttf", StringComparison.Ordinal)))!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        SKRect Bounds(string css, string family)
        {
            var art = StickerSvg.Parse(Doc($"""{css}<text x="1" y="8" font-family="{family}" font-size="5">iii</text>"""));
            return art.Bounds(art.Part(""));
        }
        var embedded = Bounds("<style>@font-face{font-family:\"mine\";src:url(\"data:font/ttf;base64," + Convert.ToBase64String(memory.ToArray()) + "\")}</style>", "mine");
        Assert.Equal(Bounds("", "Courier-Bold"), embedded);
        Assert.True(embedded.Width > 1.5 * Bounds("", "Helvetica").Width);
    }

    [Fact]
    public void Vectsharps_own_fonts_are_sound()
    {
        var assembly = typeof(VectSharp.FontFamily).Assembly;
        var fonts = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(fonts);
        foreach (var name in fonts)
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            Assert.True(SvgFonts.IsSound(memory.ToArray()), name);
        }
    }

    /// <summary>The least of a font: an empty glyph, a triangle, and one built from <paramref name="component"/>.</summary>
    private static byte[] Font(int component)
    {
        var triangle = Shorts(1, 0, 0, 10, 10, 2, 0, 0x0101, 0x0100, 0, 10, 0, 0, 0, 10); // three on-curve points, two bytes a coordinate
        var composite = Shorts(-1, 0, 0, 10, 10, 0x0000, component, 0);
        var head = Shorts(1, 0, 1, 0, 0, 0, 0, 0, 0, 1000, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10, 10, 0, 8, 2, 0, 0);
        var tables = new (string Tag, byte[] Data)[]
        {
            ("cmap", Shorts(0, 1, 3, 1, 0, 12, 0, 262, 0).Concat(Enumerable.Range(0, 256).Select(i => (byte)(i == 'a' ? 2 : 0))).ToArray()),
            ("glyf", [.. triangle, .. composite]),
            ("head", head),
            ("hhea", Shorts(1, 0, 800, -200, 0, 500, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1)),
            ("hmtx", Shorts(500, 0, 0, 0)),
            ("loca", Shorts(0, 0, triangle.Length / 2, (triangle.Length + composite.Length) / 2)),
            ("maxp", Shorts(0, 0x5000, 3)),
        };
        var font = new List<byte>(Shorts(1, 0, tables.Length, 0, 0, 0));
        var offset = 12 + 16 * tables.Length;
        foreach (var (tag, data) in tables)
        {
            font.AddRange(Encoding.ASCII.GetBytes(tag));
            font.AddRange(Shorts(0, 0, 0, offset, 0, data.Length));
            offset += data.Length;
        }
        foreach (var (_, data) in tables)
            font.AddRange(data);
        return [.. font];
    }

    private static byte[] Shorts(params int[] values)
    {
        var bytes = new byte[2 * values.Length];
        for (var i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(2 * i), unchecked((short)values[i]));
        return bytes;
    }
}
