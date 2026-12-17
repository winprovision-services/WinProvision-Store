using WinProvision.Core.Diagnostics;
using WinProvision.Core.Process;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class LoggingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "wp-logs-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AppendWriterKeepsTheChosenNumberOfBackups(int backups)
    {
        var path = Path.Combine(_directory, "limite.log");
        var writer = new AppendLogWriter(path, maxBytes: 1024, backupCount: backups);

        for (var i = 0; i < 60; i++)
            writer.Log(LogLevel.Info, "teste", new string('x', 200));

        Assert.Equal(backups + 1, Directory.GetFiles(_directory, "limite.log*").Length);
    }

    [Fact]
    public void HiddenUserNameIsReplacedOnlyAsAWholeWord()
    {
        LogSanitizer.HiddenUserName = "zuleide";
        try
        {
            Assert.Equal("de **** para zuleideira", LogSanitizer.Sanitize("de Zuleide para zuleideira"));
        }
        finally
        {
            LogSanitizer.HiddenUserName = null;
        }
    }

    [Fact]
    public void WriterRotatesAndKeepsOnlyOneBackup()
    {
        var path = Path.Combine(_directory, "app.log");
        var writer = new AppendLogWriter(path, maxBytes: 1024);

        for (var i = 0; i < 100; i++)
            writer.Log(LogLevel.Info, "teste", new string('x', 100));

        Assert.Equal(["app.log", "app.log.1"], Directory.GetFiles(_directory).Select(Path.GetFileName).Order());
        Assert.True(new FileInfo(path + ".1").Length < 2048);
    }

    [Fact]
    public async Task ManagerRunIsLoggedAsOneSanitizedBlockAndCallbacksStillRun()
    {
        var seen = new List<string>();
        var runner = new LogHub(_directory).Manager("winget", new StubRunner());

        await runner.RunAsync(new ProcessRunOptions("winget.exe", ["install", "token=abc123"], OnStandardOutput: seen.Add));

        var lines = File.ReadAllLines(Path.Combine(_directory, "winget.log"));
        Assert.Equal(4, lines.Length);
        Assert.Contains("token=***", lines[0]);
        Assert.Contains("[Debug] [winget]   instalando", lines[1]);
        Assert.Contains("[Warning]", lines[2]);
        Assert.Contains("[Error] [winget] Código de retorno: 1", lines[3]);
        Assert.Equal(["instalando"], seen);
    }

    private sealed class StubRunner : IProcessRunner
    {
        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
        {
            options.OnStandardOutput?.Invoke("instalando");
            options.OnStandardError?.Invoke("falhou");
            return Task.FromResult(new ProcessRunResult(1, "", "", false));
        }
    }
}
