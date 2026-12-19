using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>
/// Página Repositórios Git, mestre-detalhe. Fala só com <see cref="IGitWorkspaceService"/>; o pull é sempre
/// fast-forward e a limpeza mostra a lista e pede confirmação antes de remover.
/// </summary>
public sealed partial class GitRepositoriesViewModel : ExtensionPageViewModelBase
{
    private readonly IGitWorkspaceService _git;
    private readonly Func<string, string, Task<bool>> _confirm;
    private GitRepositoryRow? _shown;
    private bool _loaded;

    public GitRepositoriesViewModel(IGitWorkspaceService git, Func<string, string, Task<bool>> confirm)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        Title = Localizer.T("Git repositories");
        SearchPlaceholder = Localizer.T("Search repositories");

        MenuActions.Add(new(Localizer.T("Add folder"), new AsyncRelayCommand(PickAndAddAsync)));
        MenuActions.Add(new(Localizer.T("Check now"), CheckAllCommand));
        MenuActions.Add(new(Localizer.T("Update all repositories"), UpdateAllCommand));
        AddFilters(
            new(Localizer.T("All")),
            new(Localizer.T("Changed"), item => ((GitRepositoryRow)item).HasChanges),
            new(Localizer.T("Outdated filter"), item => ((GitRepositoryRow)item).IsBehind),
            new(Localizer.T("Cleanup"), item => ((GitRepositoryRow)item).NeedsCleanup));
        Publish();
    }

    /// <summary>Seletor de pasta, ligado pela view.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    /// <summary>Abre o modal de clonagem e devolve a pasta clonada.</summary>
    public Func<Task<string?>>? ShowCloneDialog { get; set; }

    public ObservableCollection<GitRepositoryRow> Repositories { get; } = [];

    public ObservableCollection<GitChangeRow> Changes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private GitRepositoryRow? _selected;

    [ObservableProperty] private string _commitMessage = "";
    [ObservableProperty] private string _changesTitle = "";
    [ObservableProperty] private string _pushLabel = "Push";
    [ObservableProperty] private bool _hasRepositories;

    public bool HasSelection => Selected is not null;

    protected override void OnCurrentSelected(ExtensionItemViewModel item) => Selected = item as GitRepositoryRow;

    partial void OnSelectedChanged(GitRepositoryRow? oldValue, GitRepositoryRow? newValue)
    {
        if (oldValue?.Path != newValue?.Path)
            CommitMessage = "";
        ShowDetail();
    }

    /// <summary>Lê o estado local e depois busca no remoto, só na primeira abertura.</summary>
    public Task EnsureLoadedAsync() => _loaded ? Task.CompletedTask : RunAsync(async () =>
    {
        if (await _git.GetGitVersionAsync() is null)
        {
            StatusMessage = Localizer.T("Git was not found in PATH. Install the Git.Git package in Discover packages.");
            return;
        }

        _loaded = true;
        await ReloadAsync();
        await FetchAllAsync();
    });

    public Task AddFolderAsync(string folder) => RunAsync(async () =>
    {
        var added = await _git.AddFolderAsync(folder);
        await ReloadAsync();
        await FetchAllAsync();
        Detail = added == 0 ? Localizer.T("No new clone in this folder.")
            : string.Format(Localizer.T("{0} clone(s) added."), added);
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
    private async Task CloneAsync()
    {
        if (ShowCloneDialog is null || await ShowCloneDialog() is not { } destination)
            return;

        await RunAsync(async () =>
        {
            await ReloadAsync();
            SelectRow(Repositories.FirstOrDefault(row =>
                string.Equals(row.Path, destination, StringComparison.OrdinalIgnoreCase)) ?? Selected);
            Detail = string.Format(Localizer.T("Repository cloned to {0}."), destination);
        });
    }

    [RelayCommand]
    private Task CheckAllAsync() => RunAsync(async () =>
    {
        await ReloadAsync();
        await FetchAllAsync();
    });

    [RelayCommand]
    private Task UpdateAllAsync() => RunAsync(async () =>
    {
        var rows = Repositories.Where(row => row.IsBehind).ToList();
        var updated = 0;
        foreach (var row in rows)
        {
            Detail = string.Format(Localizer.T("Updating {0}…"), row.Name);
            if ((await _git.PullAsync(row.Path)).IsSuccess)
                updated++;
            await RefreshRowAsync(row);
        }

        Publish();
        Detail = string.Format(Localizer.T("{0} of {1} clone(s) updated."), updated, rows.Count);
    });

    [RelayCommand]
    private Task FetchAsync() => OnSelectedAsync(row => _git.FetchAsync(row.Path), Localizer.T("Fetch completed."));

    [RelayCommand]
    private Task PullAsync() => OnSelectedAsync(row => _git.PullAsync(row.Path), Localizer.T("Pull completed."));

    [RelayCommand]
    private Task PushAsync() => OnSelectedAsync(row => _git.PushAsync(row.Path), Localizer.T("Push completed."));

    [RelayCommand]
    private Task CommitAsync() => CommitSelectedAsync(push: false);

    [RelayCommand]
    private Task CommitAndPushAsync() => CommitSelectedAsync(push: true);

    private Task CommitSelectedAsync(bool push)
    {
        var message = CommitMessage;
        List<GitFileChange> files = [.. Changes.Where(change => change.IsChecked).Select(change => change.Change)];
        return OnSelectedAsync(async row =>
        {
            var result = await _git.CommitAsync(new GitCommitRequest(row.Path, message, files, push));
            // Com o push recusado o commit já existe: o resumo não deve ser enviado de novo.
            if (result.IsSuccess)
                CommitMessage = "";
            return result;
        }, push ? Localizer.T("Commit created and pushed.") : Localizer.T("Commit created."));
    }

    [RelayCommand]
    private void MarkAll()
    {
        foreach (var change in Changes)
            change.IsChecked = true;
    }

    [RelayCommand]
    private Task RemoveSelectedAsync() => Selected is { } row ? RemoveFromListAsync(row) : Task.CompletedTask;

    [RelayCommand]
    private async Task CleanBranchesAsync()
    {
        List<GitCleanupCandidate> candidates = [];
        await RunAsync(async () =>
        {
            foreach (var row in Repositories)
            {
                await ScanCleanupAsync(row);
                candidates.AddRange(row.Cleanup);
            }

            Publish();
            if (candidates.Count == 0)
                Detail = Localizer.T("No merged branch to delete.");
        });

        if (candidates.Count == 0)
            return;

        var list = string.Join('\n', candidates.Select(candidate =>
            $"{System.IO.Path.GetFileName(candidate.RepositoryPath)}: {candidate.Name}"));
        if (!await _confirm(Localizer.T("Clean branches"),
            Localizer.T("Remove the merged branches and old worktrees below?") + "\n\n" + list))
            return;

        await RunAsync(async () =>
        {
            var result = await _git.CleanupAsync(candidates);
            foreach (var row in Repositories)
                await ScanCleanupAsync(row);
            Publish();
            Detail = string.Format(Localizer.T("{0} item(s) removed."), result.Value)
                + (result.Message is { } failure ? " " + failure : "");
        });
    }

    /// <summary>Uma ação sobre o repositório em foco; depois o estado é relido, com ou sem erro.</summary>
    private Task OnSelectedAsync(Func<GitRepositoryRow, Task<OperationResult>> action, string done) =>
        Selected is not { } row ? Task.CompletedTask : RunAsync(async () =>
        {
            Detail = "";
            var result = await action(row);
            await RefreshRowAsync(row);
            Publish();
            Detail = result.Status == OperationStatus.Success ? done : result.Message ?? "";
        });

    private async Task ReloadAsync()
    {
        var previous = Selected?.Path;
        RememberUnchecked();
        var rows = new List<GitRepositoryRow>();
        foreach (var path in _git.LoadRepositories())
        {
            var row = new GitRepositoryRow(await _git.GetSummaryAsync(path));
            if (Repositories.FirstOrDefault(old => old.Path == row.Path) is { } old)
            {
                row.Unchecked.UnionWith(old.Unchecked);
                row.SetCleanup(old.Cleanup);
            }

            rows.Add(row);
        }

        _shown = null;
        Repositories.Clear();
        foreach (var row in rows)
            Repositories.Add(row);
        Detail = "";
        Publish();
        SelectRow(Repositories.FirstOrDefault(row => row.Path == previous) ?? Repositories.FirstOrDefault());
    }

    private void SelectRow(GitRepositoryRow? row)
    {
        Selected = row;
        Current = row;
    }

    private async Task RefreshRowAsync(GitRepositoryRow row)
    {
        var summary = await _git.GetSummaryAsync(row.Path);
        if (row == _shown)
            RememberUnchecked();
        row.Apply(summary);
        if (row == Selected)
            ShowDetail(remember: false);
    }

    /// <summary>Busca no remoto; sem rede, fica o estado local.</summary>
    private async Task FetchAllAsync()
    {
        var failed = 0;
        foreach (var row in Repositories.ToList())
        {
            Detail = string.Format(Localizer.T("Fetching {0}…"), row.Name);
            if (!(await _git.FetchAsync(row.Path)).IsSuccess)
                failed++;
            await RefreshRowAsync(row);
            await ScanCleanupAsync(row);
            Publish();
        }

        Detail = failed == 0 ? "" : string.Format(Localizer.T("Could not query the remote of {0} clone(s); showing the local state."), failed);
    }

    private async Task ScanCleanupAsync(GitRepositoryRow row)
    {
        if (row.HasError)
        {
            row.SetCleanup([]);
            return;
        }

        try
        {
            row.SetCleanup(await _git.PreviewCleanupAsync(row.Path));
        }
        catch (Exception ex)
        {
            // Um repositório com problema não impede a leitura dos outros.
            row.SetCleanup([]);
            Detail = ex.Message;
        }
    }

    private void RememberUnchecked()
    {
        if (_shown is null)
            return;
        foreach (var change in Changes)
        {
            if (change.IsChecked)
                _shown.Unchecked.Remove(change.Path);
            else
                _shown.Unchecked.Add(change.Path);
        }
    }

    private void ShowDetail(bool remember = true)
    {
        if (remember)
            RememberUnchecked();
        _shown = Selected;
        Changes.Clear();
        foreach (var change in Selected?.Summary.Changes ?? [])
        {
            Changes.Add(new GitChangeRow(change,
                change.Kind != GitChangeKind.Conflicted && !_shown!.Unchecked.Contains(change.Path)));
        }

        ChangesTitle = string.Format(Localizer.T("Changes ({0})"), Changes.Count);
        PushLabel = Selected?.Summary.Ahead is > 0 and var ahead ? $"Push ({ahead})" : "Push";
    }

    private void Publish()
    {
        SetItems(Repositories);
        HasRepositories = Repositories.Count > 0;
        StatusMessage = Repositories.Count == 0
            ? Localizer.T("Add a folder with git clones.")
            : string.Join("  •  ",
                string.Format(Localizer.T("{0} repository(ies)"), Repositories.Count),
                string.Format(Localizer.T("{0} with changes"), Repositories.Count(row => row.HasChanges)),
                string.Format(Localizer.T("{0} behind the remote"), Repositories.Count(row => row.IsBehind)));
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
            // Pasta apagada, sem permissão, git ausente: vira mensagem, nunca derruba a janela.
            Detail = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
