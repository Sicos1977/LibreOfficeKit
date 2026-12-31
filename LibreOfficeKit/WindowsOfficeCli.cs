using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace LibreOfficeKit;

/// <summary>Runs a Windows LibreOffice CLI conversion with a private profile.</summary>
/// <remarks>
/// Filter JSON is passed on the process command line, where passwords may be visible to
/// other local users, process monitoring tools, and LibreOffice itself. Do not log the
/// command line or process output. Use another mechanism when that exposure is unacceptable.
/// </remarks>
internal static class WindowsOfficeCli
{
    internal static void Convert(string installPath, string? userProfilePath, string inputFile, string outputFile, string? pdfFilterJson)
        => Convert(installPath, userProfilePath, inputFile, outputFile, pdfFilterJson, null, null);

    internal static string CreateOwnedWorkspace(string? userProfilePath)
    {
        var parent = Path.GetFullPath(userProfilePath ?? Path.GetTempPath());
        var workspace = Path.Combine(parent, "lo-" + Guid.NewGuid().ToString("N").Substring(0, 16));
        if (!CreateDirectory(workspace, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the private conversion directory.");
        return workspace;
    }

    internal static string CreateOwnedStagingFile(string outputFile)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(outputFile))!;
        var stage = Path.Combine(directory, ".LibreOfficeCli-" + Guid.NewGuid().ToString("N") + ".tmp");
        using (new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        return stage;
    }

    /// <summary>
    /// Converts using an optional caller-selected, not-yet-existing direct child of the
    /// profile base directory. The caller must choose a unique path owned by this task.
    /// The workspace contains the profile and LibreOffice output. A separate staging file
    /// is created beside the destination to permit an atomic replacement across volumes.
    /// The caller must stop all descendants before attempting recovery after worker death.
    /// </summary>
    internal static void Convert(string installPath, string? userProfilePath, string inputFile, string outputFile, string? pdfFilterJson, string? workDirectory)
        => Convert(installPath, userProfilePath, inputFile, outputFile, pdfFilterJson, workDirectory, null);

    internal static void Convert(string installPath, string? userProfilePath, string inputFile, string outputFile, string? pdfFilterJson, string? workDirectory, string? reservedStagingFile, Action? processStarted = null)
    {
        if (string.IsNullOrWhiteSpace(installPath)) throw new ArgumentException("An installation path is required.", nameof(installPath));
        if (string.IsNullOrWhiteSpace(inputFile)) throw new ArgumentException("An input file is required.", nameof(inputFile));
        if (string.IsNullOrWhiteSpace(outputFile)) throw new ArgumentException("An output file is required.", nameof(outputFile));
        if (userProfilePath != null && string.IsNullOrWhiteSpace(userProfilePath)) throw new ArgumentException("The profile directory cannot be empty.", nameof(userProfilePath));

        string filter = Path.GetExtension(inputFile).ToLowerInvariant() switch
        {
            ".xls" or ".xlsx" or ".xlsm" or ".xlsb" or ".xlt" or ".xltx" or ".xltm" => "calc_pdf_Export",
            ".ppt" or ".pptx" or ".pptm" or ".pps" or ".ppsx" or ".ppsm" or ".pot" or ".potx" or ".potm" => "impress_pdf_Export",
            _ => throw new NotSupportedException("Only Excel and PowerPoint input files are supported.")
        };
        if (pdfFilterJson != null)
        {
            try
            {
                using var json = JsonDocument.Parse(pdfFilterJson);
                if (json.RootElement.ValueKind != JsonValueKind.Object)
                    throw new ArgumentException("PDF filter JSON must be an object.", nameof(pdfFilterJson));
            }
            catch (JsonException)
            {
                // JSON parser diagnostics can include sensitive filter values.
                throw new ArgumentException("PDF filter JSON must be a valid JSON object.", nameof(pdfFilterJson));
            }
        }

        string executable = Path.Combine(Path.GetFullPath(installPath), "soffice.com");
        string input = Path.GetFullPath(inputFile);
        string output = Path.GetFullPath(outputFile);
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Input and output must be different files.", nameof(outputFile));
        if (!File.Exists(executable)) throw new FileNotFoundException("LibreOffice soffice.com was not found.", executable);
        if (!File.Exists(input)) throw new FileNotFoundException("Input file was not found.", input);
        string outputDirectory = Path.GetDirectoryName(output)!;
        if (!Directory.Exists(outputDirectory)) throw new DirectoryNotFoundException("Output directory was not found.");

        string baseDirectory = Path.GetFullPath(userProfilePath ?? Path.GetTempPath());
        Directory.CreateDirectory(baseDirectory);
        string workspace = workDirectory == null
            ? Path.Combine(baseDirectory, "lo-" + Guid.NewGuid().ToString("N").Substring(0, 16))
            : Path.GetFullPath(workDirectory);
        string? parent = Path.GetDirectoryName(workspace.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (!string.Equals(parent?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                baseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The workspace must be a direct child of the profile base directory.", nameof(workDirectory));
        var callerOwnsFiles = reservedStagingFile != null;
        if (callerOwnsFiles && (workDirectory == null || !Directory.Exists(workspace) ||
            !File.Exists(reservedStagingFile) ||
            !string.Equals(Path.GetDirectoryName(Path.GetFullPath(reservedStagingFile!)), outputDirectory, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("The caller-owned workspace and staging file must exist in their expected directories.");
        string? stagedFile = null;
        bool workCreated = false;
        Exception? failure = null;
        try
        {
            if (!callerOwnsFiles)
            {
                if (!CreateDirectory(workspace, IntPtr.Zero))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the private conversion directory.");
                workCreated = true;
            }
            string profile = Path.Combine(workspace, "p");
            string convertedDirectory = Path.Combine(workspace, "o");
            Directory.CreateDirectory(convertedDirectory);
            string convertTo = "pdf:" + filter + (pdfFilterJson == null ? "" : ":" + pdfFilterJson);
            var importFilter = Instance.GetFilterName(new FileInfo(input));
            string[] arguments = { "-env:UserInstallation=" + new Uri(profile).AbsoluteUri, "--headless", "--infilter=" + importFilter, "--convert-to", convertTo, "--outdir", convertedDirectory, input };
            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = string.Join(" ", Array.ConvertAll(arguments, QuoteArgument)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start LibreOffice."))
            {
                processStarted?.Invoke();
                // Drain both streams concurrently without retaining or exposing sensitive output.
                var stdout = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                process.WaitForExit();
                stdout.GetAwaiter().GetResult();
                stderr.GetAwaiter().GetResult();
                if (process.ExitCode != 0)
                    throw new InvalidOperationException($"LibreOffice conversion failed with exit code {process.ExitCode}. Process output is withheld because it may contain sensitive data.");
            }

            string converted = Path.Combine(convertedDirectory, Path.GetFileNameWithoutExtension(input) + ".pdf");
            if (!File.Exists(converted))
                throw new InvalidOperationException("LibreOffice did not produce the expected PDF. Process output is withheld because it may contain sensitive data.");
            using (var source = File.OpenRead(converted))
            {
                if (source.ReadByte() != '%' || source.ReadByte() != 'P' || source.ReadByte() != 'D' || source.ReadByte() != 'F' || source.ReadByte() != '-')
                    throw new InvalidOperationException("LibreOffice produced an invalid or empty PDF.");
                source.Position = 0;
                string candidate = reservedStagingFile ?? Path.Combine(outputDirectory, ".LibreOfficeCli-" + Guid.NewGuid().ToString("N") + ".tmp");
                using var destination = new FileStream(candidate, callerOwnsFiles ? FileMode.Truncate : FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stagedFile = candidate;
                source.CopyTo(destination);
            }

            if (workCreated)
            {
                Directory.Delete(workspace, true);
                workCreated = false;
            }
            if (File.Exists(output)) File.Replace(stagedFile, output, null);
            else File.Move(stagedFile, output);
            stagedFile = null;
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            Exception? cleanupFailure = null;
            try { if (workCreated) Directory.Delete(workspace, true); }
            catch (Exception ex) { cleanupFailure = ex; }
            try { if (!callerOwnsFiles && stagedFile != null && File.Exists(stagedFile)) File.Delete(stagedFile); }
            catch (Exception ex) { cleanupFailure = cleanupFailure == null ? ex : new AggregateException(cleanupFailure, ex); }
            if (cleanupFailure != null)
                throw failure == null ? cleanupFailure : new AggregateException("Conversion and cleanup failed.", failure, cleanupFailure);
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateDirectoryW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateDirectory(string path, IntPtr securityAttributes);

    // Windows command-line quoting, including backslashes before quotes and the closing quote.
    private static string QuoteArgument(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"')
            {
                result.Append('\\', slashes * 2 + 1);
                result.Append('"');
            }
            else
            {
                result.Append('\\', slashes);
                result.Append(c);
            }
            slashes = 0;
        }
        result.Append('\\', slashes * 2);
        return result.Append('"').ToString();
    }
}
