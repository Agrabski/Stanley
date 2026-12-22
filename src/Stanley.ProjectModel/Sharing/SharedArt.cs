using System.Buffers.Binary;
using Stanley.ProjectModel.Characters;

namespace Stanley.ProjectModel.Sharing;

/// <summary>Pictures that go to, or come from, someone else: what kind they really are, and what's taken out of them.</summary>
public static class SharedArt
{
    /// <summary>
    /// The picture without what cameras and programs write in beside it: where and when it was
    /// taken, by whom, thumbnails, comments, anything after its end. A photo's "this way up" is
    /// kept, or it would turn on its side. Its pixels aren't touched, and a picture with nothing
    /// to take out - or one that can't be followed - is returned as it is.
    /// </summary>
    public static ArtFile Clean(ArtFile file)
    {
        if (file.IsSvg)
            return SharedSvg.Clean(file);
        if (file.Bytes is not { } bytes)
            return file;
        var clean = KindOf(bytes) switch
        {
            "png" => CleanPng(bytes),
            "jpg" => CleanJpeg(bytes),
            "webp" => CleanWebp(bytes),
            _ => null
        };
        return clean is null || clean.AsSpan().SequenceEqual(bytes) ? file : ArtFile.Png(clean);
    }

    /// <summary>What a picture is by its first bytes, whatever it's called; null for anything Stanley doesn't take.</summary>
    public static string? KindOf(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(PngSignature) ? "png"
        : bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "jpg"
        : bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8) ? "gif"
        : bytes.StartsWith("BM"u8) ? "bmp"
        : bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8) ? "webp"
        : null;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static byte[]? CleanPng(byte[] bytes)
    {
        using var output = new MemoryStream(bytes.Length);
        output.Write(PngSignature);
        for (var at = 8; at + 12 <= bytes.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
            if (length > bytes.Length - at - 12)
                return null;
            var type = System.Text.Encoding.Latin1.GetString(bytes, at + 4, 4);
            var next = at + 12 + (int)length;
            if (type is not ("tEXt" or "zTXt" or "iTXt" or "tIME" or "eXIf"))
                output.Write(bytes, at, next - at);
            if (type == "IEND")
                return output.ToArray();
            at = next;
        }
        return null;
    }

    private static byte[]? CleanJpeg(byte[] bytes)
    {
        using var output = new MemoryStream(bytes.Length);
        output.Write(bytes, 0, 2);
        var at = 2;
        while (at + 2 <= bytes.Length)
        {
            if (bytes[at] != 0xFF)
                return null;
            var marker = bytes[at + 1];
            if (marker == 0xFF)
            {
                at++; // padding
                continue;
            }
            if (marker == 0xD9)
            {
                output.Write(bytes, at, 2);
                return output.ToArray();
            }
            if (at + 4 > bytes.Length)
                return null;
            var end = at + 2 + BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at + 2));
            if (end < at + 4 || end > bytes.Length)
                return null;
            var body = bytes.AsSpan(at + 4, end - at - 4);
            if (marker == 0xE1)
            {
                if (body.StartsWith("Exif\0\0"u8) && OrientationOf(body[6..]) is > 1 and var turned)
                {
                    ReadOnlySpan<byte> head = [0xFF, 0xE1, 0, 34];
                    output.Write(head);
                    output.Write("Exif\0\0"u8);
                    output.Write(OnlyOrientation(turned));
                }
            }
            // Colour profiles and what the decoder needs stay; other programs' blocks, and comments, go.
            else if (marker is not (>= 0xE2 and <= 0xEF or 0xFE) || marker == 0xEE && body.StartsWith("Adobe"u8) || marker == 0xE2 && body.StartsWith("ICC_PROFILE\0"u8))
                output.Write(bytes, at, end - at);
            at = end;
            if (marker != 0xDA)
                continue;
            // The picture itself, up to the next marker that isn't part of it.
            var start = at;
            while (at + 1 < bytes.Length && (bytes[at] != 0xFF || bytes[at + 1] is 0 or >= 0xD0 and <= 0xD7))
                at++;
            if (at + 1 >= bytes.Length)
                return null;
            output.Write(bytes, start, at - start);
        }
        return null;
    }

    private static byte[]? CleanWebp(byte[] bytes)
    {
        using var output = new MemoryStream(bytes.Length);
        output.Write(bytes, 0, 12);
        var turned = 0;
        for (var at = 12; at + 8 <= bytes.Length;)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4));
            var padded = (long)length + (length & 1);
            if (length > bytes.Length - at - 8)
                return null;
            var type = System.Text.Encoding.Latin1.GetString(bytes, at, 4);
            var next = (int)Math.Min(at + 8 + padded, bytes.Length);
            if (type == "EXIF")
            {
                var exif = bytes.AsSpan(at + 8, (int)length);
                turned = OrientationOf(exif.StartsWith("Exif\0\0"u8) ? exif[6..] : exif);
            }
            else if (type is "VP8 " or "VP8L" or "VP8X" or "ALPH" or "ANIM" or "ANMF" or "ICCP")
                output.Write(bytes, at, next - at);
            at = next;
        }
        if (turned > 1)
        {
            output.Write("EXIF"u8);
            output.Write([26, 0, 0, 0]);
            output.Write(OnlyOrientation(turned));
        }
        var clean = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(clean.AsSpan(4), (uint)(clean.Length - 8));
        if (clean.Length > 20 && clean.AsSpan(12).StartsWith("VP8X"u8))
            clean[20] = (byte)(clean[20] & ~0x0C | (turned > 1 ? 0x08 : 0)); // which of EXIF and XMP follow
        return clean;
    }

    /// <summary>EXIF's "this way up", 1 to 8, or 0 if it doesn't say.</summary>
    private static int OrientationOf(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8)
            return 0;
        var little = tiff[0] == 'I';
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        ushort U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        var directory = U32(tiff[4..]);
        if (directory > tiff.Length - 2)
            return 0;
        var count = U16(tiff[(int)directory..]);
        for (var i = 0; i < count; i++)
        {
            var at = (int)directory + 2 + 12 * i;
            if (at + 12 > tiff.Length)
                return 0;
            if (U16(tiff[at..]) == 0x0112)
                return U16(tiff[(at + 8)..]) is >= 1 and <= 8 and var value ? value : 0;
        }
        return 0;
    }

    /// <summary>26 bytes of EXIF that say nothing but which way up the picture goes.</summary>
    private static byte[] OnlyOrientation(int orientation) =>
        [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, 0, 0, 0, 0];
}
