using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Extensions.GitRepositories.Services;
using WinProvision.Gui.Features.Extensions.Git;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class CloneRepositoryViewModelTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "wp-clone-modal-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Destino_muda_com_a_url_e_com_o_repositorio_filtrado()
    {
        var model = new CloneRepositoryViewModel(new Workspace(), new Hub(), Folder);
        Assert.False(model.CanStart);

        model.Url = "https://github.com/a/um.git";
        Assert.True(model.CanStart);
        Assert.Contains(Path.Combine(Folder, "um"), model.DestinationText);

        await model.ShowGitHubCommand.ExecuteAsync(null);
        Assert.False(model.CanStart);
        Assert.Equal("@ana • Conectado", model.Account);
        model.SelectedRepository = model.Repositories[1];
        Assert.Contains(Path.Combine(Folder, "dois"), model.DestinationText);

        model.Filter = "um";
        Assert.Null(model.SelectedRepository);
        Assert.False(model.CanStart);
    }

    [Fact]
    public async Task Cancelar_durante_o_clone_mantem_o_modal_aberto()
    {
        var model = new CloneRepositoryViewModel(new Workspace(), new Hub(), Folder) { Url = "https://h/a/r.git" };
        var closed = 0;
        model.Close = _ => closed++;

        var clone = model.CloneCommand.ExecuteAsync(null);
        Assert.True(model.IsCloning);
        model.CancelCommand.Execute(null);
        await clone;

        Assert.Equal((false, 0, "cancelado"), (model.IsCloning, closed, model.Message));
        model.CancelCommand.Execute(null);
        Assert.Equal(1, closed);
    }

    private sealed class Hub : IGitHubRepoProvider
    {
        public Task<OperationResult<GitHubRepositoryList>> ListAsync(bool refresh = false,
            CancellationToken cancellationToken = default) => Task.FromResult(OperationResults.Ok(new GitHubRepositoryList("ana",
            [new("ana/um", "https://github.com/ana/um.git", false), new("ana/dois", "https://github.com/ana/dois.git", true)])));
    }

    /// <summary>A validação é a real; o clone só espera o cancelamento.</summary>
    private sealed class Workspace : IGitWorkspaceService
    {
        private readonly GitWorkspaceService _real = new(Path.Combine(Folder, "lista.json"));

        public GitClonePlan PlanClone(GitCloneRequest request) => _real.PlanClone(request);

        public async Task<OperationResult<string>> CloneAsync(GitCloneRequest request,
            IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            var cancelled = new TaskCompletionSource();
            await using var registration = cancellationToken.Register(cancelled.SetResult);
            await cancelled.Task;
            return OperationResults.Cancelled<string>("cancelado");
        }

        public Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IReadOnlyList<string> LoadRepositories() => [];

        public Task<int> AddFolderAsync(string folder, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public void Remove(string path) => throw new NotSupportedException();

        public Task<GitRepositorySummary> GetSummaryAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> FetchAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> PullAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> PushAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult> CommitAsync(GitCommitRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<GitCleanupCandidate>> PreviewCleanupAsync(string path, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<OperationResult<int>> CleanupAsync(IReadOnlyList<GitCleanupCandidate> candidates, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
