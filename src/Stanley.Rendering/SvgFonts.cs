using System.Buffers.Binary;
using System.Text;
using VectSharp;

namespace Stanley.Rendering;

/// <summary>
/// The fonts VectSharp may use for an SVG's text: its own, and one embedded in the drawing if
/// reading it can't hang or crash (docs/sticker-system.md §6.5). By itself it takes any
/// <c>font-family</c> for a file to open, wherever that is, and follows a font's glyphs built
/// from other glyphs for ever if they're built from themselves. A font that isn't let in is one
/// it couldn't read: the text comes out in a standard one or not at all, as with any missing font.
/// </summary>
internal sealed class SvgFonts : FontLibrary
{
    private const int MaxReads = 200_000_000;

    private readonly DefaultFontLibrary _own = new();

    public override FontFamily ResolveFontFamily(FontFamily.StandardFontFamilies standardFontFamily) => _own.ResolveFontFamily(standardFontFamily);

    public override FontFamily ResolveFontFamily(string fontFamily)
    {
        if (FontFamily.StandardFamilies.Contains(fontFamily) || FontFamily.StandardFamilies.Contains(fontFamily.Replace(' ', '-')))
            return _own.ResolveFontFamily(fontFamily);
        try
        {
            // The reader writes an embedded font to a temporary file and asks for it by that path.
            if (Path.IsPathFullyQualified(fontFamily) && Path.GetFileName(fontFamily) is var name
                && fontFamily == Path.Combine(Path.GetTempPath(), name) && name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && File.Exists(fontFamily))
            {
                var bytes = File.ReadAllBytes(fontFamily);
                if (IsSound(bytes))
                    return new FontFamily(new CountedStream(bytes));
            }
        }
        catch (Exception)
        {
            // Not a font the reader can make sense of.
        }
        return _own.ResolveFontFamily("\0"); // no file is called that: a family without a font, which VectSharp gives for one it doesn't know
    }

    /// <summary>Lets the font be read over a sensible number of times: its tables can all point at the same place.</summary>
    private sealed class CountedStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        private int _reads;

        public override int ReadByte()
        {
            if (++_reads > MaxReads)
                throw new InvalidDataException("A font without an end.");
            return base.ReadByte();
        }
    }

    // ---------------------------------------------------------------- looking a font over

    private const int MaxGlyphDepth = 32;
    private const int MaxGlyphPoints = 5_000;
    private const long MaxPairs = 10_000_000;

    /// <summary>Whether its tables are in the file, no glyph is built from itself or from too much, and its kerning is of a possible size. Throws if it reads past the end.</summary>
    internal static bool IsSound(ReadOnlySpan<byte> font)
    {
        var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
        for (var i = 0; i < U16(font, 4); i++)
        {
            var entry = font.Slice(12 + 16 * i, 16);
            var (offset, length) = (U32(entry, 8), U32(entry, 12));
            if ((ulong)offset + length > (ulong)font.Length)
                return false;
            tables[Encoding.Latin1.GetString(entry[..4])] = ((int)offset, (int)length);
        }
        var count = U16(font, tables["maxp"].Offset + 4);
        var shortOffsets = U16(font, tables["head"].Offset + 50) == 0;
        var (loca, glyf) = (tables["loca"].Offset, tables["glyf"].Offset);
        var points = new int[count]; // 0 for not looked at yet, -1 for being looked at
        for (var i = 0; i < count; i++)
        {
            if (Points(font, i, 0) < 0)
                return false;
        }
        return !tables.TryGetValue("GPOS", out var gpos) || PairsFit(font, gpos.Offset);

        // One more than the points a glyph is drawn with, those of the glyphs it's built from included; -1 if that's no end of them.
        int Points(ReadOnlySpan<byte> font, int glyph, int depth)
        {
            if (glyph >= count || depth > MaxGlyphDepth)
                return -1;
            if (points[glyph] != 0)
                return points[glyph];
            points[glyph] = -1;
            var (from, to) = shortOffsets ? (2L * U16(font, loca + 2 * glyph), 2L * U16(font, loca + 2 * glyph + 2)) : (U32(font, loca + 4 * glyph), U32(font, loca + 4 * glyph + 4));
            if (from == to)
                return points[glyph] = 1;
            var at = checked((int)(glyf + from));
            var contours = (short)U16(font, at);
            at += 10;
            long all = 1;
            if (contours > 0)
                all += U16(font, at + 2 * (contours - 1)) + 1;
            else if (contours < 0)
            {
                for (var flags = 0x20; (flags & 0x20) != 0;)
                {
                    flags = U16(font, at);
                    var part = Points(font, U16(font, at + 2), depth + 1);
                    if (part < 0)
                        return -1;
                    all += part;
                    if (all > MaxGlyphPoints)
                        return -1;
                    at += 4 + ((flags & 0x1) != 0 ? 4 : 2) + ((flags & 0x8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                }
            }
            return all > MaxGlyphPoints ? -1 : points[glyph] = (int)all;
        }
    }

    /// <summary>Whether the kerning by classes of glyphs isn't a table of billions: one of empty entries takes no room in the file.</summary>
    private static bool PairsFit(ReadOnlySpan<byte> font, int gpos)
    {
        long pairs = 0;
        var lookups = gpos + U16(font, gpos + 8);
        for (var i = 0; i < U16(font, lookups); i++)
        {
            var lookup = lookups + U16(font, lookups + 2 + 2 * i);
            for (var j = 0; j < U16(font, lookup + 4); j++)
            {
                var type = U16(font, lookup);
                var table = lookup + U16(font, lookup + 6 + 2 * j);
                if (type == 9)
                {
                    type = U16(font, table + 2);
                    table = checked((int)(table + U32(font, table + 4)));
                }
                pairs += type == 2 && U16(font, table) == 2 ? 1L + U16(font, table + 12) * (long)U16(font, table + 14)
                    : type == 1 && U16(font, table) == 2 ? 1L + U16(font, table + 6)
                    : 1;
                if (pairs > MaxPairs)
                    return false;
            }
        }
        return true;
    }

    private static int U16(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);

    private static uint U32(ReadOnlySpan<byte> bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
}
