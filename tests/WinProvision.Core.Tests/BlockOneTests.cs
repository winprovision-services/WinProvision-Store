using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;
using WinProvision.Core.Storage;
using WinProvision.Core.WindowsApi;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class BoundedFileLoggerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "winprovision-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); }
        catch (IOException) { /* best effort cleanup of test artifacts */ }
    }

    [Fact]
    public void RotatesWhenActiveFileReachesBudgetAndKeepsOnlyOneBackup()
    {
        var path = Path.Combine(_directory, "winprovision.log");
        const long budget = 2048;

        using (var logger = new BoundedFileLogger(path, budget, backupCount: 1))
        {
            for (var i = 0; i < 200; i++)
                logger.Log(LogLevel.Info, "Test", $"line-{i:D4} " + new string('x', 40));
        }

        Assert.True(File.Exists(path));
        Assert.True(File.Exists(path + ".1"));
        Assert.False(File.Exists(path + ".2"));
        Assert.True(new FileInfo(path).Length <= budget);
        Assert.True(new FileInfo(path + ".1").Length <= budget);
    }

    [Fact]
    public void WritesUtf8LinesWithModuleAndLevel()
    {
        var path = Path.Combine(_directory, "single.log");
        using (var logger = new BoundedFileLogger(path))
        {
            logger.Log(LogLevel.Warning, "WinGet", "instalação concluída", new InvalidOperationException("boom"));
        }

        var content = File.ReadAllText(path);
        Assert.Contains("[Warning] [WinGet] instalação concluída | InvalidOperationException: boom", content);
    }
}

public sealed class WindowsInstallerLockTests
{
    [Fact]
    public async Task WaitBeforeRetryReturnsAfterTwoConsecutiveFreeProbes()
    {
        var probes = new Queue<bool?>([true, false, false]);
        var delays = 0;

        var originalProbe = WindowsInstallerLock.ProbeBusy;
        var originalDelay = WindowsInstallerLock.Delay;
        try
        {
            WindowsInstallerLock.ProbeBusy = () => probes.Dequeue();
            WindowsInstallerLock.Delay = (_, _) => { delays++; return Task.CompletedTask; };

            await WindowsInstallerLock.WaitBeforeRetryAsync();

            Assert.Empty(probes);
            // settle delay + poll after the busy probe; no poll after the second free probe
            Assert.Equal(3, delays);
        }
        finally
        {
            WindowsInstallerLock.ProbeBusy = originalProbe;
            WindowsInstallerLock.Delay = originalDelay;
        }
    }

    [Fact]
    public async Task WaitBeforeRetryUsesBackOffWhenStateIsUnknown()
    {
        var delayed = new List<TimeSpan>();

        var originalProbe = WindowsInstallerLock.ProbeBusy;
        var originalDelay = WindowsInstallerLock.Delay;
        try
        {
            WindowsInstallerLock.ProbeBusy = () => null;
            WindowsInstallerLock.Delay = (span, _) => { delayed.Add(span); return Task.CompletedTask; };

            await WindowsInstallerLock.WaitBeforeRetryAsync();

            Assert.Equal([WindowsInstallerLock.SettleDelay, WindowsInstallerLock.UnknownStateDelay], delayed);
        }
        finally
        {
            WindowsInstallerLock.ProbeBusy = originalProbe;
            WindowsInstallerLock.Delay = originalDelay;
        }
    }
}

public sealed class ArpRegistryReaderTests
{
    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozillafirefox")]
    [InlineData("7-Zip 23.01", "7zip2301")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void NormalizeStripsParenthesesAndPunctuation(string? input, string expected) =>
        Assert.Equal(expected, ArpRegistryReader.Normalize(input));

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\unins000.exe\" /SILENT", "C:\\Program Files\\App\\unins000.exe")]
    [InlineData("C:\\Tools\\app.exe --uninstall", "C:\\Tools\\app.exe")]
    public void ExtractExecutableHandlesQuotedAndBareCommands(string command, string expected) =>
        Assert.Equal(expected, ArpRegistryReader.ExtractExecutable(command));

    [Fact]
    public void GetLocationFromEncodedIdReturnsNullForMalformedIds()
    {
        Assert.Null(ArpRegistryReader.GetLocationFromEncodedId(string.Empty));
        Assert.Null(ArpRegistryReader.GetLocationFromEncodedId("ARP\\Machine"));
    }

    [Fact]
    public void ResolveByNameReturnsNullForBlankCandidates()
    {
        var reader = new ArpRegistryReader();
        Assert.Null(reader.ResolveByName(null, "ab"));
    }
}

public sealed class OperationResultsTests
{
    [Fact]
    public void TypedFactoriesCarryValueAndStatus()
    {
        var ok = OperationResults.Ok(42);
        var failed = OperationResults.Fail<int>(OperationErrorCode.PackageNotFound, "missing", unchecked((int)WinGetHResult.NoManifestFound));
        var cancelled = OperationResults.Cancelled<int>();

        Assert.True(ok.IsSuccess);
        Assert.Equal(42, ok.Value);
        Assert.False(failed.IsSuccess);
        Assert.Equal(default, failed.Value);
        Assert.Equal(OperationStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public void WinGetNoManifestFoundUsesDocumentedHResult()
    {
        // Valores oficiais (winget-cli returnCodes.md): 0x8A150014 = NO_APPLICATIONS_FOUND, 0x8A150017 = NO_MANIFEST_FOUND.
        Assert.Equal(0x8A150017u, (uint)WinGetHResult.NoManifestFound);
        Assert.Equal(0x8A150014u, (uint)WinGetHResult.NoApplicationsFound);
    }
}
