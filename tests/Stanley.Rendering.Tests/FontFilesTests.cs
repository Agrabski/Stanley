using System.Buffers.Binary;
using SkiaSharp;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>Font files that travel with a comic (docs/lettering-fonts.md §3): what's in one, whether it may be copied, and a comic's own fonts winning over the computer's.</summary>
public class FontFilesTests
{
    private static byte[] Anton => BundledFonts.Faces().First(f => f.Family.Name == "Anton").Data;

    /// <summary>A copy of <paramref name="font"/> whose OS/2 table says <paramref name="fsType"/> about embedding.</summary>
    internal static byte[] WithFsType(byte[] font, ushort fsType)
    {
        var copy = (byte[])font.Clone();
        var tables = BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4));
        for (var i = 0; i < tables; i++)
        {
            var record = copy.AsSpan(12 + 16 * i, 16);
            if (record[..4].SequenceEqual("OS/2"u8))
            {
                var offset = (int)BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
                BinaryPrimitives.WriteUInt16BigEndian(copy.AsSpan(offset + 8), fsType);
                return copy;
            }
        }
        throw new InvalidOperationException("The font has no OS/2 table.");
    }

    [Theory]
    [InlineData(0x0000, FontEmbedding.Allowed)] // installable
    [InlineData(0x0008, FontEmbedding.Allowed)] // editable
    [InlineData(0x000C, FontEmbedding.Allowed)] // preview & print and editable: the least restrictive counts
    [InlineData(0x0100, FontEmbedding.Allowed)] // no subsetting - the whole file is what's copied
    [InlineData(0x0002, FontEmbedding.Restricted)]
    [InlineData(0x0004, FontEmbedding.ViewOnly)]
    [InlineData(0x0006, FontEmbedding.ViewOnly)]
    [InlineData(0x0200, FontEmbedding.BitmapOnly)]
    [InlineData(0x0208, FontEmbedding.BitmapOnly)]
    public void A_fonts_embedding_bits_say_whether_its_file_may_go_with_a_comic(int fsType, FontEmbedding expected) =>
        Assert.Equal(expected, FontFiles.Permission((ushort)fsType));

    [Fact]
    public void The_permission_is_read_from_the_font_itself()
    {
        Assert.Equal(FontEmbedding.Allowed, FontFiles.Permission(Assert.Single(FontFiles.Faces(Anton))));
        Assert.Equal(FontEmbedding.Restricted, FontFiles.Permission(Assert.Single(FontFiles.Faces(WithFsType(Anton, 0x0002)))));
        Assert.Equal(FontEmbedding.ViewOnly, FontFiles.Permission(Assert.Single(FontFiles.Faces(WithFsType(Anton, 0x0004)))));
    }

    [Fact]
    public void Bytes_that_arent_a_font_hold_no_faces()
    {
        Assert.Empty(FontFiles.Faces([]));
        Assert.Empty(FontFiles.Faces([1, 2, 3]));
        Assert.Empty(FontFiles.Faces("version https://git-lfs.github.com/spec/v1\noid sha256:0000\nsize 12345\n"u8.ToArray())); // an LFS pointer left by a clone without LFS
    }

    [Theory]
    [InlineData("Wild Words", "Wild Words")]
    [InlineData(" A/B: \"C\" ", "A_B_ _C_")]
    [InlineData("...", "font")]
    public void A_familys_folder_is_its_name_made_safe_for_any_file_system(string family, string expected) =>
        Assert.Equal(expected, FontFiles.SafeName(family));

    [Fact]
    public void A_comics_own_fonts_are_available_under_their_names_until_the_next_comic()
    {
        const string name = "Stanley Test Comic Font 7c1d";
        var face = Assert.Single(FontFiles.Faces(Anton));
        Assert.False(Lettering.IsAvailable(name));

        Lettering.SetComicFaces([KeyValuePair.Create(name, face)]);
        try
        {
            Assert.True(Lettering.IsAvailable(name));
            Assert.True(Lettering.IsFromComic(name.ToUpperInvariant()));
            Assert.False(Lettering.IsBundled(name));
            Assert.False(Lettering.IsInstalled(name));
            Assert.Contains(name, Lettering.ComicFamilies);
            Assert.DoesNotContain(name, Lettering.SystemFamilies);
            Assert.Equal(name, Lettering.Resolve(name));
            Assert.Same(face, Lettering.Typeface(name));
            Assert.Same(face, Lettering.Typeface(name, bold: true)); // its one face, emboldened when drawn
        }
        finally
        {
            Lettering.SetComicFaces([]);
        }

        Assert.False(Lettering.IsAvailable(name));
        Assert.Empty(Lettering.ComicFamilies);
        Assert.Same(Lettering.Typeface(null), Lettering.Typeface(name));
    }

    [Fact]
    public void An_installed_familys_files_can_be_read_to_keep_with_a_comic()
    {
        Assert.Null(FontFiles.Installed("No Such Font 5f2c"));

        var family = Lettering.SystemFamilies.FirstOrDefault(f => FontFiles.Installed(f) is { Files.Count: > 0 });
        Assert.SkipWhen(family is null, "this computer has no installed font whose file can be read");

        var installed = FontFiles.Installed(family!)!;
        Assert.Equal(installed.Files.Count, installed.Files.Select(f => f.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var file in installed.Files)
        {
            Assert.StartsWith(FontFiles.SafeName(family!) + "-", file.FileName, StringComparison.Ordinal);
            Assert.Contains(Path.GetExtension(file.FileName), new[] { ".ttf", ".otf", ".ttc" });
            var faces = FontFiles.Faces(file.Data);
            Assert.NotEmpty(faces);
            Assert.Contains(faces, f => string.Equals(f.FamilyName, SKFontManager.Default.MatchFamily(family)!.FamilyName, StringComparison.OrdinalIgnoreCase));
        }
    }
}
