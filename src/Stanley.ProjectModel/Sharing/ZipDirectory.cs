using System.Buffers.Binary;

namespace Stanley.ProjectModel.Sharing;

/// <summary>
/// Counts a zip's entries before <see cref="System.IO.Compression.ZipArchive"/> gets it: that
/// makes an object for every one it comes across, and a file within the size limit has room
/// for millions.
/// </summary>
internal static class ZipDirectory
{
    private const uint EndSignature = 0x06054b50;
    private const uint EntrySignature = 0x02014b50;
    private const int EndLength = 22;
    private const int EntryLength = 46;

    public static void Check(ReadOnlySpan<byte> file, int maxEntries)
    {
        // The last one in the file, wherever it is, as ZipArchive looks for it.
        var end = file.Length - EndLength;
        var lowest = Math.Max(0, end - ushort.MaxValue);
        while (end >= lowest && BinaryPrimitives.ReadUInt32LittleEndian(file[end..]) != EndSignature)
            end--;
        if (end < lowest)
            throw ShareFileException.Damaged("not a zip");

        var said = BinaryPrimitives.ReadUInt16LittleEndian(file[(end + 10)..]);
        var start = BinaryPrimitives.ReadUInt32LittleEndian(file[(end + 16)..]);
        if (said == ushort.MaxValue || start == uint.MaxValue || BinaryPrimitives.ReadUInt32LittleEndian(file[(end + 12)..]) == uint.MaxValue)
            throw ShareFileException.Damaged("zip64"); // never needed within the limits
        long at = start;
        var count = 0;
        while (at + EntryLength <= file.Length && BinaryPrimitives.ReadUInt32LittleEndian(file[(int)at..]) == EntrySignature)
        {
            if (++count > maxEntries)
                throw ShareFileException.Damaged("too many entries");
            var entry = file.Slice((int)at, EntryLength);
            at += EntryLength + BinaryPrimitives.ReadUInt16LittleEndian(entry[28..]) + BinaryPrimitives.ReadUInt16LittleEndian(entry[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(entry[32..]);
        }
        if (count != said)
            throw ShareFileException.Damaged("zip that miscounts its entries");
    }
}

/// <summary>The checksum a zip keeps of each entry.</summary>
internal static class Crc32
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    public static uint Of(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var b in bytes)
            crc = Table[(byte)(crc ^ b)] ^ (crc >> 8);
        return ~crc;
    }
}
