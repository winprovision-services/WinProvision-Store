using System.IO.Compression;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.Logs;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class DiagnosticsBundleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-bundle-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string LogDir => Path.Combine(_root, "Logs");
    private string ToolsDir => Path.Combine(_root, "Tools");

    [Fact]
    public async Task BundleContainsSanitizedLogsDoctorReportAndToolsManifestWithoutBinaryContent()
    {
        Directory.CreateDirectory(LogDir);
        File.WriteAllText(Path.Combine(LogDir, "interactive.log.1"),
            "2026-12-15T10:00:01.0000000Z [Error] [gist] token=supersecretvalue C:\\Users\\Gabriel\\a.txt" + Environment.NewLine);
        File.WriteAllText(Path.Combine(LogDir, "interactive.log"),
            "2026-12-15T10:00:02.0000000Z [Info] [app] tudo certo" + Environment.NewLine);

        Directory.CreateDirectory(Path.Combine(ToolsDir, "bin"));
        File.WriteAllBytes(Path.Combine(ToolsDir, "bin", "aria2c.exe"), [0x4D, 0x5A, 0x90, 0x00, 0x03]);

        var destination = Path.Combine(_root, "out", "support.zip");
        var exporter = new DiagnosticsBundleExporter(LogDir, ToolsDir);

        var result = await exporter.ExportAsync(destination,
            _ => Task.FromResult("{\"status\":\"ok\",\"path\":\"C:\\\\Users\\\\Gabriel\\\\tools\"}"));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(2, result.Value!.LogFiles);
        Assert.Equal(1, result.Value.ToolFiles);
        Assert.False(File.Exists(destination + ".tmp"));

        using var zip = ZipFile.OpenRead(destination);
        var names = zip.Entries.Select(entry => entry.FullName).ToHashSet();
        Assert.Contains("info.txt", names);
        Assert.Contains("doctor.json", names);
        Assert.Contains("logs/interactive.log.1", names);
        Assert.Contains("logs/interactive.log", names);
        Assert.Contains("tools/manifest.txt", names);

        var everything = string.Join('\n', zip.Entries.Select(ReadText));
        Assert.DoesNotContain("supersecretvalue", everything);
        Assert.DoesNotContain("Gabriel", everything);
        Assert.Contains("%USERPROFILE%", everything);
        Assert.Contains("aria2c.exe", ReadText(zip.GetEntry("tools/manifest.txt")!));
    }

    [Fact]
    public async Task MissingToolsFolderIsReportedInTheManifest()
    {
        Directory.CreateDirectory(LogDir);
        var destination = Path.Combine(_root, "support.zip");

        var result = await new DiagnosticsBundleExporter(LogDir, ToolsDir)
            .ExportAsync(destination, _ => Task.FromResult("{}"));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(0, result.Value!.ToolFiles);
        using var zip = ZipFile.OpenRead(destination);
        Assert.Contains("ausente", ReadText(zip.GetEntry("tools/manifest.txt")!));
    }

    [Fact]
    public async Task ExportRejectsDestinationWithoutZipExtension()
    {
        var result = await new DiagnosticsBundleExporter(LogDir, ToolsDir)
            .ExportAsync(Path.Combine(_root, "support.txt"), _ => Task.FromResult("{}"));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
