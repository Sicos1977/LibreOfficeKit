using System.IO.Compression;
using OpenMcdf;

namespace LibreOfficeKit;

internal static class OfficeDocumentType
{
    internal static bool RequiresWindowsWorkaround(string path, System.Version? version, bool isWindows)
    {
        if (!isWindows || !IsExcelOrPowerPoint(path)) return false;
        if (version == null) throw new InvalidOperationException("Could not determine the LibreOffice version for the Windows conversion workaround.");
        return version >= new System.Version(26, 8, 0, 3);
    }

    internal static bool IsExcelOrPowerPoint(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() is
            ".xls" or ".xlt" or ".xlsx" or ".xlsm" or ".xltx" or ".xltm" or ".xlsb" or
            ".ppt" or ".pot" or ".pps" or ".pptx" or ".pptm" or ".potx" or ".potm" or ".ppsx" or ".ppsm";
    }

    internal static string? GetStreamExtension(string path)
    {
        using var stream = File.OpenRead(path);
        var signature = new byte[8];
        var read = stream.Read(signature, 0, signature.Length);
        stream.Position = 0;
        if (read >= 4 && signature[0] == 0x50 && signature[1] == 0x4b && signature[2] == 0x03 && signature[3] == 0x04)
        {
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.GetEntry("xl/workbook.xml") != null) return ".xlsx";
            if (archive.GetEntry("xl/workbook.bin") != null) return ".xlsb";
            if (archive.GetEntry("ppt/presentation.xml") != null) return ".pptx";
            return null;
        }

        if (read >= 4 && signature[0] == 0xd0 && signature[1] == 0xcf && signature[2] == 0x11 && signature[3] == 0xe0)
        {
            stream.Dispose();
            using var root = RootStorage.Open(path, FileMode.Open, FileAccess.Read, StorageModeFlags.None);
            if (root.ContainsEntry("EncryptedPackage"))
                throw new Exceptions.FilePasswordProtectedException("The input document is password-protected.");
            if (root.ContainsEntry("Workbook") || root.ContainsEntry("Book")) return ".xls";
            if (root.ContainsEntry("PowerPoint Document")) return ".ppt";
        }
        return null;
    }
}
