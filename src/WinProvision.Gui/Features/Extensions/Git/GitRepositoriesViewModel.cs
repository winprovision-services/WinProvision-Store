using WinProvision.Platform.Localization;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>Um clone principal acompanhado, com o que há para atualizar e limpar nele.</summary>
public sealed class GitRepositoryRow : ExtensionItemViewModel
{
    public GitRepositoryRow(string path)
    {
        Path = path;
        Title = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        Subtitle = path;
        ShowSelection = true;
    }

    public string Path { get; }

    public string Name => Title;

    public GitRepositoryStatus? Status { get; private set; }

    public IReadOnlyList<GitWorktree> Orphans { get; private set; } = [];

    public long OrphanBytes { get; private set; }

    public bool IsOutdated => Status?.State == GitRepositoryState.Behind;

    public bool NeedsCleanup => Orphans.Count > 0;

    public void Apply(GitRepositoryStatus status)
    {
        var wasOutdated = IsOutdated;
        Status = status;
        if (IsOutdated != wasOutdated)
            IsSelected = IsOutdated;
        Refresh();
    }

    public void SetOrphans(IReadOnlyList<GitWorktree> orphans, long bytes)
    {
        Orphans = orphans;
        OrphanBytes = bytes;
        Refresh();
    }

    private void Refresh()
    {
        List<string> parts = [Path];
        if (Status?.CurrentBranch is { } branch)
            parts.Add("branch: " + branch);
        if (Status is { Behind: > 0 })
            parts.Add($"↓ {Count(Status.Behind, "commit", "commits")}");
        if (Status is { Ahead: > 0 })
            parts.Add($"↑ {Count(Status.Ahead, "commit", "commits")}");
        if (NeedsCleanup)
            parts.Add($"{Count(Orphans.Count, Localizer.T("old worktree"), Localizer.T("old worktrees"))} ({Size(OrphanBytes)})");
        Subtitle = string.Join("  •  ", parts);

        (StatusText, StatusTone) = Status?.State switch
        {
            null => (Localizer.T("Not checked"), StatusBadgeSeverity.Info),
            GitRepositoryState.Behind => (Localizer.T("Outdated"), StatusBadgeSeverity.Info),
            GitRepositoryState.Error => (Localizer.T("Error: ") + Status.Error?.Split('\n')[0].Trim(), StatusBadgeSeverity.Error),
            _ when NeedsCleanup => (Localizer.T("Cleanup"), StatusBadgeSeverity.Warning),
            GitRepositoryState.UpToDate => (Localizer.T("Up to date (Git)"), StatusBadgeSeverity.Success),
            GitRepositoryState.Ahead => (Localizer.T("Ahead of remote"), StatusBadgeSeverity.Info),
            GitRepositoryState.Diverged => (Localizer.T("Diverged"), StatusBadgeSeverity.Warning),
            GitRepositoryState.HasLocalChanges => (Localizer.T("With local changes"), StatusBadgeSeverity.Warning),
            GitRepositoryState.NotOnDefaultBranch => (Localizer.T("Not on default branch"), StatusBadgeSeverity.Info),
            GitRepositoryState.DetachedHead => (Localizer.T("Detached HEAD"), StatusBadgeSeverity.Info),
            _ => (Localizer.T("No remote to compare"), StatusBadgeSeverity.Info),
        };
    }

    internal static string Count(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static string Size(long bytes) => bytes >= 1L << 30
        ? $"{bytes / (double)(1L << 30):0.#} GB"
        : $"{bytes / (double)(1L << 20):0} MB";
}

/// <summary>
/// Página Repositórios Git. Atualizar faz só fast-forward; a limpeza pede confirmação, nunca é forçada
/// e só toca no que já está no branch padrão (ou cujo remoto foi apagado, no caso de worktrees).
/// </summary>
public sealed partial class GitRepositoriesViewModel : ExtensionPageViewModelBase
{
    private const string DownloadIcon = IconRoot + "Icons/Symbols/arrow_download_20_regular.svg";
    private const string BroomIcon = IconRoot + "Icons/Symbols/broom_20_regular.svg";

    private readonly IGitRepositoriesExtension _git;
    private readonly Func<string, string, Task<bool>> _confirm;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _pull;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _clean;
    private readonly ExtensionAction _cleanBranches;
    private readonly ExtensionAction _updateAll;
    private readonly ExtensionAction _addFolder;
    private bool _loaded;

    public GitRepositoriesViewModel(IGitRepositoriesExtension git, Func<string, string, Task<bool>> confirm)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        Title = Localizer.T("Git repositories");
        SearchPlaceholder = Localizer.T("Search repositories");

        var pickAndAdd = new AsyncRelayCommand(PickAndAddAsync);
        _cleanBranches = new(Localizer.T("Clean branches"), CleanBranchesCommand, icon: BroomIcon);
        _updateAll = new(Localizer.T("Update all repositories"), UpdateAllCommand, IsPrimary: true, icon: DownloadIcon);
        _addFolder = new(Localizer.T("Add folder"), pickAndAdd, IsPrimary: true);
        Actions.Add(_cleanBranches);
        Actions.Add(_updateAll);
        Actions.Add(_addFolder);
        MenuActions.Add(new(Localizer.T("Add folder"), pickAndAdd));
        MenuActions.Add(new(Localizer.T("Check now"), CheckAllCommand));

        AddFilters(
            new(Localizer.T("All")),
            new(Localizer.T("Outdated filter"), item => ((GitRepositoryRow)item).IsOutdated),
            new(Localizer.T("Cleanup"), item => ((GitRepositoryRow)item).NeedsCleanup));
        _pull = new AsyncRelayCommand<ExtensionItemViewModel>(PullAsync);
        _clean = new AsyncRelayCommand<ExtensionItemViewModel>(CleanAsync);
        Publish();
    }

    /// <summary>Seletor de pasta, ligado pela view.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    public ObservableCollection<GitRepositoryRow> Repositories { get; } = [];

    private IEnumerable<GitRepositoryRow> Pending => Repositories.Where(row => row.IsSelected && row.IsOutdated);

    /// <summary>Mostra a lista com o estado local e depois busca no remoto, só na primeira abertura.</summary>
    public Task EnsureLoadedAsync() => _loaded ? Task.CompletedTask : RunAsync(async () =>
    {
        _loaded = true;
        if (await _git.GetGitVersionAsync() is null)
        {
            StatusMessage = Localizer.T("Git was not found in PATH. Install the Git.Git package in Discover packages.");
            _loaded = false;
            return;
        }

        await ReloadAsync();
        await FetchAsync();
    });

    public Task AddFolderAsync(string folder) => RunAsync(async () =>
    {
        var added = await _git.AddFolderAsync(folder);
        await ReloadAsync();
        await FetchAsync();
        Detail = added == 0 ? Localizer.T("No new clone in this folder.") : $"{added} clone(s) adicionado(s).";
    });

    public Task RemoveFromListAsync(GitRepositoryRow row) => RunAsync(async () =>
    {
        _git.Remove(row.Path);
        await ReloadAsync();
        Detail = string.Format(Localizer.T("{0} was removed from the list. The folder was not deleted."), row.Name);
    });

    private async Task PickAndAddAsync()
    {
        if (PickFolder is not null && await PickFolder() is { } path)
            await AddFolderAsync(path);
    }

    [RelayCommand]
    private Task CheckAllAsync() => RunAsync(async () =>
    {
        await ReloadAsync();
        await FetchAsync();
    });

    [RelayCommand]
    private Task UpdateAllAsync() => RunAsync(async () =>
    {
        var updated = 0;
        var rows = Pending.ToList();
        foreach (var row in rows)
        {
            Detail = string.Format(Localizer.T("Updating {0}…"), row.Name);
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            if (result.Outcome == GitUpdateOutcome.Updated)
                updated++;
        }

        Publish();
        Detail = string.Format(Localizer.T("{0} of {1} clone(s) updated."), updated, rows.Count);
    });

    private Task PullAsync(ExtensionItemViewModel? item) => item is GitRepositoryRow row
        ? RunAsync(async () =>
        {
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            Publish();
            Detail = result.Outcome == GitUpdateOutcome.Updated
                ? string.Format(Localizer.T("{0} repository updated."), row.Name)
                : string.Format(Localizer.T("{0} did not need or does not allow fast-forward."), row.Name);
        })
        : Task.CompletedTask;

    private async Task CleanAsync(ExtensionItemViewModel? item)
    {
        if (item is not GitRepositoryRow { NeedsCleanup: true } row || IsBusy)
            return;

        var list = string.Join('\n', row.Orphans.Select(tree => tree.Path));
        if (!await _confirm(Localizer.T("Clean worktrees"),
            string.Format(Localizer.T("Remove the worktrees below from {0}? The branches are kept."), row.Name) + "\n\n" + list))
            return;

        await RunAsync(async () =>
        {
            var removed = 0;
            var failure = "";
            foreach (var tree in row.Orphans)
            {
                var result = await _git.RemoveWorktreeAsync(row.Path, tree.Path);
                if (result.Success)
                    removed++;
                else
                    failure = " " + result.Output;
            }

            await ScanWorktreesAsync(row);
            Publish();
            Detail = string.Format(Localizer.T("{0} worktree(s) removed.{1}"), removed, failure);
        });
    }

    [RelayCommand]
    private async Task CleanBranchesAsync()
    {
        List<(GitRepositoryRow Row, string Branch)> merged = [];
        await RunAsync(async () =>
        {
            foreach (var row in Repositories.ToList())
            {
                merged.AddRange((await _git.ListBranchesAsync(row.Path))
                    .Where(branch => !branch.IsDefault && branch.WorktreePath is null && branch.IsMerged)
                    .Select(branch => (row, branch.Name)));
            }

            if (merged.Count == 0)
                Detail = Localizer.T("No merged branch to delete.");
        });

        if (merged.Count == 0)
            return;

        var list = string.Join('\n', merged.Select(entry => $"{entry.Row.Name}: {entry.Branch}"));
        if (!await _confirm(Localizer.T("Clean branches"),
            Localizer.T("Delete the local branches below, which are already on the default branch?") + "\n\n" + list))
            return;

        await RunAsync(async () =>
        {
            var removed = 0;
            var failure = "";
            foreach (var (row, branch) in merged)
            {
                var result = await _git.DeleteBranchAsync(row.Path, branch);
                if (result.Success)
                    removed++;
                else
                    failure = " " + result.Output;
            }

            Detail = string.Format(Localizer.T("{0} branch(es) deleted.{1}"), removed, failure);
        });
    }

    private async Task ReloadAsync()
    {
        Repositories.Clear();
        Detail = "";
        foreach (var path in _git.LoadRepositories())
        {
            var row = new GitRepositoryRow(path) { Icon = IconRoot + "Icons/Symbols/branch_24_regular.svg" };
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ExtensionItemViewModel.IsSelected))
                    RefreshHeader();
            };
            Repositories.Add(row);
            row.Apply(await _git.InspectAsync(path));
            await ScanWorktreesAsync(row);
            Publish();
        }

        Publish();
    }

    /// <summary>Busca no remoto; sem rede, fica o estado local.</summary>
    private async Task FetchAsync()
    {
        var failed = 0;
        foreach (var row in Repositories.ToList())
        {
            Detail = string.Format(Localizer.T("Fetching {0}…"), row.Name);
            var status = await _git.CheckAsync(row.Path);
            if (status.RemoteRefreshFailed)
                failed++;
            else
                row.Apply(status);
        }

        Publish();
        Detail = failed == 0 ? "" : string.Format(Localizer.T("Could not query the remote of {0} clone(s); showing the local state."), failed);
    }

    private async Task ScanWorktreesAsync(GitRepositoryRow row)
    {
        if (row.Status?.State == GitRepositoryState.Error)
            return;

        var orphans = (await _git.ListWorktreesAsync(row.Path))
            .Where(tree => !tree.IsMain && !tree.IsLocked && !tree.HasLocalChanges
                && (tree.IsPrunable || tree.IsMerged || (tree.UpstreamGone && tree.Branch is not null)))
            .ToList();
        var bytes = await Task.Run(() => orphans.Sum(tree => FolderSize(tree.Path)));
        row.SetOrphans(orphans, bytes);
    }

    private static long FolderSize(string path)
    {
        if (!Directory.Exists(path))
            return 0;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        try
        {
            return new DirectoryInfo(path).EnumerateFiles("*", options).Sum(file => file.Length);
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private void Publish()
    {
        foreach (var row in Repositories)
        {
            (row.ActionLabel, row.ActionIcon, row.ItemActionCommand) = row switch
            {
                { IsOutdated: true } => ("Pull", DownloadIcon, _pull),
                { NeedsCleanup: true } => (Localizer.T("Clean"), BroomIcon, _clean),
                _ => ("", "", null),
            };
        }

        SetItems(Repositories);
        StatusMessage = Repositories.Count == 0
            ? Localizer.T("Add a folder with git clones.")
            : string.Join("  •  ",
                GitRepositoryRow.Count(Repositories.Count, Localizer.T("repository"), Localizer.T("repositories")),
                GitRepositoryRow.Count(Repositories.Count(row => row.IsOutdated), Localizer.T("outdated repository"), Localizer.T("outdated repositories")),
                GitRepositoryRow.Count(Repositories.Sum(row => row.Orphans.Count), Localizer.T("orphan worktree"), Localizer.T("orphan worktrees")));
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        var pending = Pending.Count();
        _updateAll.Label = string.Format(Localizer.T("Update all ({0})"), pending);
        _updateAll.IsVisible = pending > 0;
        _cleanBranches.IsVisible = Repositories.Count > 0;
        _addFolder.IsVisible = Repositories.Count == 0;
    }

    private async Task RunAsync(Func<Task> work)
    {
        if (IsBusy)
            return;

        IsBusy = true;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            // GitException, pasta apagada, sem permissão: vira mensagem, nunca derruba a janela.
            Detail = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
