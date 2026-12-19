using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Extensions.Git;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class GitRepositoriesViewModelTests
{
    [Fact]
    public async Task Resume_filtra_e_commita_so_os_marcados()
    {
        var git = new FakeGit();
        var model = new GitRepositoriesViewModel(git, (_, _) => Task.FromResult(true));
        await model.EnsureLoadedAsync();

        Assert.Equal("3 repositório(s)  •  1 com alterações  •  1 atrás do remoto", model.StatusMessage);
        Assert.Equal("a", model.Selected!.Name);
        Assert.Equal("Push (2)", model.PushLabel);

        model.Changes[1].IsChecked = false;
        model.CommitMessage = "feat: x";
        await model.CommitAndPushCommand.ExecuteAsync(null);

        Assert.Equal(["um.cs"], git.Commit!.Files.Select(file => file.Path));
        Assert.True(git.Commit.Push);
        Assert.Equal("", model.CommitMessage);
        Assert.False(model.Changes[1].IsChecked);
        model.MarkAllCommand.Execute(null);
        Assert.All(model.Changes, change => Assert.True(change.IsChecked));

        model.SelectFilter(model.Filters[2]);
        Assert.Equal("b", Assert.Single(model.VisibleItems).Title);
    }

    [Fact]
    public async Task Limpar_so_remove_depois_de_confirmar()
    {
        var git = new FakeGit();
        var answer = false;
        var model = new GitRepositoriesViewModel(git, (_, _) => Task.FromResult(answer));
        await model.EnsureLoadedAsync();

        await model.CleanBranchesCommand.ExecuteAsync(null);
        Assert.Empty(git.Cleaned);

        answer = true;
        await model.CleanBranchesCommand.ExecuteAsync(null);
        Assert.Equal("velho", Assert.Single(git.Cleaned).Name);
        Assert.DoesNotContain(model.Repositories, row => row.NeedsCleanup);
    }

    /// <summary>a tem alterações e commits a enviar; b está atrás; c tem um branch mesclado.</summary>
    private sealed class FakeGit : IGitWorkspaceService
    {
        public GitCommitRequest? Commit { get; private set; }

        public List<GitCleanupCandidate> Cleaned { get; } = [];

        public Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>("2");

        public IReadOnlyList<string> LoadRepositories() => ["x:/a", "x:/b", "x:/c"];

        public Task<int> AddFolderAsync(string folder, CancellationToken cancellationToken = default) => Task.FromResult(0);

        public void Remove(string path) { }

        public Task<GitRepositorySummary> GetSummaryAsync(string path, CancellationToken cancellationToken = default)
        {
            var name = path[^1..];
            List<GitFileChange> changes = name == "a"
                ? [new("um.cs", GitChangeKind.Modified, false, true), new("dois.cs", GitChangeKind.Added, false, true)]
                : [];
            return Task.FromResult(new GitRepositorySummary(path, name, "main", "origin/main",
                name == "a" ? 2 : 0, name == "b" ? 4 : 0, changes));
        }

        public Task<OperationResult> FetchAsync(string path, CancellationToken cancellationToken = default) => Ok();

        public Task<OperationResult> PullAsync(string path, CancellationToken cancellationToken = default) => Ok();

        public Task<OperationResult> PushAsync(string path, CancellationToken cancellationToken = default) => Ok();

        public Task<OperationResult> CommitAsync(GitCommitRequest request, CancellationToken cancellationToken = default)
        {
            Commit = request;
            return Ok();
        }

        public Task<IReadOnlyList<GitCleanupCandidate>> PreviewCleanupAsync(string path,
            CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<GitCleanupCandidate>>(
            path.EndsWith('c') && Cleaned.Count == 0 ? [new(path, GitCleanupKind.MergedBranch, "velho")] : []);

        public Task<OperationResult<int>> CleanupAsync(IReadOnlyList<GitCleanupCandidate> candidates,
            CancellationToken cancellationToken = default)
        {
            Cleaned.AddRange(candidates);
            return Task.FromResult(OperationResults.Ok(candidates.Count));
        }

        public GitClonePlan PlanClone(GitCloneRequest request) => new(null, false, "-");

        public Task<OperationResult<string>> CloneAsync(GitCloneRequest request, IProgress<OperationProgress>? progress = null,
            CancellationToken cancellationToken = default) => Task.FromResult(OperationResults.Cancelled<string>());

        private static Task<OperationResult> Ok() => Task.FromResult(OperationResult.Ok());
    }
}
