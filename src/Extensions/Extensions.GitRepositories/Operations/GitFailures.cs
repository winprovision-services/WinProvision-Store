using System.Text.RegularExpressions;
using WinProvision.Contracts.Operations;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary>Transforma a saída do git em mensagem, sem deixar credenciais passarem.</summary>
public static partial class GitFailures
{
    [GeneratedRegex(@"(?<=://)[^/@\s'""]+@")]
    private static partial Regex UrlCredentials();

    [GeneratedRegex(@"\b(gh[pousr]_[A-Za-z0-9]{10,}|github_pat_[A-Za-z0-9_]{10,})")]
    private static partial Regex GitHubToken();

    public static string Redact(string text) => GitHubToken().Replace(UrlCredentials().Replace(text, "***@"), "***");

    internal static OperationResult From(GitResult result, string fallback)
    {
        string summary = GitError.Summarize(result.Output);
        return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
            Redact(summary.Length > 0 ? summary : fallback), result.ExitCode);
    }

    /// <summary>Executa um comando e devolve o resultado padronizado, inclusive quando o git nem roda.</summary>
    internal static async Task<OperationResult> RunAsync(Func<Task<OperationResult>> work)
    {
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return OperationResult.CancelledResult("operação cancelada.");
        }
        catch (Exception ex) when (ex is GitException or IOException or UnauthorizedAccessException)
        {
            return OperationResult.Fail(OperationErrorCode.ProcessLaunchFailed, Redact(ex.Message));
        }
    }
}
