// Portado de UniGetUI.Extensions.GitRepositories/GitRunner.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-63).
using System.Text;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories.Services;

namespace WinProvision.Extensions.GitRepositories;

/// <summary>What one git command returned: its exit code and the text it wrote to each pipe.</summary>
public sealed record GitResult(int ExitCode, string StandardOutput, string StandardError)
{
    public bool Success => ExitCode == 0;

    /// <summary>Standard output followed by standard error, as a person reading a log expects.</summary>
    public string Output => (StandardOutput + StandardError).Trim();
}

/// <summary>Thrown when git cannot be started, or does not finish within its time limit.</summary>
public sealed class GitException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>
/// Junta a saída de um <see cref="IGitProcessRunner"/> para os comandos curtos, com teto de tamanho.
/// </summary>
public sealed class GitRunner(IGitProcessRunner? processes = null)
{
    /// <summary>Teto por fluxo (docs/03): comandos curtos nunca chegam perto disso.</summary>
    private const int MaxChars = 4 * 1024 * 1024;

    private readonly IGitProcessRunner _processes = processes ?? new GitProcessRunner();

    public async Task<GitResult> RunAsync(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var output = new StringBuilder();
        var errors = new StringBuilder();
        OperationResult<int> run = await _processes.RunAsync(new GitProcessRequest(workingDirectory, arguments, timeout), line =>
        {
            StringBuilder target = line.IsError ? errors : output;
            if (target.Length + line.Text.Length < MaxChars)
                target.Append(line.Text).Append('\n');
        }, cancellationToken).ConfigureAwait(false);

        if (run.Status == OperationStatus.Cancelled)
            throw new OperationCanceledException(cancellationToken);
        if (!run.IsSuccess)
            throw new GitException(run.Message ?? "o git falhou.");
        return new GitResult(run.Value, output.ToString(), errors.ToString());
    }

    public Task<GitResult> RunAsync(string workingDirectory, params string[] arguments)
        => RunAsync(workingDirectory, arguments, null, CancellationToken.None);
}
