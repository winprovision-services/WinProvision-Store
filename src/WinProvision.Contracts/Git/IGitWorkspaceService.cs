using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Git;

/// <summary>Fachada do ambiente Git usada pela GUI e pela CLI.</summary>
public interface IGitWorkspaceService
{
    Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default);

    IReadOnlyList<string> LoadRepositories();

    /// <summary>Adiciona o clone da pasta, ou os clones das subpastas diretas; devolve quantos entraram.</summary>
    Task<int> AddFolderAsync(string folder, CancellationToken cancellationToken = default);

    /// <summary>Tira da lista; a pasta não é apagada.</summary>
    void Remove(string path);

    Task<GitRepositorySummary> GetSummaryAsync(string path, CancellationToken cancellationToken = default);

    Task<OperationResult> FetchAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Sempre <c>--ff-only</c>: nunca cria um merge.</summary>
    Task<OperationResult> PullAsync(string path, CancellationToken cancellationToken = default);

    Task<OperationResult> PushAsync(string path, CancellationToken cancellationToken = default);

    Task<OperationResult> CommitAsync(GitCommitRequest request, CancellationToken cancellationToken = default);

    /// <summary>O que pode ser limpo; nada é removido aqui.</summary>
    Task<IReadOnlyList<GitCleanupCandidate>> PreviewCleanupAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Remove somente os itens já mostrados ao usuário e ainda elegíveis.</summary>
    Task<OperationResult<int>> CleanupAsync(IReadOnlyList<GitCleanupCandidate> candidates,
        CancellationToken cancellationToken = default);

    GitClonePlan PlanClone(GitCloneRequest request);

    /// <summary><c>Value</c> é a pasta clonada.</summary>
    Task<OperationResult<string>> CloneAsync(GitCloneRequest request, IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
