using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Core.Diagnostics;
using WinProvision.Extensions.GitRepositories.Operations;

namespace WinProvision.Extensions.GitRepositories.Services;

[JsonSerializable(typeof(List<string>))]
internal sealed partial class GitListJsonContext : JsonSerializerContext;

/// <summary>Fachada do ambiente Git: a lista de clones (JSON) e as operações especialistas.</summary>
public sealed class GitWorkspaceService : IGitWorkspaceService
{
    private readonly string _listPath;
    private readonly GitRepositoryService _repositories;
    private readonly GitStatusReader _status;
    private readonly GitSyncOperation _sync;
    private readonly GitCommitOperation _commit;
    private readonly GitBranchCleanup _cleanup;
    private readonly GitCloneOperation _clone;
    private readonly Lock _gate = new();

    public GitWorkspaceService(string listPath, IGitProcessRunner? processes = null)
    {
        processes ??= new GitProcessRunner();
        var git = new GitRunner(processes);
        _listPath = listPath;
        _repositories = new GitRepositoryService(git);
        _status = new GitStatusReader(git);
        _sync = new GitSyncOperation(git, _status);
        _commit = new GitCommitOperation(git, _sync);
        _cleanup = new GitBranchCleanup(_repositories);
        _clone = new GitCloneOperation(processes);
    }

    public Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default) =>
        _repositories.GetGitVersionAsync(cancellationToken);

    public IReadOnlyList<string> LoadRepositories()
    {
        lock (_gate)
        {
            try
            {
                return File.Exists(_listPath)
                    ? JsonSerializer.Deserialize(File.ReadAllText(_listPath), GitListJsonContext.Default.ListString) ?? []
                    : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                AppLog.Warn($"Não foi possível ler a lista de repositórios: {ex.Message}");
                return [];
            }
        }
    }

    public async Task<int> AddFolderAsync(string folder, CancellationToken cancellationToken = default)
    {
        var location = await _repositories.LocateAsync(folder, cancellationToken).ConfigureAwait(false);
        List<string> found = [];
        if (location is not null)
        {
            found.Add(location.MainClonePath);
        }
        else if (Directory.Exists(folder))
        {
            // Só as subpastas diretas com um diretório .git (worktrees têm um arquivo .git): varredura barata.
            var options = new EnumerationOptions { IgnoreInaccessible = true };
            found.AddRange(Directory.EnumerateDirectories(folder, "*", options)
                .Where(child => Directory.Exists(Path.Combine(child, ".git")))
                .Select(GitRepositoryService.NormalizePath));
        }

        lock (_gate)
        {
            List<string> paths = [.. LoadRepositories()];
            var added = 0;
            foreach (var path in found)
            {
                if (paths.Any(other => GitRepositoryService.SamePath(other, path)))
                    continue;
                paths.Add(path);
                added++;
            }

            if (added > 0)
                Save(paths);
            return added;
        }
    }

    public void Remove(string path)
    {
        lock (_gate)
            Save([.. LoadRepositories().Where(other => !GitRepositoryService.SamePath(other, path))]);
    }

    public Task<GitRepositorySummary> GetSummaryAsync(string path, CancellationToken cancellationToken = default) =>
        _status.ReadAsync(path, cancellationToken);

    public Task<OperationResult> FetchAsync(string path, CancellationToken cancellationToken = default) =>
        _sync.FetchAsync(path, cancellationToken);

    public Task<OperationResult> PullAsync(string path, CancellationToken cancellationToken = default) =>
        _sync.PullAsync(path, cancellationToken);

    public Task<OperationResult> PushAsync(string path, CancellationToken cancellationToken = default) =>
        _sync.PushAsync(path, cancellationToken);

    public Task<OperationResult> CommitAsync(GitCommitRequest request, CancellationToken cancellationToken = default) =>
        _commit.CommitAsync(request, cancellationToken);

    public Task<IReadOnlyList<GitCleanupCandidate>> PreviewCleanupAsync(string path,
        CancellationToken cancellationToken = default) => _cleanup.PreviewAsync(path, cancellationToken);

    public Task<OperationResult<int>> CleanupAsync(IReadOnlyList<GitCleanupCandidate> candidates,
        CancellationToken cancellationToken = default) => _cleanup.CleanupAsync(candidates, cancellationToken);

    public GitClonePlan PlanClone(GitCloneRequest request) => GitCloneOperation.Plan(request);

    public async Task<OperationResult<string>> CloneAsync(GitCloneRequest request,
        IProgress<OperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var result = await _clone.CloneAsync(request, progress, cancellationToken).ConfigureAwait(false);
        if (result is { IsSuccess: true, Value: { } destination })
            await AddFolderAsync(destination, CancellationToken.None).ConfigureAwait(false);
        return result;
    }

    private void Save(List<string> paths)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_listPath))!);
        var temporary = _listPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(paths, GitListJsonContext.Default.ListString));
        File.Move(temporary, _listPath, overwrite: true);
    }
}
