using WinProvision.Core.Diagnostics;
using WinProvision.Contracts.Diagnostics;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.Logs;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class LogReaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"wp-logs-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string LogDir => Path.Combine(_root, "Logs");

    private static string Line(int second, string level, string module, string message) =>
        $"2026-12-15T10:00:{second:00}.0000000Z [{level}] [{module}] {message}";

    private void Write(string fileName, params string[] lines)
    {
        Directory.CreateDirectory(LogDir);
        File.WriteAllLines(Path.Combine(LogDir, fileName), lines);
    }

    [Fact]
    public async Task TailReadsRotatedFilesInChronologicalOrderAndHonorsLimit()
    {
        Write("interactive.log.1", Line(1, "Info", "a", "one"), Line(2, "Info", "a", "two"));
        Write("interactive.log", Line(3, "Info", "a", "three"), Line(4, "Info", "a", "four"), Line(5, "Info", "a", "five"));

        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(LogSources.Interactive, null, 3));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(["three", "four", "five"], result.Value!.Select(entry => entry.Message));
    }

    [Fact]
    public async Task TailFiltersByMinimumSeverityAndKeepsUnstructuredLinesOutOfTheFilter()
    {
        Write("first-logon.log",
            Line(1, "Info", "a", "info-line"),
            Line(2, "Warning", "a", "warn-line"),
            Line(3, "Error", "a", "error-line"),
            "texto livre sem formato");

        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(LogSources.FirstLogon, LogSeverity.Warning, 10));

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(["warn-line", "error-line"], result.Value!.Select(entry => entry.Message));
        Assert.Equal(LogSeverity.Error, result.Value![1].Severity);
        Assert.Equal("a", result.Value[1].Module);
        Assert.NotNull(result.Value[1].Timestamp);
    }

    [Fact]
    public async Task UnstructuredLineKeepsItsRawTextWithoutSeverityOrModule()
    {
        Write("scheduler.log", "linha solta do motor");

        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(LogSources.Scheduler, null, 5));

        var entry = Assert.Single(result.Value!);
        Assert.Null(entry.Severity);
        Assert.Null(entry.Timestamp);
        Assert.Equal(string.Empty, entry.Module);
        Assert.Equal("linha solta do motor", entry.Message);
    }

    [Fact]
    public async Task TailAcrossAllSourcesMergesEntriesByTimestamp()
    {
        Write("setup-complete.log", Line(1, "Info", "s", "first"), Line(3, "Info", "s", "third"));
        Write("interactive.log", Line(2, "Info", "i", "second"), Line(4, "Info", "i", "fourth"));

        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(null, null, 3));

        Assert.Equal(["second", "third", "fourth"], result.Value!.Select(entry => entry.Message));
    }

    [Fact]
    public async Task TailRedactsCredentialsAndUserPaths()
    {
        Write("interactive.log",
            Line(1, "Error", "gist", "token=ghp_abcdefghijklmnopqrstuvwxyz0123 em C:\\Users\\Gabriel\\Documents\\x.json"),
            Line(2, "Warning", "http", "Authorization: Bearer eyJhbGciOi.payload.sig"));

        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(LogSources.Interactive, null, 10));

        var text = string.Join('\n', result.Value!.Select(entry => entry.Message));
        Assert.DoesNotContain("ghp_abcdefghijklmnopqrstuvwxyz0123", text);
        Assert.DoesNotContain("Gabriel", text);
        Assert.DoesNotContain("eyJhbGciOi", text);
        Assert.Contains("%USERPROFILE%\\Documents\\x.json", text);
    }

    [Theory]
    [InlineData("unknown-log", 5)]
    [InlineData(null, 0)]
    [InlineData(null, 1001)]
    public async Task TailRejectsInvalidQueries(string? source, int lines)
    {
        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(source, null, lines));

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task ListReportsMissingSourcesAndRotationCounts()
    {
        Write("interactive.log.1", Line(1, "Info", "a", "old"));
        Write("interactive.log", Line(2, "Info", "a", "new"));

        var result = await new LogReaderService(LogDir).ListAsync();

        Assert.True(result.IsSuccess, result.Message);
        var interactive = result.Value!.Single(info => info.Source == LogSources.Interactive);
        Assert.True(interactive.Exists);
        Assert.Equal(1, interactive.RotatedFiles);
        Assert.True(interactive.Bytes > 0);

        var setup = result.Value!.Single(info => info.Source == LogSources.SetupComplete);
        Assert.False(setup.Exists);
        Assert.Equal(0, setup.Bytes);
    }

    [Fact]
    public async Task ClearRemovesOnlyTheSelectedSourceAndItsRotations()
    {
        Write("interactive.log.1", Line(1, "Info", "a", "old"));
        Write("interactive.log", Line(2, "Info", "a", "new"));
        Write("first-logon.log", Line(3, "Info", "a", "keep"));

        var cleared = await new LogReaderService(LogDir).ClearAsync(LogSources.Interactive);

        Assert.True(cleared.IsSuccess, cleared.Message);
        Assert.False(File.Exists(Path.Combine(LogDir, "interactive.log")));
        Assert.False(File.Exists(Path.Combine(LogDir, "interactive.log.1")));
        Assert.True(File.Exists(Path.Combine(LogDir, "first-logon.log")));
    }

    [Fact]
    public async Task ClearRejectsUnknownSource()
    {
        var result = await new LogReaderService(LogDir).ClearAsync("../../etc");

        Assert.Equal(OperationErrorCode.InvalidArgument, result.ErrorCode);
    }

    [Fact]
    public async Task ReadingAMissingDirectoryIsEmptyNotAnError()
    {
        var result = await new LogReaderService(LogDir).TailAsync(new LogQuery(null, null, 10));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Theory]
    [InlineData("token=abc123def", "token=***")]
    [InlineData("password: hunter2", "password: ***")]
    [InlineData("Authorization: Bearer abc.def", "Authorization: Bearer ***")]
    [InlineData("ghp_abcdefghijklmnopqrstuvwxyz0123", "***")]
    [InlineData("github_pat_11ABCDEFG0123456789_xyz", "***")]
    [InlineData("nada a ocultar", "nada a ocultar")]
    [InlineData("{\"path\":\"C:\\\\Users\\\\Gabriel\\\\tools\"}", "{\"path\":\"%USERPROFILE%\\\\tools\"}")]
    public void SanitizerRedactsSecretsWithoutTouchingOrdinaryText(string input, string expected)
    {
        Assert.Equal(expected, LogSanitizer.Sanitize(input));
    }
}
