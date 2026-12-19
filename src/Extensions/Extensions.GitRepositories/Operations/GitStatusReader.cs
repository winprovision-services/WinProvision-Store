using System.Globalization;
using WinProvision.Contracts.Git;

namespace WinProvision.Extensions.GitRepositories.Operations;

/// <summary>Lê <c>git status --porcelain=v2 --branch</c>: branch, ahead/behind e arquivos alterados.</summary>
public sealed class GitStatusReader(GitRunner git)
{
    public async Task<GitRepositorySummary> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        try
        {
            if (!Directory.Exists(path))
                return Failed(path, name, "a pasta não existe mais.");

            GitResult result = await git.RunAsync(path,
                ["--no-optional-locks", "status", "--porcelain=v2", "--branch", "--untracked-files=all"],
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return result.Success
                ? Parse(path, name, result.StandardOutput)
                : Failed(path, name, GitFailures.Redact(GitError.Summarize(result.Output)));
        }
        catch (GitException ex)
        {
            return Failed(path, name, ex.Message);
        }
    }

    private static GitRepositorySummary Failed(string path, string name, string error) =>
        new(path, name, null, null, 0, 0, [], error);

    internal static GitRepositorySummary Parse(string path, string name, string output)
    {
        string? branch = null, upstream = null;
        int ahead = 0, behind = 0;
        List<GitFileChange> changes = [];
        foreach (string line in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                string head = line["# branch.head ".Length..];
                branch = head == "(detached)" ? null : head;
            }
            else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal))
            {
                upstream = line["# branch.upstream ".Length..];
            }
            else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                foreach (string part in line["# branch.ab ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!int.TryParse(part.AsSpan(1), CultureInfo.InvariantCulture, out int count))
                        continue;
                    if (part[0] == '+') ahead = count;
                    else if (part[0] == '-') behind = count;
                }
            }
            else if (ParseChange(line) is { } change)
            {
                changes.Add(change);
            }
        }

        return new GitRepositorySummary(path, name, branch, upstream, ahead, behind, changes);
    }

    private static GitFileChange? ParseChange(string line)
    {
        if (line.StartsWith("? ", StringComparison.Ordinal))
            return new GitFileChange(line[2..], GitChangeKind.Untracked, Staged: false, Unstaged: true);

        // O caminho é o último campo e pode ter espaços: o número de cortes depende do tipo da linha.
        int fields = line.Length < 4 ? 0 : line[0] switch { '1' => 9, '2' => 10, 'u' => 11, _ => 0 };
        if (fields == 0)
            return null;
        string[] parts = line.Split(' ', fields);
        if (parts.Length != fields || parts[1].Length != 2)
            return null;

        char index = parts[1][0], tree = parts[1][1];
        string[] paths = parts[^1].Split('\t', 2);
        GitChangeKind kind = line[0] == 'u' ? GitChangeKind.Conflicted
            : index == 'R' || tree == 'R' ? GitChangeKind.Renamed
            : index == 'A' || tree == 'A' ? GitChangeKind.Added
            : index == 'D' || tree == 'D' ? GitChangeKind.Deleted
            : GitChangeKind.Modified;
        return new GitFileChange(paths[0], kind, index != '.', tree != '.', paths.Length > 1 ? paths[1] : null);
    }
}
