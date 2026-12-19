using WinProvision.Contracts.Operations;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary><c>fetch</c>, <c>pull --ff-only</c> e <c>push</c>. Nunca cria merge nem força um envio.</summary>
public sealed class GitSyncOperation(GitRunner git, GitStatusReader status)
{
    private static readonly TimeSpan NetworkTimeout = TimeSpan.FromMinutes(5);

    public Task<OperationResult> FetchAsync(string path, CancellationToken cancellationToken = default) =>
        GitFailures.RunAsync(async () =>
        {
            GitResult result = await RunAsync(path, ["fetch", "--prune"], cancellationToken).ConfigureAwait(false);
            if (!result.Success && GitError.IsTransientFetchFailure(result.StandardError))
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                result = await RunAsync(path, ["fetch", "--prune"], cancellationToken).ConfigureAwait(false);
            }

            return result.Success ? OperationResult.Ok() : GitFailures.From(result, "git fetch falhou.");
        });

    public Task<OperationResult> PullAsync(string path, CancellationToken cancellationToken = default) =>
        GitFailures.RunAsync(async () =>
        {
            GitResult result = await RunAsync(path, ["pull", "--ff-only"], cancellationToken).ConfigureAwait(false);
            if (result.Success)
                return OperationResult.Ok();

            // Decidido pelo estado, não pelo texto do git, que muda com o idioma.
            var state = await status.ReadAsync(path, cancellationToken).ConfigureAwait(false);
            return state is { Ahead: > 0, Behind: > 0 }
                ? OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit,
                    $"o branch divergiu do remoto ({state.Ahead} commit(s) locais e {state.Behind} remotos). "
                    + "O pull só avança em linha reta: resolva com rebase ou merge no seu cliente Git.", result.ExitCode)
                : GitFailures.From(result, "git pull falhou.");
        });

    public Task<OperationResult> PushAsync(string path, CancellationToken cancellationToken = default) =>
        GitFailures.RunAsync(async () =>
        {
            var state = await status.ReadAsync(path, cancellationToken).ConfigureAwait(false);
            if (state.Error is not null)
                return OperationResult.Fail(OperationErrorCode.ProcessNonZeroExit, state.Error);
            if (state.Branch is null)
                return OperationResult.Fail(OperationErrorCode.InvalidArgument, "nenhum branch em uso (HEAD destacado).");

            string[] arguments = ["push"];
            if (state.Upstream is null)
            {
                GitResult remotes = await RunAsync(path, ["remote"], cancellationToken).ConfigureAwait(false);
                string[] names = remotes.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                string? remote = names.Contains("origin", StringComparer.Ordinal) ? "origin" : names.Length == 1 ? names[0] : null;
                if (remote is null)
                    return OperationResult.Fail(OperationErrorCode.InvalidArgument, "não há um remoto para onde enviar.");
                arguments = ["push", "--set-upstream", remote, "HEAD"];
            }

            GitResult result = await RunAsync(path, arguments, cancellationToken).ConfigureAwait(false);
            return result.Success ? OperationResult.Ok() : GitFailures.From(result, "git push falhou.");
        });

    private Task<GitResult> RunAsync(string path, string[] arguments, CancellationToken cancellationToken) =>
        git.RunAsync(path, arguments, NetworkTimeout, cancellationToken);
}
