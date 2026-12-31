using System.Text;
using LibreOfficeKit;

namespace LibreOfficeTest;

[TestClass]
public class WindowsOfficeCliTests
{
    private static readonly string InstallPath = @"C:\Program Files\LibreOffice\program";

    [TestMethod]
    public void ConvertsExcelAndPowerPointWithPrivateProfilesAndQuotedFilter()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Path.Combine(InstallPath, "soffice.com")))
            Assert.Inconclusive("A Windows LibreOffice installation is required.");

        string root = Directory.CreateTempSubdirectory("lok_cli_").FullName;
        string profiles = Path.Combine(root, "profiles # é");
        Directory.CreateDirectory(profiles);
        string marker = Path.Combine(profiles, "other-task.txt");
        File.WriteAllText(marker, "keep");
        try
        {
            string output = Path.Combine(root, "renamed output.pdf");
            string excel = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A XLSX excel document without embedded files.xlsx");
            string powerpoint = Path.Combine(AppContext.BaseDirectory, "TestFiles", "A PPTX PowerPoint document without embedded files.pptx");
            File.WriteAllText(output, "old output");
            string workspace = Path.Combine(profiles, "known-workspace");
            WindowsOfficeCli.Convert(InstallPath, profiles, excel, output, "{\"EncryptFile\":{\"type\":\"boolean\",\"value\":\"true\"},\"DocumentOpenPassword\":{\"type\":\"string\",\"value\":\"pass\\\"word\"}}", workspace);
            Assert.IsFalse(Directory.Exists(workspace));
            byte[] encryptedPdf = File.ReadAllBytes(output);
            Assert.IsTrue(Encoding.ASCII.GetString(encryptedPdf).Contains("/Encrypt"));
            WindowsOfficeCli.Convert(InstallPath, profiles, powerpoint, output, null);
            Assert.IsTrue(Encoding.ASCII.GetString(File.ReadAllBytes(output), 0, 5) == "%PDF-");
            Assert.AreEqual("keep", File.ReadAllText(marker));
            Assert.AreEqual(1, Directory.GetFileSystemEntries(profiles).Length);
            Assert.AreEqual(0, Directory.GetFiles(root, ".LibreOfficeCli-*.tmp").Length);
        }
        finally { Directory.Delete(root, true); }
    }

    [TestMethod]
    public void RejectsInvalidInputAndPreservesOutputOnConversionFailure()
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(Path.Combine(InstallPath, "soffice.com")))
            Assert.Inconclusive("A Windows LibreOffice installation is required.");

        string root = Directory.CreateTempSubdirectory("lok_cli_failure_").FullName;
        try
        {
            string input = Path.Combine(root, "broken.xlsx");
            string output = Path.Combine(root, "output.pdf");
            File.WriteAllText(input, "not an Excel document");
            File.WriteAllText(output, "keep output");
            Assert.ThrowsExactly<ArgumentException>(() => WindowsOfficeCli.Convert(InstallPath, root, input, output, "[\"secret\"]"));
            Assert.ThrowsExactly<NotSupportedException>(() => WindowsOfficeCli.Convert(InstallPath, root, Path.ChangeExtension(input, ".docx"), output, null));
            Assert.ThrowsExactly<ArgumentException>(() => WindowsOfficeCli.Convert(InstallPath, root, input, output, null, root));
            string occupied = Path.Combine(root, "occupied");
            Directory.CreateDirectory(occupied);
            File.WriteAllText(Path.Combine(occupied, "keep"), "keep");
            Assert.ThrowsExactly<System.ComponentModel.Win32Exception>(() => WindowsOfficeCli.Convert(InstallPath, root, input, output, null, occupied));
            Assert.IsTrue(File.Exists(Path.Combine(occupied, "keep")));
            Assert.ThrowsExactly<InvalidOperationException>(() => WindowsOfficeCli.Convert(InstallPath, root, input, output, null));
            Assert.AreEqual("keep output", File.ReadAllText(output));
            Assert.AreEqual(0, Directory.GetDirectories(root, "lo-*").Length);
            Assert.AreEqual(0, Directory.GetFiles(root, ".LibreOfficeCli-*.tmp").Length);
        }
        finally { Directory.Delete(root, true); }
    }
}
