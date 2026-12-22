using SkiaSharp;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>The comic lettering fonts Stanley ships with (docs/lettering-fonts.md): all there, all licensed to be, all able to letter Polish.</summary>
public class BundledFontsTests
{
    private const string Polish = "ąćęłńóśźżĄĆĘŁŃÓŚŹŻ";

    public static TheoryData<string> FamilyNames => [.. BundledFonts.Families.Select(f => f.Name)];

    private static List<SKTypeface> FacesOf(string family) =>
        BundledFonts.Faces().Where(f => f.Family.Name == family).SelectMany(f => FontFiles.Faces(f.Data)).ToList();

    [Theory]
    [MemberData(nameof(FamilyNames))]
    public void Every_face_of_a_bundled_font_has_the_whole_Polish_alphabet(string family)
    {
        var faces = FacesOf(family);
        Assert.NotEmpty(faces);
        foreach (var face in faces)
        {
            using var font = new SKFont(face, 12);
            var missing = Polish.Where(c => font.GetGlyph(c) == 0).ToArray();
            Assert.True(missing.Length == 0, $"{family} ({face.FontStyle.Weight}, {face.FontStyle.Slant}) lacks {new string(missing)}");
            Assert.True(font.ContainsGlyphs("Zażółć gęślą jaźń, 123?!"));
        }
    }

    [Theory]
    [MemberData(nameof(FamilyNames))]
    public void A_bundled_font_is_called_what_the_font_box_calls_it_and_may_be_passed_on(string family)
    {
        foreach (var face in FacesOf(family))
        {
            Assert.Equal(family, face.FamilyName);
            Assert.Equal(FontEmbedding.Allowed, FontFiles.Permission(face));
        }
    }

    [Theory]
    [MemberData(nameof(FamilyNames))]
    public void A_bundled_font_ships_beside_its_licence_which_is_the_OFL_or_Apache(string name)
    {
        var family = BundledFonts.Find(name)!;
        var licence = BundledFonts.LicenceText(family);

        var expected = family.Licence switch
        {
            "OFL-1.1" => "SIL OPEN FONT LICENSE Version 1.1",
            "Apache-2.0" => "Apache License",
            _ => null
        };
        Assert.True(expected is not null, $"{name} is under {family.Licence}: only OFL-1.1 and Apache-2.0 fonts may be bundled");
        Assert.Contains(expected, licence, StringComparison.Ordinal);
        if (family.Licence == "Apache-2.0")
            Assert.Contains("Version 2.0, January 2004", licence, StringComparison.Ordinal);
    }

    [Fact]
    public void Registering_them_makes_each_draw_in_its_own_face_without_Avalonia_and_leaves_the_default_alone()
    {
        var before = Lettering.DefaultFamily;

        BundledFonts.Register();
        BundledFonts.Register(); // once is enough; twice is harmless

        Assert.Equal(before, Lettering.DefaultFamily);
        foreach (var family in BundledFonts.Families)
        {
            Assert.True(Lettering.IsBundled(family.Name));
            Assert.Equal(family.Name, Lettering.Resolve(family.Name.ToUpperInvariant()), ignoreCase: true);
            Assert.Equal(family.Name, Lettering.Typeface(family.Name).FamilyName);
            Assert.Equal(1, Lettering.BundledFamilies.Count(f => f == family.Name));
        }
        // Comic Neue has real bold and italic faces; the one-weight display fonts fake theirs.
        Assert.True(Lettering.Typeface("Comic Neue", bold: true).FontStyle.Weight >= (int)SKFontStyleWeight.SemiBold);
        Assert.NotEqual(SKFontStyleSlant.Upright, Lettering.Typeface("Comic Neue", italic: true).FontStyle.Slant);
        using var shout = Lettering.Font(10, bold: true, family: "Bangers");
        Assert.True(shout.Embolden);
    }

    [Fact]
    public void Polish_lettering_in_a_bundled_font_is_drawn_not_boxed()
    {
        BundledFonts.Register();
        using var font = Lettering.Font(40, family: "Comic Neue");
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var withTails = new SKBitmap(400, 80);
        using var plain = new SKBitmap(400, 80);
        Draw(withTails, "gęślą jaźń");
        Draw(plain, "gesla jazn");

        Assert.True(Ink(withTails) > Ink(plain), "the ogoneks and accents add ink to the same letters");

        void Draw(SKBitmap bitmap, string text)
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            canvas.DrawText(text, 10, 50, SKTextAlign.Left, font, paint);
        }

        static int Ink(SKBitmap bitmap) => bitmap.Pixels.Count(p => p.Red < 128);
    }
}
