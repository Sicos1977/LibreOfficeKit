using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using LibreOfficeKit;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibreOfficeTest;

[TestClass]
public class WordPreprocessingTests
{
    #region PrepareWordFields_DocxUsesTemporaryCopyAndIsOptIn
    /// <summary>Verifies DOCX preprocessing uses a copy and is disabled by default.</summary>
    [TestMethod]
    public void PrepareWordFields_DocxUsesTemporaryCopyAndIsOptIn()
    {
        Assert.IsFalse(new PdfOptions().FlattenWordFields);
        var input = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A DOCX word document without embedded files.docx");
        var before = File.ReadAllBytes(input);
        string? temporaryDirectory = null;
        try
        {
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreNotEqual(input, result);
            Assert.IsNotNull(temporaryDirectory);
            Assert.IsTrue(File.Exists(result));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
        }
    }
    #endregion

    #region PrepareWordFields_UncachedFieldFallsBack
    /// <summary>Verifies a DOCX field without a cached result falls back to the unchanged input.</summary>
    [TestMethod]
    public void PrepareWordFields_UncachedFieldFallsBack()
    {
        var input = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.docx");
        string? temporaryDirectory = null;
        try
        {
            using (var document = WordprocessingDocument.Create(input, WordprocessingDocumentType.Document))
            {
                var main = document.AddMainDocumentPart();
                main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(new Paragraph(
                    new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }),
                    new Run(new FieldCode(" =SUM(ABOVE) ")),
                    new Run(new FieldChar { FieldCharType = FieldCharValues.End }))));
            }
            var before = File.ReadAllBytes(input);
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreEqual(input, result);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
            File.Delete(input);
        }
    }
    #endregion

    #region PrepareWordFields_BinaryDocUsesTemporaryCopy
    /// <summary>Verifies binary DOC preprocessing leaves the original unchanged.</summary>
    [TestMethod]
    public void PrepareWordFields_BinaryDocUsesTemporaryCopy()
    {
        var input = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A DOC word document without embedded files.doc");
        var before = File.ReadAllBytes(input);
        string? temporaryDirectory = null;
        try
        {
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreNotEqual(input, result);
            Assert.IsNotNull(temporaryDirectory);
            Assert.IsTrue(File.Exists(result));
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
        }
    }
    #endregion

    #region PrepareWordFields_EncryptedDocFallsBackWithoutModifyingOriginal
    /// <summary>Verifies encrypted binary DOC files fall back without modification.</summary>
    [TestMethod]
    public void PrepareWordFields_EncryptedDocFallsBackWithoutModifyingOriginal()
    {
        var input = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A DOC word document with password.doc");
        var before = File.ReadAllBytes(input);
        string? temporaryDirectory = null;
        try
        {
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreEqual(input, result);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
        }
    }
    #endregion

    #region PrepareWordFields_OtherZipFormatFallsBackWithoutModifyingOriginal
    /// <summary>Verifies a spreadsheet package falls back without modification.</summary>
    [TestMethod]
    public void PrepareWordFields_OtherZipFormatFallsBackWithoutModifyingOriginal()
    {
        var input = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A XLSX excel document without embedded files.xlsx");
        var before = File.ReadAllBytes(input);
        string? temporaryDirectory = null;
        try
        {
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreEqual(input, result);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
        }
    }
    #endregion

    #region PrepareWordFields_OtherOleFormatFallsBackWithoutModifyingOriginal
    /// <summary>Verifies non-Word compound files fall back without modification.</summary>
    [TestMethod]
    public void PrepareWordFields_OtherOleFormatFallsBackWithoutModifyingOriginal()
    {
        var input = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A XLS excel document without embedded files.xls");
        var before = File.ReadAllBytes(input);
        string? temporaryDirectory = null;
        try
        {
            var result = Converter.PrepareWordFields(input, NullLogger.Instance, out temporaryDirectory);
            Assert.AreEqual(input, result);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(input));
        }
        finally
        {
            if (temporaryDirectory != null) Directory.Delete(temporaryDirectory, true);
        }
    }
    #endregion
}
