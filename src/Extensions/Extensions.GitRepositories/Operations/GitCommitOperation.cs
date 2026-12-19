using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary>Stage e commit somente dos arquivos escolhidos; o push é opcional.</summary>
public sealed class GitCommitOperation(GitRunner git, GitSyncOperation sync)
{
    public async Task<OperationResult> CommitAsync(GitCommitRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Validate(request) is { } invalid)
            return invalid;

        OperationResult committed = await GitFailures.RunAsync(async () =>
        {
            // O que já está só no índice (ex.: remoção) não passa pelo add, que não acharia o arquivo.
            List<string> toAdd = [.. request.Files.Where(file => file.Unstaged).SelectMany(file =>
                file is { OriginalPath: { } original, Staged: false } ? [original, file.Path] : new[] { file.Path })];
            if (toAdd.Count > 0)
            {
                GitResult add = await RunWithPathsAsync(request.RepositoryPath, ["add", "-A"], toAdd, cancellationToken)
                    .ConfigureAwait(false);
                if (!add.Success)
                    return GitFailures.From(add, "git add falhou.");
            }

            // Com os caminhos, o commit ignora o que outra ferramenta tenha deixado no índice.
            List<string> paths = [.. request.Files.SelectMany(file =>
                file.OriginalPath is { } original ? [original, file.Path] : new[] { file.Path })];
            GitResult commit = await RunWithPathsAsync(request.RepositoryPath, ["commit", "-m", request.Message.Trim()],
                paths, cancellationToken).ConfigureAwait(false);
            return commit.Success ? OperationResult.Ok() : GitFailures.From(commit, "git commit falhou.");
        }).ConfigureAwait(false);

        if (!committed.IsSuccess || !request.Push)
            return committed;

        OperationResult pushed = await sync.PushAsync(request.RepositoryPath, cancellationToken).ConfigureAwait(false);
        return pushed.IsSuccess
            ? pushed
            : new OperationResult(OperationStatus.PartialSuccess, pushed.ErrorCode,
                "o commit foi criado, mas o push falhou: " + pushed.Message, pushed.NativeExitCode);
    }

    internal static OperationResult? Validate(GitCommitRequest request)
    {
        string? error = string.IsNullOrWhiteSpace(request.Message) ? "escreva o resumo do commit."
            : request.Files.Count == 0 ? "marque ao menos um arquivo."
            : request.Files.Any(file => file.Kind == GitChangeKind.Conflicted) ? "resolva os conflitos antes do commit."
            : null;
        return error is null ? null : OperationResult.Fail(OperationErrorCode.InvalidArgument, error);
    }

    /// <summary>Caminhos vão num arquivo: não estouram a linha de comando e são lidos ao pé da letra.</summary>
    private async Task<GitResult> RunWithPathsAsync(string repository, string[] command, List<string> paths,
        CancellationToken cancellationToken)
    {
        string file = Path.Combine(Path.GetTempPath(), "wp-git-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(file, string.Join('\0', paths), cancellationToken).ConfigureAwait(false);
        try
        {
            return await git.RunAsync(repository,
                ["--literal-pathspecs", .. command, "--pathspec-from-file=" + file, "--pathspec-file-nul"],
                TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
