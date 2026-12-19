namespace WinProvision.Contracts.Git;

/// <summary>Uma execução do <c>git</c>. Os argumentos vão um a um (nunca por shell).</summary>
public sealed record GitProcessRequest(string WorkingDirectory, IReadOnlyList<string> Arguments, TimeSpan? Timeout = null);

/// <summary>Uma linha de saída do git, entregue assim que chega.</summary>
public sealed record GitOutputLine(string Text, bool IsError);

public enum GitChangeKind
{
    Modified,
    Added,
    Deleted,
    Renamed,
    Untracked,
    Conflicted,
}

/// <param name="Path">Caminho relativo à raiz do repositório, com <c>/</c>.</param>
/// <param name="Staged">Há algo no índice para este arquivo.</param>
/// <param name="Unstaged">Há algo na árvore de trabalho ainda fora do índice.</param>
/// <param name="OriginalPath">Nome anterior, quando renomeado.</param>
public sealed record GitFileChange(string Path, GitChangeKind Kind, bool Staged, bool Unstaged, string? OriginalPath = null);

/// <summary>Estado local de um repositório, lido sem contatar o remoto.</summary>
public sealed record GitRepositorySummary(
    string Path,
    string Name,
    string? Branch,
    string? Upstream,
    int Ahead,
    int Behind,
    IReadOnlyList<GitFileChange> Changes,
    string? Error = null)
{
    public bool HasChanges => Changes.Count > 0;

    public bool IsBehind => Behind > 0;
}

/// <param name="Files">Somente estes arquivos entram no commit.</param>
/// <param name="Push">Enviar ao remoto depois do commit.</param>
public sealed record GitCommitRequest(string RepositoryPath, string Message, IReadOnlyList<GitFileChange> Files, bool Push = false);

/// <param name="ParentFolder">Pasta local; o destino é <c>ParentFolder/&lt;nome do repositório&gt;</c>.</param>
public sealed record GitCloneRequest(string Url, string ParentFolder, bool Submodules = false);

/// <summary>Validação de um pedido de clone, antes de tocar no disco.</summary>
/// <param name="Destination">Destino final, quando dá para calcular.</param>
/// <param name="Error">Por que não dá para clonar; nulo quando está tudo certo.</param>
public sealed record GitClonePlan(string? Destination, bool DestinationExists, string? Error = null)
{
    public bool IsValid => Error is null;
}

public enum GitCleanupKind
{
    MergedBranch,
    Worktree,
}

/// <summary>Um item que a limpeza pode remover, mostrado ao usuário antes.</summary>
/// <param name="Name">Nome do branch ou caminho da worktree.</param>
public sealed record GitCleanupCandidate(string RepositoryPath, GitCleanupKind Kind, string Name);

public sealed record GitHubRepository(
    string FullName,
    string CloneUrl,
    bool IsPrivate,
    string? Language = null,
    DateTimeOffset? UpdatedAt = null);

/// <param name="Login">Conta conectada.</param>
public sealed record GitHubRepositoryList(string Login, IReadOnlyList<GitHubRepository> Repositories);
