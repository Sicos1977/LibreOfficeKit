using System.Text;
using LibreOfficeKit;
using OpenMcdf;

namespace LibreOfficeTest;

[TestClass]
public class BinaryWordStructureTests
{
    #region Flatten_PreservesPageFieldsAndOffsetsAcrossCompressedAndUnicodeStories
    /// <summary>Verifies nested fields and page fields across compressed and Unicode stories.</summary>
    [TestMethod]
    public void Flatten_PreservesPageFieldsAndOffsetsAcrossCompressedAndUnicodeStories()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.doc");
        var main = "\x13 IF \x13 =1+1 \x14 2\x15 \x14 result\x15 / \x13 PAGE \x14 7\x15";
        var header = "\x13 =3+4 \x14 seven\x15";
        try
        {
            var document = new byte[2048];
            Put16(document, 0, 0xa5ec);
            Put16(document, 2, 0xc1);
            Put16(document, 32, 14);
            Put16(document, 62, 22);
            Put16(document, 152, 60);
            Put32(document, 76, main.Length);
            Put32(document, 84, header.Length);
            Put32(document, 0x196, 0x12345678);
            Encoding.Latin1.GetBytes(main).CopyTo(document, 1024);
            Encoding.Unicode.GetBytes(header).CopyTo(document, 1400);

            var table = new byte[2048];
            var clxLength = 1 + 4 + 28;
            table[0] = 2;
            Put32(table, 1, 28);
            Put32(table, 5, 0);
            Put32(table, 9, main.Length);
            Put32(table, 13, main.Length + header.Length);
            Put32(table, 19, unchecked((int)(0x40000000u | (1024u * 2))));
            Put32(table, 27, 1400);
            Put32(document, 154 + 33 * 8, 0);
            Put32(document, 158 + 33 * 8, clxLength);
            WriteFieldTable(document, table, 16, 100, main);
            WriteFieldTable(document, table, 17, 200, header);

            using (var root = RootStorage.Create(path))
            {
                using var word = root.CreateStream("WordDocument");
                word.Write(document, 0, document.Length);
                using var tableStream = root.CreateStream("0Table");
                tableStream.Write(table, 0, table.Length);
            }
            BinaryWordFieldFlattener.Flatten(path);
            using var storage = RootStorage.OpenRead(path);
            using var wordStream = storage.OpenStream("WordDocument");
            using var memory = new MemoryStream();
            wordStream.CopyTo(memory);
            var actual = memory.ToArray();
            Assert.AreEqual(document.Length, actual.Length);
            Assert.AreEqual(0x12345678, BitConverter.ToInt32(actual, 0x196));
            Assert.AreEqual(22, BitConverter.ToInt32(actual, 158 + 16 * 8));
            Assert.AreEqual(0, BitConverter.ToInt32(actual, 158 + 17 * 8));
            var finalMain = Encoding.Latin1.GetString(actual, 1024, main.Length);
            StringAssert.Contains(finalMain, "result");
            StringAssert.Contains(finalMain, "\x13 PAGE \x14 7\x15");
            Assert.IsFalse(finalMain.Contains("=1+1"));
            var finalHeader = Encoding.Unicode.GetString(actual, 1400, header.Length * 2);
            StringAssert.Contains(finalHeader, "seven");
            Assert.IsFalse(finalHeader.Contains("=3+4"));
        }
        finally
        {
            File.Delete(path);
        }
    }
    #endregion

    #region WriteFieldTable
    /// <summary>Writes a field table for a synthetic binary Word story.</summary>
    private static void WriteFieldTable(byte[] document, byte[] table, int index, int offset, string story)
    {
        var markers = story.Select((value, position) => (value, position)).Where(x => x.value is '\x13' or '\x14' or '\x15').ToArray();
        Put32(document, 154 + index * 8, offset);
        Put32(document, 158 + index * 8, 4 + 6 * markers.Length);
        for (var i = 0; i < markers.Length; i++)
        {
            Put32(table, offset + i * 4, markers[i].position);
            table[offset + 4 * (markers.Length + 1) + i * 2] = (byte)markers[i].value;
        }
        Put32(table, offset + markers.Length * 4, story.Length);
    }
    #endregion

    #region Put16
    /// <summary>Writes a 16-bit value to a fixture buffer.</summary>
    private static void Put16(byte[] data, int offset, ushort value) => BitConverter.GetBytes(value).CopyTo(data, offset);
    #endregion

    #region Put32
    /// <summary>Writes a 32-bit value to a fixture buffer.</summary>
    private static void Put32(byte[] data, int offset, int value) => BitConverter.GetBytes(value).CopyTo(data, offset);
    #endregion
}
