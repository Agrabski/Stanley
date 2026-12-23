using System.Buffers.Binary;
using SkiaSharp;

namespace Stanley.Rendering;

/// <summary>What a font's maker lets be done with its file (the OS/2 table's <c>fsType</c>), as far as keeping a copy with a comic goes.</summary>
public enum FontEmbedding
{
    /// <summary>The file may travel with a document that's still being worked on: "installable" or "editable" embedding.</summary>
    Allowed,

    /// <summary>"Restricted licence": no copies without the owner's say-so.</summary>
    Restricted,

    /// <summary>"Preview &amp; print": copies only in documents nobody edits any more - which a comic's source isn't.</summary>
    ViewOnly,

    /// <summary>Only its bitmaps may be copied; the outlines, which are what a comic needs, may not.</summary>
    BitmapOnly
}

/// <summary>One font file to keep with a comic: its bytes under the name it gets in the comic's <c>fonts/&lt;family&gt;/</c> folder.</summary>
public sealed record FontFile(string FileName, byte[] Data);

/// <summary>A family as installed on this computer: its files (none when they can't be read, or are too big to carry around) and whether its maker allows them to be copied - the strictest answer among them.</summary>
public sealed record InstalledFont(IReadOnlyList<FontFile> Files, FontEmbedding Permission);

/// <summary>
/// Font files, as far as carrying them along with a comic goes (docs/lettering-fonts.md §3):
/// the faces in a file, whether its maker allows a copy (<see cref="Permission"/>), and the
/// files behind a family installed on this computer (<see cref="Installed"/>). SkiaSharp only.
/// </summary>
public static class FontFiles
{
    /// <summary>No font file is this big; one that claims to be isn't copied or read (a CJK collection of every weight can pass 100 MB).</summary>
    public const int MaxFileBytes = 32 * 1024 * 1024;

    private const int MaxFacesPerFile = 64;
    private static readonly uint Os2 = Tag("OS/2");

    /// <summary>Every face in a font file's bytes - one for a .ttf/.otf, several for a .ttc collection; none when the bytes aren't a font.</summary>
    public static IReadOnlyList<SKTypeface> Faces(byte[] data)
    {
        var faces = new List<SKTypeface>();
        if (data.Length is < 12 or > MaxFileBytes)
            return faces;
        var count = IsCollection(data) ? Math.Clamp((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8)), 1, MaxFacesPerFile) : 1;
        for (var index = 0; index < count; index++)
        {
            SKTypeface? face;
            try
            {
                face = SKTypeface.FromData(SKData.CreateCopy(data), index);
            }
            catch (Exception)
            {
                face = null; // not a font Skia can make sense of
            }
            if (face is null)
                break;
            faces.Add(face);
        }
        return faces;
    }

    /// <summary>
    /// Whether <paramref name="face"/>'s maker allows its file to be kept with a comic. The
    /// least restrictive of the permissions it sets counts, as the OpenType specification
    /// says for fonts that set several; a font that says nothing (no OS/2 table) is allowed.
    /// </summary>
    public static FontEmbedding Permission(SKTypeface face)
    {
        if (!face.TryGetTableData(Os2, out var table) || table.Length < 10)
            return FontEmbedding.Allowed;
        return Permission(BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(8)));
    }

    /// <summary>The same, of an OS/2 <c>fsType</c> value.</summary>
    public static FontEmbedding Permission(ushort fsType)
    {
        const int restricted = 0x0002, previewAndPrint = 0x0004, editable = 0x0008, bitmapOnly = 0x0200;
        if ((fsType & bitmapOnly) != 0)
            return FontEmbedding.BitmapOnly;
        if ((fsType & (restricted | previewAndPrint | editable)) == 0 || (fsType & editable) != 0)
            return FontEmbedding.Allowed;
        return (fsType & previewAndPrint) != 0 ? FontEmbedding.ViewOnly : FontEmbedding.Restricted;
    }

    /// <summary>
    /// The files behind <paramref name="family"/> as installed on this computer - its regular,
    /// bold, italic and bold italic, each file once - and whether they may be copied. Null
    /// when the family isn't installed.
    /// </summary>
    public static InstalledFont? Installed(string family)
    {
        if (!Lettering.IsInstalled(family))
            return null;

        var files = new List<FontFile>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var permission = FontEmbedding.Allowed;
        foreach (var (bold, italic) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var style = new SKFontStyle(bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
                italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
            var face = SKFontManager.Default.MatchFamily(family, style); // not disposed: SkiaSharp hands out the one object for a face, and Lettering draws with it
            if (face is null)
                continue;
            if (Permission(face) is var p && p > permission)
                permission = p;
            if (Read(face) is not { } data)
                return new InstalledFont([], permission);
            if (!seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))))
                continue; // a family without a bold of its own gives its regular again

            var name = $"{SafeName(family)}-{StyleName(face.FontStyle)}";
            for (var n = 2; !names.Add(name); n++)
                name = $"{SafeName(family)}-{StyleName(face.FontStyle)}-{n}";
            files.Add(new FontFile(name + Extension(data), data));
        }
        return new InstalledFont(files, permission);
    }

    /// <summary><paramref name="family"/> as a folder or file name: itself, but for the few characters a file system won't take.</summary>
    public static string SafeName(string family)
    {
        var invalid = "<>:\"/\\|?*";
        var name = new string(family.Trim().Select(c => c < ' ' || invalid.Contains(c) ? '_' : c).ToArray()).TrimEnd('.', ' ');
        return name.Length > 0 ? name : "font";
    }

    private static byte[]? Read(SKTypeface face)
    {
        try
        {
            using var stream = face.OpenStream(out _);
            if (stream is null || stream.Length is <= 0 or > MaxFileBytes)
                return null;
            var data = new byte[stream.Length];
            return stream.Read(data, data.Length) == data.Length ? data : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string StyleName(SKFontStyle style)
    {
        var bold = style.Weight >= (int)SKFontStyleWeight.SemiBold;
        var italic = style.Slant != SKFontStyleSlant.Upright;
        return bold && italic ? "BoldItalic" : bold ? "Bold" : italic ? "Italic" : "Regular";
    }

    private static bool IsCollection(byte[] data) => data.AsSpan(0, 4).SequenceEqual("ttcf"u8);

    private static string Extension(byte[] data) =>
        IsCollection(data) ? ".ttc" : data.AsSpan(0, 4).SequenceEqual("OTTO"u8) ? ".otf" : ".ttf";

    private static uint Tag(string name) => (uint)(name[0] << 24 | name[1] << 16 | name[2] << 8 | name[3]);
}
