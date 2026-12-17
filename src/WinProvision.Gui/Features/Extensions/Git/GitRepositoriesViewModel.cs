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
            parts.Add($"{Count(Orphans.Count, "worktree antigo", "worktrees antigos")} ({Size(OrphanBytes)})");
        Subtitle = string.Join("  •  ", parts);

        (StatusText, StatusTone) = Status?.State switch
        {
            null => ("Não verificado", StatusBadgeSeverity.Info),
            GitRepositoryState.Behind => ("Desatualizado", StatusBadgeSeverity.Info),
            GitRepositoryState.Error => ("Erro: " + Status.Error?.Split('\n')[0].Trim(), StatusBadgeSeverity.Error),
            _ when NeedsCleanup => ("Limpeza", StatusBadgeSeverity.Warning),
            GitRepositoryState.UpToDate => ("Em dia", StatusBadgeSeverity.Success),
            GitRepositoryState.Ahead => ("À frente do remoto", StatusBadgeSeverity.Info),
            GitRepositoryState.Diverged => ("Divergiu", StatusBadgeSeverity.Warning),
            GitRepositoryState.HasLocalChanges => ("Com alterações locais", StatusBadgeSeverity.Warning),
            GitRepositoryState.NotOnDefaultBranch => ("Fora do branch padrão", StatusBadgeSeverity.Info),
            GitRepositoryState.DetachedHead => ("HEAD solto", StatusBadgeSeverity.Info),
            _ => ("Sem remoto para comparar", StatusBadgeSeverity.Info),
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
    private const string DownloadIcon = IconRoot + "Symbols/arrow_download_20_regular.svg";
    private const string BroomIcon = IconRoot + "Symbols/broom_20_regular.svg";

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
        Title = "Repositórios Git";
        SearchPlaceholder = "Pesquisar repositórios";

        var pickAndAdd = new AsyncRelayCommand(PickAndAddAsync);
        _cleanBranches = new("Limpar branches", CleanBranchesCommand, icon: BroomIcon);
        _updateAll = new("Atualizar todos", UpdateAllCommand, IsPrimary: true, icon: DownloadIcon);
        _addFolder = new("Adicionar pasta", pickAndAdd, IsPrimary: true);
        Actions.Add(_cleanBranches);
        Actions.Add(_updateAll);
        Actions.Add(_addFolder);
        MenuActions.Add(new("Adicionar pasta", pickAndAdd));
        MenuActions.Add(new("Verificar agora", CheckAllCommand));

        AddFilters(
            new("Todos"),
            new("Desatualizados", item => ((GitRepositoryRow)item).IsOutdated),
            new("Limpeza", item => ((GitRepositoryRow)item).NeedsCleanup));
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
            StatusMessage = "Git não encontrado no PATH. Instale o pacote \"Git.Git\" em Descobrir Pacotes.";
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
        Detail = added == 0 ? "Nenhum clone novo nessa pasta." : $"{added} clone(s) adicionado(s).";
    });

    public Task RemoveFromListAsync(GitRepositoryRow row) => RunAsync(async () =>
    {
        _git.Remove(row.Path);
        await ReloadAsync();
        Detail = $"{row.Name} saiu da lista. A pasta não foi apagada.";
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
            Detail = $"Atualizando {row.Name}…";
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            if (result.Outcome == GitUpdateOutcome.Updated)
                updated++;
        }

        Publish();
        Detail = $"{updated} de {rows.Count} clone(s) atualizado(s).";
    });

    private Task PullAsync(ExtensionItemViewModel? item) => item is GitRepositoryRow row
        ? RunAsync(async () =>
        {
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            Publish();
            Detail = result.Outcome == GitUpdateOutcome.Updated
                ? $"{row.Name} atualizado."
                : $"{row.Name} não precisou ou não permite fast-forward.";
        })
        : Task.CompletedTask;

    private async Task CleanAsync(ExtensionItemViewModel? item)
    {
        if (item is not GitRepositoryRow { NeedsCleanup: true } row || IsBusy)
            return;

        var list = string.Join('\n', row.Orphans.Select(tree => tree.Path));
        if (!await _confirm("Limpar worktrees",
            $"Remover de {row.Name} as worktrees abaixo? Os branches são mantidos.\n\n{list}"))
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
            Detail = $"{removed} worktree(s) removida(s).{failure}";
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
                Detail = "Nenhum branch já incorporado para apagar.";
        });

        if (merged.Count == 0)
            return;

        var list = string.Join('\n', merged.Select(entry => $"{entry.Row.Name}: {entry.Branch}"));
        if (!await _confirm("Limpar branches",
            $"Apagar os branches locais abaixo, que já estão no branch padrão?\n\n{list}"))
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

            Detail = $"{removed} branch(es) apagado(s).{failure}";
        });
    }

    private async Task ReloadAsync()
    {
        Repositories.Clear();
        Detail = "";
        foreach (var path in _git.LoadRepositories())
        {
            var row = new GitRepositoryRow(path) { Icon = IconRoot + "Symbols/branch_24_regular.svg" };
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
            Detail = $"Buscando {row.Name}…";
            var status = await _git.CheckAsync(row.Path);
            if (status.RemoteRefreshFailed)
                failed++;
            else
                row.Apply(status);
        }

        Publish();
        Detail = failed == 0 ? "" : $"Não foi possível consultar o remoto de {failed} clone(s); mostrando o estado local.";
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
                { NeedsCleanup: true } => ("Limpar", BroomIcon, _clean),
                _ => ("", "", null),
            };
        }

        SetItems(Repositories);
        StatusMessage = Repositories.Count == 0
            ? "Adicione uma pasta com clones git."
            : string.Join("  •  ",
                GitRepositoryRow.Count(Repositories.Count, "repositório", "repositórios"),
                GitRepositoryRow.Count(Repositories.Count(row => row.IsOutdated), "desatualizado", "desatualizados"),
                GitRepositoryRow.Count(Repositories.Sum(row => row.Orphans.Count), "worktree órfão", "worktrees órfãos"));
        RefreshHeader();
    }

    private void RefreshHeader()
    {
        var pending = Pending.Count();
        _updateAll.Label = $"Atualizar todos ({pending})";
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
