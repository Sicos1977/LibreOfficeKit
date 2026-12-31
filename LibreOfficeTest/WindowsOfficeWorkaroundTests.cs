using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using LibreOfficeKit;
using Microsoft.Extensions.Logging;

namespace LibreOfficeTest;

[TestClass]
public class WindowsOfficeWorkaroundTests
{
    [TestMethod]
    [DataRow("test.xlsx", "26.8.0.2", true, false)]
    [DataRow("test.XLSX", "26.8.0.3", true, true)]
    [DataRow("test.xls", "26.8.1.0", true, true)]
    [DataRow("test.ppt", "27.0.0.0", true, true)]
    [DataRow("test.pptx", "26.8.0.3", true, true)]
    [DataRow("test.docx", "26.8.0.3", true, false)]
    [DataRow("test.xlsx", "26.8.0.3", false, false)]
    public void WorkaroundIsLimitedToAffectedVersionsAndFormats(string path, string version, bool windows, bool expected)
    {
        Assert.AreEqual(expected, OfficeDocumentType.RequiresWindowsWorkaround(path, Version.Parse(version), windows));
    }

    [TestMethod]
    public void UnknownWindowsVersionDoesNotSilentlyUseNativeLoading()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => OfficeDocumentType.RequiresWindowsWorkaround("test.xlsx", null, true));
    }

    [TestMethod]
    [DataRow("A XLS excel document without embedded files.xls", ".xls")]
    [DataRow("A XLSX excel document without embedded files.xlsx", ".xlsx")]
    [DataRow("A PPT PowerPoint document without embedded files.ppt", ".ppt")]
    [DataRow("A PPTX PowerPoint document without embedded files.pptx", ".pptx")]
    [DataRow("A DOCX word document without embedded files.docx", null)]
    public void StreamFormatIsDetectedFromContents(string name, string? expected)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestFiles", name);
        Assert.AreEqual(expected, OfficeDocumentType.GetStreamExtension(path));
    }

    [TestMethod]
    [DataRow("A XLSX excel document with password.xlsx")]
    [DataRow("A PPTX PowerPoint document with password.pptx")]
    public void EncryptedOfficeFilesAreReportedAsPasswordProtected(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestFiles", name);
        Assert.ThrowsExactly<LibreOfficeKit.Exceptions.FilePasswordProtectedException>(() => OfficeDocumentType.GetStreamExtension(path));
    }

    [TestMethod]
    [DataRow("A XLSX excel document without embedded files.xlsx")]
    [DataRow("A PPTX PowerPoint document without embedded files.pptx")]
    public async Task StreamConversionProducesPdfOnWindows(string name)
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("This integration test requires Windows.");
        if (Instance.FindInstallPath() == null) Assert.Inconclusive("LibreOffice is not installed.");

        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "LibreOfficeKitWorker", "bin", configuration, "net10.0", "LibreOfficeKitWorker.exe"));
        await using var converter = new Converter(1, 0, TimeSpan.FromMinutes(1), worker);
        await using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "TestFiles", name));
        await using var output = new MemoryStream();
        await converter.ConvertToPdfAsync(input, output, TimeSpan.FromMinutes(1));
        Assert.IsTrue(output.Length > 4);
        CollectionAssert.AreEqual(new byte[] { 0x25, 0x50, 0x44, 0x46 }, output.ToArray().Take(4).ToArray());
    }

    [TestMethod]
    public async Task CancellationCleansTemporaryFilesAndReplacesWorker()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("This integration test requires Windows.");
        var installPath = Instance.FindInstallPath();
        if (installPath == null) Assert.Inconclusive("LibreOffice is not installed.");
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(installPath!, "soffice.exe")).ProductVersion;
        if (!Version.TryParse(version, out var parsedVersion) || parsedVersion < new Version(26, 8, 0, 3))
            Assert.Inconclusive("This integration test requires LibreOffice 26.8.0.3 or later.");

        var root = Directory.CreateTempSubdirectory("lok_cancel_test_").FullName;
        var profiles = Path.Combine(root, "long-profile-test", "profiles");
        Directory.CreateDirectory(profiles);
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "LibreOfficeKitWorker", "bin", configuration, "net10.0", "LibreOfficeKitWorker.exe"));
        var input = Path.Combine(root, "input.xlsx");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "TestFiles", "A XLSX excel document without embedded files.xlsx"), input);
        var output = Path.Combine(root, "output.pdf");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var logger = new CancelOnWorkaroundLogger(cancellation);
        try
        {
            await using var converter = new Converter(1, 0, TimeSpan.FromMinutes(1), worker, logger, userProfilePath: profiles);
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => converter.ConvertToPdfAsync(input, output, TimeSpan.FromMinutes(1), cancellationToken: cancellation.Token));
            Assert.IsTrue(logger.Started);
            Assert.IsFalse(File.Exists(output));
            Assert.AreEqual(0, Directory.GetDirectories(profiles, "lo-*").Length);
            Assert.AreEqual(0, Directory.GetFiles(root, ".LibreOfficeCli-*.tmp").Length);
            await converter.ConvertToPdfAsync(input, output, TimeSpan.FromMinutes(1));
            Assert.IsTrue(File.Exists(output));
        }
        finally
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    Directory.Delete(root, true);
                    break;
                }
                catch (IOException) when (attempt < 20)
                {
                    await Task.Delay(100);
                }
            }
        }
    }

    private sealed class CancelOnWorkaroundLogger(CancellationTokenSource cancellation) : ILogger
    {
        private volatile bool _started;
        public bool Started => _started;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).Contains("Windows LibreOffice command-line process started", StringComparison.Ordinal))
            {
                _started = true;
                cancellation.Cancel();
            }
        }
    }

    [TestMethod]
    public async Task CliConversionHonorsPdfOptions()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("This integration test requires Windows.");
        var installPath = Instance.FindInstallPath();
        if (installPath == null) Assert.Inconclusive("LibreOffice is not installed.");
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(installPath!, "soffice.exe")).ProductVersion;
        if (!Version.TryParse(version, out var parsedVersion) || parsedVersion < new Version(26, 8, 0, 3))
            Assert.Inconclusive("This integration test requires LibreOffice 26.8.0.3 or later.");

        var root = Directory.CreateTempSubdirectory("lok_pdf_options_").FullName;
        var input = Path.Combine(root, "input.xlsx");
        var allPages = Path.Combine(root, "all.pdf");
        var selectedPages = Path.Combine(root, "selected.pdf");
        var protectedPdf = Path.Combine(root, "protected.pdf");
        const string password = "synthetic,\"pass";
        try
        {
            using (var document = SpreadsheetDocument.Create(input, SpreadsheetDocumentType.Workbook))
            {
                var workbook = document.AddWorkbookPart();
                workbook.Workbook = new Workbook();
                var sheets = workbook.Workbook.AppendChild(new Sheets());
                foreach (var (index, text) in new[] { (1U, "FIRSTPAGE"), (2U, "SECONDPAGE") })
                {
                    var sheet = workbook.AddNewPart<WorksheetPart>();
                    sheet.Worksheet = new Worksheet(new SheetData(new Row(new Cell(new CellValue(text)) { DataType = CellValues.String })));
                    sheets.Append(new Sheet { Id = workbook.GetIdOfPart(sheet), SheetId = index, Name = "Sheet" + index });
                }
                workbook.Workbook.Save();
            }

            var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
            var worker = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "LibreOfficeKitWorker", "bin", configuration, "net10.0", "LibreOfficeKitWorker.exe"));
            await using var converter = new Converter(1, 0, TimeSpan.FromMinutes(1), worker);
            await converter.ConvertToPdfAsync(input, allPages, TimeSpan.FromMinutes(1));
            await converter.ConvertToPdfAsync(input, selectedPages, TimeSpan.FromMinutes(1), new PdfOptions { PageRange = "2" });
            await converter.ConvertToPdfAsync(input, protectedPdf, TimeSpan.FromMinutes(1), new PdfOptions { EncryptionPassword = password, Watermark = "DRAFTTEST" });
            using var all = UglyToad.PdfPig.PdfDocument.Open(allPages);
            using var selected = UglyToad.PdfPig.PdfDocument.Open(selectedPages);
            using var encrypted = UglyToad.PdfPig.PdfDocument.Open(protectedPdf, new UglyToad.PdfPig.ParsingOptions { Password = password });
            Assert.AreEqual(2, all.NumberOfPages);
            Assert.AreEqual(1, selected.NumberOfPages);
            Assert.AreEqual(2, encrypted.NumberOfPages);
            StringAssert.Contains(selected.GetPage(1).Text, "SECONDPAGE");
            StringAssert.Contains(encrypted.GetPage(1).Text, "DRAFTTEST");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [TestMethod]
    public void CliFilterOptionsPreserveCommasAndTypes()
    {
        var options = new PdfOptions { PageRange = "1,3-4", Watermark = "a,b", Quality = 75, SinglePageSheets = true };
        using var json = JsonDocument.Parse(options.ToCliFilterOptions());
        var root = json.RootElement;
        Assert.AreEqual("1,3-4", root.GetProperty("PageRange").GetProperty("value").GetString());
        Assert.AreEqual("a,b", root.GetProperty("TiledWatermark").GetProperty("value").GetString());
        Assert.AreEqual("long", root.GetProperty("Quality").GetProperty("type").GetString());
        Assert.AreEqual("75", root.GetProperty("Quality").GetProperty("value").GetString());
        Assert.AreEqual("boolean", root.GetProperty("SinglePageSheets").GetProperty("type").GetString());
        Assert.AreEqual("true", root.GetProperty("SinglePageSheets").GetProperty("value").GetString());
    }
}
