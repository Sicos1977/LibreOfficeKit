using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using LibreOfficeKit;

namespace LibreOfficeTest;

[TestClass]
public class WordFieldFlattenerTests
{
    #region Marker
    /// <summary>Creates a run containing a field marker.</summary>
    private static Run Marker(FieldCharValues type) => new(new FieldChar { FieldCharType = type });
    #endregion

    #region Instruction
    /// <summary>Creates a run containing a field instruction.</summary>
    private static Run Instruction(string instruction) => new(new FieldCode(instruction) { Space = SpaceProcessingModeValues.Preserve });
    #endregion

    #region TextRun
    /// <summary>Creates a bold text run.</summary>
    private static Run TextRun(string value) => new(new RunProperties(new Bold()), new Text(value));
    #endregion

    #region Flatten_PreservesCachedResultsAndPageFieldsAcrossStories
    /// <summary>Verifies field results, formatting, and dynamic page fields across document stories.</summary>
    [TestMethod]
    public void Flatten_PreservesCachedResultsAndPageFieldsAcrossStories()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.docx");
        try
        {
            using (var document = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document))
            {
                var main = document.AddMainDocumentPart();
                main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(
                    new Paragraph(
                        Marker(FieldCharValues.Begin), Instruction(" IF "),
                        Marker(FieldCharValues.Begin), Instruction(" =SUM(ABOVE) "), Marker(FieldCharValues.Separate), TextRun("inner"), Marker(FieldCharValues.End),
                        Marker(FieldCharValues.Separate), TextRun("cached result"), Marker(FieldCharValues.End),
                        Marker(FieldCharValues.Begin), Instruction(" PAGE "), Marker(FieldCharValues.Separate), TextRun("1"), Marker(FieldCharValues.End))));
                var header = main.AddNewPart<HeaderPart>();
                header.Header = new Header(new Paragraph(new SimpleField(TextRun("header value")) { Instruction = " =1+1 " }));
                var footer = main.AddNewPart<FooterPart>();
                footer.Footer = new Footer(new Paragraph(
                    new SimpleField(TextRun("2")) { Instruction = " NUMPAGES " },
                    new SimpleField(TextRun("3")) { Instruction = " SECTIONPAGES " }));
                var footnotes = main.AddNewPart<FootnotesPart>();
                footnotes.Footnotes = new Footnotes(new Footnote(new Paragraph(new SimpleField(TextRun("footnote value")) { Instruction = " =3 " })) { Id = 1 });
                var endnotes = main.AddNewPart<EndnotesPart>();
                endnotes.Endnotes = new Endnotes(new Endnote(new Paragraph(new SimpleField(TextRun("endnote value")) { Instruction = " =4 " })) { Id = 1 });
            }

            WordFieldFlattener.Flatten(path);

            using var result = WordprocessingDocument.Open(path, false);
            var part = result.MainDocumentPart!;
            var body = part.Document!.Body!;
            Assert.AreEqual("cached result1", string.Concat(body.Descendants<Text>().Select(t => t.Text)));
            Assert.AreEqual(3, body.Descendants<FieldChar>().Count());
            Assert.AreEqual(" PAGE ", body.Descendants<FieldCode>().Single().Text);
            Assert.IsNotNull(body.Descendants<Run>().Single(r => r.InnerText == "cached result").RunProperties?.Bold);
            Assert.AreEqual("header value", part.HeaderParts.Single().Header!.InnerText);
            Assert.AreEqual(0, part.HeaderParts.Single().Header!.Descendants<SimpleField>().Count());
            Assert.AreEqual(2, part.FooterParts.Single().Footer!.Descendants<SimpleField>().Count());
            Assert.AreEqual("footnote value", part.FootnotesPart!.Footnotes!.InnerText);
            Assert.AreEqual("endnote value", part.EndnotesPart!.Endnotes!.InnerText);
        }
        finally
        {
            File.Delete(path);
        }
    }
    #endregion

    #region Flatten_PreservesSavedFormulaResultInLibreOfficePdf
    /// <summary>Verifies that LibreOffice exports the saved formula result to PDF.</summary>
    [TestMethod]
    public void Flatten_PreservesSavedFormulaResultInLibreOfficePdf()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"lok_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var input = Path.Combine(directory, "original.docx");
        var copy = Path.Combine(directory, "formula.docx");
        var output = Path.Combine(directory, "formula.pdf");
        try
        {
            using (var document = WordprocessingDocument.Create(input, WordprocessingDocumentType.Document))
            {
                var main = document.AddMainDocumentPart();
                main.Document = new DocumentFormat.OpenXml.Wordprocessing.Document(new Body(
                    new Table(new TableProperties(new TableWidth { Width = "0", Type = TableWidthUnitValues.Auto }),
                        new TableGrid(new GridColumn { Width = "3000" }),
                        new TableRow(new TableCell(new Paragraph(new Run(new Text("2"))))),
                        new TableRow(new TableCell(new Paragraph(
                            Marker(FieldCharValues.Begin), Instruction(" =SUM(ABOVE) "), Marker(FieldCharValues.Separate),
                            TextRun("987654321"), Marker(FieldCharValues.End)))))));
            }
            var original = File.ReadAllBytes(input);
            File.Copy(input, copy);
            WordFieldFlattener.Flatten(copy);

            var installPath = Instance.FindInstallPath() ?? throw new InvalidOperationException("LibreOffice is not installed.");
            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(installPath, OperatingSystem.IsWindows() ? "soffice.com" : "soffice"));
            start.ArgumentList.Add("-env:UserInstallation=" + new Uri(Path.Combine(directory, "profile")).AbsoluteUri);
            start.ArgumentList.Add("--headless");
            start.ArgumentList.Add("--convert-to");
            start.ArgumentList.Add("pdf");
            start.ArgumentList.Add("--outdir");
            start.ArgumentList.Add(directory);
            start.ArgumentList.Add(copy);
            start.UseShellExecute = false;
            using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start LibreOffice.");
            Assert.IsTrue(process.WaitForExit(30000), "LibreOffice did not exit within 30 seconds.");
            Assert.AreEqual(0, process.ExitCode);
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
            StringAssert.Contains(string.Concat(pdf.GetPages().Select(p => p.Text)), "987654321");

            start.ArgumentList[start.ArgumentList.Count - 1] = input;
            using var baseline = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start LibreOffice.");
            Assert.IsTrue(baseline.WaitForExit(30000), "LibreOffice did not exit within 30 seconds.");
            Assert.AreEqual(0, baseline.ExitCode);
            using var baselinePdf = UglyToad.PdfPig.PdfDocument.Open(Path.Combine(directory, "original.pdf"));
            Assert.IsFalse(string.Concat(baselinePdf.GetPages().Select(p => p.Text)).Contains("987654321"));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(input));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
    #endregion
}
