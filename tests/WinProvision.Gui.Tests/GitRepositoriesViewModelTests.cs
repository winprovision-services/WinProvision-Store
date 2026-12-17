using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Features.Extensions.Git;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class GitRepositoriesViewModelTests
{
    [Fact]
    public async Task Resume_filtra_e_atualiza_so_os_desatualizados_marcados()
    {
        var git = new FakeGit();
        var model = new GitRepositoriesViewModel(git, (_, _) => Task.FromResult(true));
        await model.EnsureLoadedAsync();

        Assert.Equal("3 repositórios  •  2 desatualizados  •  1 worktree órfão", model.StatusMessage);
        var update = model.Actions.Single(action => action.IsPrimary && action.IsVisible);
        Assert.Equal("Atualizar todos (2)", update.Label);
        Assert.Equal(["Pull", "Pull", "Limpar"], model.VisibleItems.Select(item => item.ActionLabel));

        model.SelectFilter(model.Filters[2]);
        Assert.Equal("c", Assert.Single(model.VisibleItems).Title);

        model.Repositories[1].IsSelected = false;
        Assert.Equal("Atualizar todos (1)", update.Label);
        await ((IAsyncRelayCommand)update.Command).ExecuteAsync(null);
        Assert.Equal(["a"], git.Updated);
    }

    [Fact]
    public async Task Limpar_so_remove_worktrees_orfaos_depois_de_confirmar()
    {
        var git = new FakeGit();
        var answer = false;
        var model = new GitRepositoriesViewModel(git, (_, _) => Task.FromResult(answer));
        await model.EnsureLoadedAsync();
        var row = model.Repositories[2];

        await ((IAsyncRelayCommand)row.ItemActionCommand!).ExecuteAsync(row);
        Assert.Empty(git.Removed);

        answer = true;
        await ((IAsyncRelayCommand)row.ItemActionCommand!).ExecuteAsync(row);
        Assert.Equal(["x:/c-merged"], git.Removed);
        Assert.False(row.NeedsCleanup);
    }

    /// <summary>a e b atrás do remoto; c em dia, com uma worktree incorporada e outra com alterações.</summary>
    private sealed class FakeGit : IGitRepositoriesExtension
    {
        public List<string> Updated { get; } = [];

        public List<string> Removed { get; } = [];

        private static GitRepositoryStatus Status(string path) => path.EndsWith('c')
            ? new(path, GitRepositoryState.UpToDate, "main")
            : new(path, GitRepositoryState.Behind, "main", Behind: 4);

        public Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>("2");

        public IReadOnlyList<string> LoadRepositories() => ["x:/a", "x:/b", "x:/c"];

        public Task<int> AddFolderAsync(string folder, CancellationToken cancellationToken = default) => Task.FromResult(0);

        public void Remove(string path) { }

        public Task<GitRepositoryStatus> InspectAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(path));

        public Task<GitRepositoryStatus> CheckAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult(Status(path));

        public Task<GitUpdateResult> UpdateAsync(string path, CancellationToken cancellationToken = default)
        {
            Updated.Add(Path.GetFileName(path));
            return Task.FromResult(new GitUpdateResult(GitUpdateOutcome.Updated,
                new(path, GitRepositoryState.UpToDate, "main"), ""));
        }

        public Task<IReadOnlyList<GitWorktree>> ListWorktreesAsync(string path, CancellationToken cancellationToken = default)
        {
            List<GitWorktree> trees = [new(path, null, "main", IsMain: true, IsLocked: false, null, IsPrunable: false)];
            if (path.EndsWith('c'))
            {
                if (!Removed.Contains("x:/c-merged"))
                    trees.Add(new("x:/c-merged", null, "f", false, false, null, false, UniqueCommits: 0));
                trees.Add(new("x:/c-dirty", null, "g", false, false, null, false, HasLocalChanges: true, UniqueCommits: 0));
            }

            return Task.FromResult<IReadOnlyList<GitWorktree>>(trees);
        }

        public Task<IReadOnlyList<GitBranch>> ListBranchesAsync(string path, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GitBranch>>([]);

        public Task<GitOperationResult> RemoveWorktreeAsync(string repositoryPath, string worktreePath,
            CancellationToken cancellationToken = default)
        {
            Removed.Add(worktreePath);
            return Task.FromResult(new GitOperationResult(true, ""));
        }

        public Task<GitOperationResult> DeleteBranchAsync(string repositoryPath, string branch,
            CancellationToken cancellationToken = default) => Task.FromResult(new GitOperationResult(true, ""));
    }
}
