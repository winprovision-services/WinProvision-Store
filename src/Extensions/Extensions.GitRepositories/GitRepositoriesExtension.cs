using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Extensions;
using WinProvision.Core.Diagnostics;

namespace WinProvision.Extensions.GitRepositories;

[JsonSerializable(typeof(List<string>))]
internal sealed partial class GitListJsonContext : JsonSerializerContext;

/// <summary>Fachada da extensão: a lista de clones (JSON) mais o serviço git portado do UniGetUI.</summary>
public sealed class GitRepositoriesExtension(string listPath, GitRunner? runner = null) : IGitRepositoriesExtension
{
    private readonly GitRepositoryService _git = new(runner);
    private readonly Lock _gate = new();

    public Task<string?> GetGitVersionAsync(CancellationToken cancellationToken = default) =>
        _git.GetGitVersionAsync(cancellationToken);

    public IReadOnlyList<string> LoadRepositories()
    {
        lock (_gate)
        {
            try
            {
                return File.Exists(listPath)
                    ? JsonSerializer.Deserialize(File.ReadAllText(listPath), GitListJsonContext.Default.ListString) ?? []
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
        var location = await _git.LocateAsync(folder, cancellationToken).ConfigureAwait(false);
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

    public Task<GitRepositoryStatus> InspectAsync(string path, CancellationToken cancellationToken = default) =>
        _git.InspectAsync(path, cancellationToken: cancellationToken);

    public Task<GitRepositoryStatus> CheckAsync(string path, CancellationToken cancellationToken = default) =>
        _git.CheckAsync(path, cancellationToken: cancellationToken);

    public Task<GitUpdateResult> UpdateAsync(string path, CancellationToken cancellationToken = default) =>
        _git.UpdateAsync(path, cancellationToken: cancellationToken);

    public Task<IReadOnlyList<GitWorktree>> ListWorktreesAsync(string path, CancellationToken cancellationToken = default) =>
        _git.ListWorktreesAsync(path, cancellationToken: cancellationToken);

    public Task<IReadOnlyList<GitBranch>> ListBranchesAsync(string path, CancellationToken cancellationToken = default) =>
        _git.ListBranchesAsync(path, cancellationToken: cancellationToken);

    public Task<GitOperationResult> RemoveWorktreeAsync(string repositoryPath, string worktreePath,
        CancellationToken cancellationToken = default) =>
        _git.RemoveWorktreeAsync(repositoryPath, worktreePath, cancellationToken: cancellationToken);

    public Task<GitOperationResult> DeleteBranchAsync(string repositoryPath, string branch,
        CancellationToken cancellationToken = default) =>
        _git.DeleteBranchAsync(repositoryPath, branch, cancellationToken: cancellationToken);

    private void Save(List<string> paths)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(listPath))!);
        var temporary = listPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(paths, GitListJsonContext.Default.ListString));
        File.Move(temporary, listPath, overwrite: true);
    }
}
