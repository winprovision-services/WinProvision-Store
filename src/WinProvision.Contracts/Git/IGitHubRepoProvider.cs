using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Git;

/// <summary>Repositórios da conta GitHub conectada (somente leitura).</summary>
public interface IGitHubRepoProvider
{
    /// <param name="refresh">Ignorar a lista já lida e consultar a API de novo.</param>
    Task<OperationResult<GitHubRepositoryList>> ListAsync(bool refresh = false, CancellationToken cancellationToken = default);
}
