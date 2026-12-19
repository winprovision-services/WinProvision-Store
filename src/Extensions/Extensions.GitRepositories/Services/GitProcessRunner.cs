using System.ComponentModel;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;

namespace WinProvision.Extensions.GitRepositories.Services;

/// <summary>
/// <see cref="IGitProcessRunner"/> sobre o executor de processos do Core: <c>ArgumentList</c>, streaming, tempo limite e
/// cancelamento. O git nunca pergunta nada no terminal (não há quem responda).
/// </summary>
public sealed class GitProcessRunner(IProcessRunner? processes = null, string executable = "git") : IGitProcessRunner
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    private static readonly Dictionary<string, string> Environment = new() { ["GIT_TERMINAL_PROMPT"] = "0" };

    private readonly IProcessRunner _processes = processes ?? new ProcessRunner();

    public async Task<OperationResult<int>> RunAsync(GitProcessRequest request, Action<GitOutputLine>? onLine = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Caminhos voltam como são, sem escapes octais, para comparar e abrir.
        List<string> arguments = ["-c", "core.quotePath=false", .. request.Arguments];
        // As duas saídas chegam em threads diferentes; quem consome recebe uma linha por vez.
        var gate = new Lock();
        Action<string> Forward(bool isError) => text =>
        {
            if (onLine is null)
                return;
            lock (gate)
                onLine(new GitOutputLine(text, isError));
        };

        try
        {
            ProcessRunResult result = await _processes.RunAsync(new ProcessRunOptions(executable, arguments,
                request.WorkingDirectory, request.Timeout ?? DefaultTimeout, Environment,
                Forward(false), Forward(true), CloseStandardInput: true), cancellationToken).ConfigureAwait(false);
            return result.TimedOut
                ? OperationResults.Fail<int>(OperationErrorCode.Timeout, "o git excedeu o tempo limite.")
                : OperationResults.Ok(result.ExitCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return OperationResults.Cancelled<int>("operação cancelada.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return OperationResults.Fail<int>(OperationErrorCode.ProcessLaunchFailed, $"não foi possível iniciar o git: {ex.Message}");
        }
    }
}
