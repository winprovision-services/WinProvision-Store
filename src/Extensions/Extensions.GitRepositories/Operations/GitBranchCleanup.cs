using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary>Limpeza segura: primeiro a prévia, depois remove só o que foi mostrado e continua elegível.</summary>
public sealed class GitBranchCleanup(GitRepositoryService repositories)
{
    public async Task<IReadOnlyList<GitCleanupCandidate>> PreviewAsync(string path, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<GitWorktree> worktrees = await repositories.ListWorktreesAsync(path,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        IReadOnlyList<GitBranch> branches = await repositories.ListBranchesAsync(path,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return
        [
            .. worktrees
                .Where(tree => !tree.IsMain && !tree.IsLocked && !tree.HasLocalChanges
                    && (tree.IsPrunable || tree.IsMerged || (tree.UpstreamGone && tree.Branch is not null)))
                .Select(tree => new GitCleanupCandidate(path, GitCleanupKind.Worktree, tree.Path)),
            .. branches
                .Where(branch => !branch.IsDefault && branch.WorktreePath is null && branch.IsMerged)
                .Select(branch => new GitCleanupCandidate(path, GitCleanupKind.MergedBranch, branch.Name)),
        ];
    }

    public async Task<OperationResult<int>> CleanupAsync(IReadOnlyList<GitCleanupCandidate> candidates,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        int removed = 0;
        List<string> failures = [];
        foreach (var group in candidates.GroupBy(candidate => candidate.RepositoryPath))
        {
            try
            {
                // O repositório pode ter mudado enquanto o usuário lia a prévia.
                var eligible = (await PreviewAsync(group.Key, cancellationToken).ConfigureAwait(false)).ToHashSet();
                foreach (GitCleanupCandidate candidate in group.Where(eligible.Contains))
                {
                    GitOperationResult result = candidate.Kind == GitCleanupKind.Worktree
                        ? await repositories.RemoveWorktreeAsync(group.Key, candidate.Name,
                            cancellationToken: cancellationToken).ConfigureAwait(false)
                        : await repositories.DeleteBranchAsync(group.Key, candidate.Name,
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    if (result.Success)
                        removed++;
                    else
                        failures.Add(GitFailures.Redact(result.Output));
                }
            }
            catch (GitException ex)
            {
                failures.Add(GitFailures.Redact(ex.Message));
            }
        }

        return failures.Count == 0
            ? OperationResults.Ok(removed)
            : new OperationResult<int>(removed > 0 ? OperationStatus.PartialSuccess : OperationStatus.Failed, removed,
                OperationErrorCode.ProcessNonZeroExit, string.Join(Environment.NewLine, failures));
    }
}
