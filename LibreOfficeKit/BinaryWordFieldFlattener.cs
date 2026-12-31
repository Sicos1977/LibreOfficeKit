using System.Buffers.Binary;
using OpenMcdf;

namespace LibreOfficeKit;

internal static class BinaryWordFieldFlattener
{
    /// <summary>The offset of the FIB file-position and length pairs.</summary>
    private const int FibPairs = 154;

    /// <summary>The maximum number of characters processed in one document.</summary>
    private const int MaximumCharacters = 10_000_000;

    private sealed class Field
    {
        /// <summary>The global character position of the field's opening marker.</summary>
        public int Begin { get; set; }

        /// <summary>The global character position of the result separator, or -1 if absent.</summary>
        public int Separator { get; set; } = -1;
    }

    private readonly struct Story(int fibIndex, int start, int length)
    {
        /// <summary>The index of the story's field table in the FIB.</summary>
        public int FibIndex { get; } = fibIndex;

        /// <summary>The story's first global character position.</summary>
        public int Start { get; } = start;

        /// <summary>The length of the story in characters.</summary>
        public int Length { get; } = length;
    }

    #region Flatten
    /// <summary>Flattens supported fields in a binary Word file without changing stream lengths.</summary>
    internal static void Flatten(string fileName)
    {
        using var root = RootStorage.Open(fileName, FileMode.Open, FileAccess.ReadWrite, StorageModeFlags.None);
        using var documentStream = root.OpenStream("WordDocument");
        var document = ReadStream(documentStream);
        if (document.Length < FibPairs || U16(document, 0) != 0xa5ec || U16(document, 2) < 0xc1 ||
            U16(document, 32) != 14 || U16(document, 62) != 22)
            throw new InvalidDataException("Unsupported binary Word file information block.");
        var flags = U16(document, 10);
        if ((flags & 0x8100) != 0) throw new InvalidDataException("Encrypted binary Word files cannot be flattened.");
        var pairs = U16(document, 152);
        if (pairs <= 59 || FibPairs + pairs * 8 > document.Length)
            throw new InvalidDataException("Incomplete binary Word file information block.");

        using var tableStream = root.OpenStream((flags & 0x0200) != 0 ? "1Table" : "0Table");
        var table = ReadStream(tableStream);
        var locations = ReadPieces(document, table);
        var mask = new bool[locations.Length];
        var stories = GetStories(document, locations.Length);
        foreach (var story in stories)
            FlattenStory(story, document, table, locations, mask);

        for (var i = 0; i < mask.Length; i++)
        {
            if (!mask[i]) continue;
            var address = locations[i];
            // NULs are rendered by Writer; these zero-width characters preserve the piece lengths.
            document[address & int.MaxValue] = address < 0 ? (byte)0x0b : (byte)0xad;
            if (address < 0) document[(address & int.MaxValue) + 1] = 0x20;
        }
        documentStream.Position = 0;
        documentStream.Write(document, 0, document.Length);
        tableStream.Position = 0;
        tableStream.Write(table, 0, table.Length);
        root.Flush();
    }
    #endregion

    #region ReadStream
    /// <summary>Reads an entire compound-file stream into memory.</summary>
    private static byte[] ReadStream(Stream stream)
    {
        if (stream.Length > int.MaxValue) throw new InvalidDataException("Word stream is too large.");
        var data = new byte[(int)stream.Length];
        var offset = 0;
        while (offset < data.Length)
        {
            var count = stream.Read(data, offset, data.Length - offset);
            if (count == 0) throw new EndOfStreamException();
            offset += count;
        }
        return data;
    }
    #endregion

    #region ReadPieces
    /// <summary>Maps character positions to compressed or Unicode text locations.</summary>
    private static int[] ReadPieces(byte[] document, byte[] table)
    {
        var clx = I32(document, FibPairs + 33 * 8);
        var length = I32(document, FibPairs + 33 * 8 + 4);
        CheckRange(table, clx, length);
        var end = checked(clx + length);
        var pos = clx;
        while (pos < end && table[pos] == 1)
        {
            CheckRange(table, pos, 3);
            pos = checked(pos + 3 + U16(table, pos + 1));
        }
        if (pos >= end || table[pos++] != 2) throw new InvalidDataException("Missing Word piece table.");
        CheckRange(table, pos, 4);
        var size = I32(table, pos);
        pos += 4;
        if (size < 4 || (size - 4) % 12 != 0 || size > end - pos)
            throw new InvalidDataException("Invalid Word piece table.");
        var count = (size - 4) / 12;
        var total = I32(table, pos + count * 4);
        if (count == 0 || total < 0 || total > MaximumCharacters || I32(table, pos) != 0)
            throw new InvalidDataException("Unsupported Word text length.");
        var result = new int[total];
        for (var i = 0; i < count; i++)
        {
            var first = I32(table, pos + i * 4);
            var last = I32(table, pos + (i + 1) * 4);
            if (first < 0 || last < first || last > total) throw new InvalidDataException("Invalid Word text piece.");
            var fc = U32(table, pos + 4 * (count + 1) + i * 8 + 2);
            var compressed = (fc & 0x40000000) != 0;
            var raw = fc & 0x3fffffff;
            if (compressed && (raw & 1) != 0) throw new InvalidDataException("Invalid compressed Word text offset.");
            var address = checked((int)(compressed ? raw / 2 : raw));
            var bytes = checked((last - first) * (compressed ? 1 : 2));
            CheckRange(document, address, bytes);
            for (var cp = first; cp < last; cp++)
                result[cp] = checked(address + (cp - first) * (compressed ? 1 : 2)) | (compressed ? 0 : int.MinValue);
        }
        return result;
    }
    #endregion

    #region GetStories
    /// <summary>Reads the character ranges and field-table indexes of document stories.</summary>
    private static List<Story> GetStories(byte[] document, int total)
    {
        var lengths = Enumerable.Range(0, 8).Select(i => I32(document, 76 + i * 4)).ToArray();
        if (lengths.Any(n => n < 0)) throw new InvalidDataException("Invalid Word story length.");
        var result = new List<Story>();
        var indexes = new[] { 16, 18, 17, -1, 19, 48, 57, 59 };
        var start = 0;
        for (var i = 0; i < lengths.Length; i++)
        {
            if (lengths[i] > total - start) throw new InvalidDataException("Invalid Word story range.");
            if (indexes[i] >= 0) result.Add(new Story(indexes[i], start, lengths[i]));
            start += lengths[i];
        }
        return result;
    }
    #endregion

    #region FlattenStory
    /// <summary>Marks field instructions for replacement and updates a story's field table.</summary>
    private static void FlattenStory(Story story, byte[] document, byte[] table, int[] locations, bool[] mask)
    {
        var fib = FibPairs + story.FibIndex * 8;
        var offset = I32(document, fib);
        var size = I32(document, fib + 4);
        if (size == 0) return;
        CheckRange(table, offset, size);
        if (size < 4 || (size - 4) % 6 != 0) throw new InvalidDataException("Invalid Word field table.");
        var count = (size - 4) / 6;
        var stack = new Stack<Field>();
        var positions = new int[count + 1];
        var types = new byte[count * 2];
        Buffer.BlockCopy(table, offset + (count + 1) * 4, types, 0, types.Length);
        for (var i = 0; i <= count; i++)
        {
            positions[i] = I32(table, offset + 4 * i);
            if (positions[i] < 0 || positions[i] > story.Length || (i > 0 && positions[i] < positions[i - 1]))
                throw new InvalidDataException("Invalid Word field position.");
        }
        for (var i = 0; i < count; i++)
        {
            var cp = checked(story.Start + positions[i]);
            if (positions[i] >= story.Length) throw new InvalidDataException("Invalid Word field marker.");
            var marker = types[i * 2] & 0x1f;
            if (Character(document, locations[cp]) != marker) throw new InvalidDataException("Word field markers do not match their table.");
            if (marker == 0x13)
                stack.Push(new Field { Begin = cp });
            else if (marker == 0x14)
            {
                if (stack.Count == 0 || stack.Peek().Separator >= 0) throw new InvalidDataException("Invalid Word field separator.");
                stack.Peek().Separator = cp;
            }
            else if (marker == 0x15)
            {
                if (stack.Count == 0) throw new InvalidDataException("Invalid Word field end.");
                var field = stack.Pop();
                var instructionEnd = field.Separator < 0 ? cp : field.Separator;
                var instruction = new char[instructionEnd - field.Begin - 1];
                for (var j = 0; j < instruction.Length; j++) instruction[j] = (char)Character(document, locations[field.Begin + 1 + j]);
                if (!WordFieldFlattener.IsPageField(new string(instruction)))
                {
                    if (field.Separator < 0) throw new InvalidDataException("Word field has no cached result.");
                    for (var j = field.Begin; j <= field.Separator; j++) mask[j] = true;
                    mask[cp] = true;
                }
            }
            else throw new InvalidDataException("Unknown Word field marker.");
        }
        if (stack.Count != 0) throw new InvalidDataException("Unclosed Word field.");
        var retained = Enumerable.Range(0, count).Where(i => !mask[story.Start + positions[i]]).ToArray();
        for (var i = 0; i < retained.Length; i++)
        {
            PutI32(table, offset + 4 * i, positions[retained[i]]);
            table[offset + 4 * (retained.Length + 1) + i * 2] = types[retained[i] * 2];
            table[offset + 4 * (retained.Length + 1) + i * 2 + 1] = types[retained[i] * 2 + 1];
        }
        if (retained.Length > 0) PutI32(table, offset + 4 * retained.Length, positions[count]);
        PutI32(document, fib + 4, retained.Length == 0 ? 0 : 4 + retained.Length * 6);
    }
    #endregion

    #region Character
    /// <summary>Reads a character from a compressed or Unicode piece location.</summary>
    private static int Character(byte[] data, int location) => location < 0 ? U16(data, location & int.MaxValue) : data[location];
    #endregion

    #region U16
    /// <summary>Reads a little-endian unsigned 16-bit value.</summary>
    private static ushort U16(byte[] data, int offset) { CheckRange(data, offset, 2); return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2)); }
    #endregion

    #region U32
    /// <summary>Reads a little-endian unsigned 32-bit value.</summary>
    private static uint U32(byte[] data, int offset) { CheckRange(data, offset, 4); return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4)); }
    #endregion

    #region I32
    /// <summary>Reads a little-endian signed 32-bit value.</summary>
    private static int I32(byte[] data, int offset) { CheckRange(data, offset, 4); return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4)); }
    #endregion

    #region PutI32
    /// <summary>Writes a little-endian signed 32-bit value.</summary>
    private static void PutI32(byte[] data, int offset, int value) { CheckRange(data, offset, 4); BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), value); }
    #endregion

    #region CheckRange
    /// <summary>Validates that a byte range lies within the stream data.</summary>
    private static void CheckRange(byte[] data, int offset, int length)
    {
        if (offset < 0 || length < 0 || offset > data.Length - length) throw new InvalidDataException("Invalid binary Word stream range.");
    }
    #endregion
}
