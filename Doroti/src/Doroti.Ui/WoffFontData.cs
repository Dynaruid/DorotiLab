using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;

namespace Doroti.Ui;

/// <summary>Reconstructs a standalone OpenType font from a WOFF 1.0 container.</summary>
public static class WoffFontData
{
    public const int MaximumBytes = 30 * 1024 * 1024;
    private const int HeaderSize = 44;
    private const int WoffEntrySize = 20;
    private const int SfntHeaderSize = 12;
    private const int SfntEntrySize = 16;

    public static byte[] Decode(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        uint Read32(int at) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at, 4));
        ushort Read16(int at) => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at, 2));
        if (data.Length is < HeaderSize or > MaximumBytes || !data.AsSpan().StartsWith("wOFF"u8)
            || Read32(8) != data.Length || Read16(14) != 0)
            throw new InvalidDataException("Invalid WOFF header.");

        var count = Read16(12);
        var size = Read32(16);
        var firstInputTable = HeaderSize + count * WoffEntrySize;
        var firstOutputTable = SfntHeaderSize + count * SfntEntrySize;
        if (count is 0 or > 4095 || firstInputTable > data.Length || size > MaximumBytes || size < firstOutputTable)
            throw new InvalidDataException("Invalid WOFF table count/output size.");

        var tables = new Table[count];
        uint previousTag = 0;
        for (var i = 0; i < count; i++)
        {
            var entry = HeaderSize + i * WoffEntrySize;
            var tag = Read32(entry);
            var offset = Read32(entry + 4);
            var compressed = Read32(entry + 8);
            var original = Read32(entry + 12);
            if (tag <= previousTag || offset % 4 != 0 || compressed > original || (compressed == 0 && original != 0)
                || offset < firstInputTable || (ulong)offset + compressed > (ulong)data.Length || original > size)
                throw new InvalidDataException("Invalid WOFF table bounds.");
            tables[i] = new(i, tag, (int)offset, (int)compressed, (int)original, Read32(entry + 16));
            previousTag = tag;
        }

        var result = new byte[size];
        data.AsSpan(4, 4).CopyTo(result);
        void Write16(int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(at), (ushort)value);
        void Write32(int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at), value);
        var selector = BitOperations.Log2(count);
        var searchRange = (1 << selector) * SfntEntrySize;
        Write16(4, count);
        Write16(6, searchRange);
        Write16(8, selector);
        Write16(10, count * SfntEntrySize - searchRange);

        var inputEnd = firstInputTable;
        var output = firstOutputTable;
        // Directory entries are sorted by tag. Keep the original physical table order for the sfnt checksum.
        foreach (var table in tables.OrderBy(table => table.Offset).ThenBy(table => table.CompressedLength))
        {
            var paddedLength = (table.OriginalLength + 3) & ~3;
            if (table.Offset < inputEnd || paddedLength > result.Length - output)
                throw new InvalidDataException("Overlapping WOFF tables or invalid output size.");
            inputEnd = table.Offset + table.CompressedLength;

            var entry = SfntHeaderSize + table.Index * SfntEntrySize;
            Write32(entry, table.Tag);
            Write32(entry + 4, table.Checksum);
            Write32(entry + 8, (uint)output);
            Write32(entry + 12, (uint)table.OriginalLength);
            var target = result.AsSpan(output, table.OriginalLength);
            if (table.CompressedLength == table.OriginalLength)
                data.AsSpan(table.Offset, table.OriginalLength).CopyTo(target);
            else
            {
                using var input = new MemoryStream(data, table.Offset, table.CompressedLength);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                zlib.ReadExactly(target);
                if (zlib.ReadByte() != -1)
                    throw new InvalidDataException("WOFF table exceeds declared output size.");
            }

            uint checksum = 0;
            for (var i = 0; i < paddedLength; i += 4)
            {
                // The head table checksum uses zero for checkSumAdjustment.
                if (table.Tag == 0x68656164 && i == 8) continue;
                checksum = unchecked(checksum + BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(output + i, 4)));
            }
            if (checksum != table.Checksum)
                throw new InvalidDataException("WOFF table checksum mismatch.");
            output += paddedLength;
        }

        if (output != result.Length) throw new InvalidDataException("WOFF output size mismatch.");
        return result;
    }

    private readonly record struct Table(int Index, uint Tag, int Offset, int CompressedLength, int OriginalLength, uint Checksum);
}
