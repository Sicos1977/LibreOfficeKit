using System.Diagnostics;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using LibreOfficeKit;
using OpenMcdf;

namespace LibreOfficeTest;

[TestClass]
public class BinaryWordFieldFlattenerTests
{
    #region Flatten_PreservesWordStreamLengthAndPageField
    /// <summary>Verifies DOC stream lengths, cached results, page fields, and PDF layout.</summary>
    [TestMethod]
    public void Flatten_PreservesWordStreamLengthAndPageField()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"lok_doc_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var input = Path.Combine(directory, "source.docx");
        var binary = Path.Combine(directory, "source.doc");
        var copy = Path.Combine(directory, "flattened.doc");
        try
        {
            using (var document = WordprocessingDocument.Create(input, WordprocessingDocumentType.Document))
            {
                var main = document.AddMainDocumentPart();
                main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(
                    new Paragraph(new SimpleField(new Run(new Text("99"))) { Instruction = " =2+2 " },
                        new Run(new Text(" page ") { Space = SpaceProcessingModeValues.Preserve }),
                        new SimpleField(new Run(new Text("1"))) { Instruction = " PAGE " } )));
            }
            Convert(input, directory, "doc:MS Word 97");
            Assert.IsTrue(File.Exists(binary));
            var before = ReadWordStream(binary);
            var oldLength = BitConverter.ToInt32(before, 0x11e);
            Assert.IsTrue(oldLength >= 16, $"Expected a field table, got {oldLength}.");
            File.Copy(binary, copy);
            BinaryWordFieldFlattener.Flatten(copy);
            var after = ReadWordStream(copy);
            Assert.AreEqual(before.Length, after.Length);
            var newLength = BitConverter.ToInt32(after, 0x11e);
            Assert.IsTrue(newLength >= 16 && newLength < oldLength, $"Expected only page field to remain: {oldLength} -> {newLength}.");
            Convert(binary, directory, "pdf");
            Convert(copy, directory, "pdf");
            using var originalPdf = UglyToad.PdfPig.PdfDocument.Open(Path.Combine(directory, "source.pdf"));
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(Path.Combine(directory, "flattened.pdf"));
            var text = string.Concat(pdf.GetPages().Select(p => p.Text));
            StringAssert.Contains(text, "99");
            StringAssert.Contains(text, "page");
            var originalPageX = originalPdf.GetPage(1).Letters.First(l => l.Value == "p").BoundingBox.Left;
            var flattenedPageX = pdf.GetPage(1).Letters.First(l => l.Value == "p").BoundingBox.Left;
            Assert.IsTrue(Math.Abs(originalPageX - flattenedPageX) < 1, $"Page label moved: {originalPageX} -> {flattenedPageX}.");
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
    #endregion

    #region ReadWordStream
    /// <summary>Reads the WordDocument stream from a compound file.</summary>
    private static byte[] ReadWordStream(string path)
    {
        using var root = RootStorage.OpenRead(path);
        using var stream = root.OpenStream("WordDocument");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
    #endregion

    #region Convert
    /// <summary>Converts a file using an isolated LibreOffice profile.</summary>
    private static void Convert(string input, string outputDirectory, string format)
    {
        var installPath = Instance.FindInstallPath() ?? throw new InvalidOperationException("LibreOffice is not installed.");
        var start = new ProcessStartInfo(Path.Combine(installPath, OperatingSystem.IsWindows() ? "soffice.com" : "soffice"));
        start.ArgumentList.Add("-env:UserInstallation=" + new Uri(Path.Combine(outputDirectory, "profile")).AbsoluteUri);
        start.ArgumentList.Add("--headless");
        start.ArgumentList.Add("--convert-to");
        start.ArgumentList.Add(format);
        start.ArgumentList.Add("--outdir");
        start.ArgumentList.Add(outputDirectory);
        start.ArgumentList.Add(input);
        start.UseShellExecute = false;
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start LibreOffice.");
        Assert.IsTrue(process.WaitForExit(30000));
        Assert.AreEqual(0, process.ExitCode);
    }
    #endregion
}
