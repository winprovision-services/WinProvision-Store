using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Extensions.GitRepositories.Services;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class GitProcessRunnerTests
{
    [Fact]
    public async Task ArgumentosVaoUmAUmELinhasChegamComOFluxo()
    {
        var fake = new FakeProcesses(options =>
        {
            options.OnStandardOutput!("saida");
            options.OnStandardError!("erro");
            return Task.FromResult(new ProcessRunResult(3, "", "", false));
        });
        List<GitOutputLine> lines = [];

        var result = await new GitProcessRunner(fake).RunAsync(
            new GitProcessRequest("x:/r", ["commit", "-m", "a b & \"c\""]), lines.Add);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value);
        Assert.Equal(["-c", "core.quotePath=false", "commit", "-m", "a b & \"c\""], fake.Last!.Arguments);
        Assert.Equal("0", fake.Last.EnvironmentVariables!["GIT_TERMINAL_PROMPT"]);
        Assert.True(fake.Last.CloseStandardInput);
        Assert.Equal(GitProcessRunner.DefaultTimeout, fake.Last.Timeout);
        Assert.Equal([new("saida", false), new("erro", true)], lines);
    }

    [Fact]
    public async Task CancelamentoETempoLimiteViramResultado()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        var cancelled = new FakeProcesses(_ => throw new OperationCanceledException());
        var late = new FakeProcesses(_ => Task.FromResult(new ProcessRunResult(-1, "", "", true)));
        var request = new GitProcessRequest(".", ["fetch"]);

        Assert.Equal(OperationStatus.Cancelled,
            (await new GitProcessRunner(cancelled).RunAsync(request, cancellationToken: cancel.Token)).Status);
        Assert.Equal(OperationErrorCode.Timeout, (await new GitProcessRunner(late).RunAsync(request)).ErrorCode);
    }

    [Fact]
    public async Task GitAusenteViraFalhaDeInicio()
    {
        var result = await new GitProcessRunner(executable: "git-que-nao-existe-wp")
            .RunAsync(new GitProcessRequest(Path.GetTempPath(), ["--version"]));

        Assert.Equal(OperationErrorCode.ProcessLaunchFailed, result.ErrorCode);
    }

    private sealed class FakeProcesses(Func<ProcessRunOptions, Task<ProcessRunResult>> run) : IProcessRunner
    {
        public ProcessRunOptions? Last { get; private set; }

        public Task<ProcessRunResult> RunAsync(ProcessRunOptions options, CancellationToken cancellationToken = default)
        {
            Last = options;
            return run(options);
        }
    }
}
