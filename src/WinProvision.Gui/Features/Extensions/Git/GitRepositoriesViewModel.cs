using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;
using WinProvision.Gui.Shared.Controls;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>Um clone principal acompanhado.</summary>
public sealed class GitRepositoryRow : ExtensionItemViewModel
{
    public GitRepositoryRow(string path)
    {
        Path = path;
        Title = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        Subtitle = path;
        StatusText = "Não verificado";
    }

    public string Path { get; }

    public string Name => Title;

    public void Apply(GitRepositoryStatus status)
    {
        var text = status.State switch
        {
            GitRepositoryState.UpToDate => "Em dia",
            GitRepositoryState.Behind => $"{status.Behind} commit(s) atrás",
            GitRepositoryState.Ahead => $"{status.Ahead} commit(s) à frente",
            GitRepositoryState.Diverged => $"Divergiu ({status.Ahead} à frente, {status.Behind} atrás)",
            GitRepositoryState.HasLocalChanges => "Com alterações locais",
            GitRepositoryState.NotOnDefaultBranch => $"No branch {status.CurrentBranch}",
            GitRepositoryState.DetachedHead => "HEAD solto",
            GitRepositoryState.NoUpstream => "Sem remoto para comparar",
            _ => "Erro: " + status.Error?.Split('\n')[0].Trim(),
        };
        StatusTone = status.State switch
        {
            GitRepositoryState.UpToDate => StatusBadgeSeverity.Success,
            GitRepositoryState.Behind or GitRepositoryState.Diverged or GitRepositoryState.HasLocalChanges => StatusBadgeSeverity.Warning,
            GitRepositoryState.Ahead or GitRepositoryState.NotOnDefaultBranch or GitRepositoryState.DetachedHead
                or GitRepositoryState.NoUpstream => StatusBadgeSeverity.Info,
            _ => StatusBadgeSeverity.Error,
        };
        StatusText = status.TrackingRef is { } tracking ? $"{text} · {tracking}" : text;
    }
}

/// <summary>Uma worktree ligada ou um branch local do clone selecionado.</summary>
public sealed class GitItemRow : ExtensionItemViewModel
{
    public GitItemRow(string kind, string name, string details, string? worktreePath, string? branch, bool canRemove)
    {
        Title = name;
        Subtitle = details;
        StatusText = kind;
        WorktreePath = worktreePath;
        Branch = branch;
        CanRemove = canRemove;
    }

    public string? WorktreePath { get; }

    public string? Branch { get; }

    public bool CanRemove { get; }
}

/// <summary>Página Repositórios Git. Atualizar faz só fast-forward; remoções nunca são forçadas.</summary>
public sealed partial class GitRepositoriesViewModel : ExtensionPageViewModelBase
{
    private readonly IGitRepositoriesExtension _git;
    private readonly Func<string, string, Task<bool>> _confirm;

    public GitRepositoriesViewModel(IGitRepositoriesExtension git, Func<string, string, Task<bool>> confirm)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
        Title = "Repositórios Git";
        SearchPlaceholder = "Pesquisar repositórios";
        Actions.Add(new("Verificar todos", CheckAllCommand));
        Actions.Add(new("Atualizar (fast-forward)", UpdateAllCommand));
        Actions.Add(new("Adicionar pasta", new AsyncRelayCommand(PickAndAddAsync), IsPrimary: true));
        AddFilters(
            new("Repositórios", item => item is GitRepositoryRow),
            new("Worktrees e branches", item => item is GitItemRow));
        _updateOne = new AsyncRelayCommand<ExtensionItemViewModel>(UpdateOneAsync);
        _removeOne = new AsyncRelayCommand<ExtensionItemViewModel>(RemoveOneAsync);
    }

    private readonly AsyncRelayCommand<ExtensionItemViewModel> _updateOne;
    private readonly AsyncRelayCommand<ExtensionItemViewModel> _removeOne;

    /// <summary>Seletor de pasta, ligado pela view.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    private async Task PickAndAddAsync()
    {
        if (PickFolder is not null && await PickFolder() is { } path)
            await AddFolderAsync(path);
    }

    private Task UpdateOneAsync(ExtensionItemViewModel? item) => item is GitRepositoryRow row
        ? RunAsync(async () =>
        {
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            StatusMessage = result.Outcome == GitUpdateOutcome.Updated
                ? $"{row.Name} atualizado."
                : $"{row.Name} não precisou ou não permite fast-forward.";
        })
        : Task.CompletedTask;

    private Task RemoveOneAsync(ExtensionItemViewModel? item)
    {
        if (item is not GitItemRow row)
            return Task.CompletedTask;

        SelectedItem = row;
        return RemoveItemAsync();
    }

    protected override void OnCurrentSelected(ExtensionItemViewModel item)
    {
        if (item is GitRepositoryRow repository)
            Selected = repository;
        else if (item is GitItemRow row)
            SelectedItem = row;
    }

    private void Publish() => SetItems(Repositories.Cast<ExtensionItemViewModel>().Concat(Items));

    public ObservableCollection<GitRepositoryRow> Repositories { get; } = [];

    public ObservableCollection<GitItemRow> Items { get; } = [];

    [ObservableProperty]
    private GitRepositoryRow? _selected;

    [ObservableProperty]
    private GitItemRow? _selectedItem;

    private bool _loaded;

    /// <summary>Lê a lista e o estado local (sem rede) na primeira abertura.</summary>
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
    });

    public Task AddFolderAsync(string folder) => RunAsync(async () =>
    {
        var added = await _git.AddFolderAsync(folder);
        await ReloadAsync();
        StatusMessage = added == 0 ? "Nenhum clone novo nessa pasta." : $"{added} clone(s) adicionado(s).";
    });

    [RelayCommand]
    private Task CheckAllAsync() => RunAsync(async () =>
    {
        foreach (var row in Repositories.ToList())
        {
            StatusMessage = $"Buscando {row.Name}…";
            row.Apply(await _git.CheckAsync(row.Path));
        }

        StatusMessage = $"{Repositories.Count} clone(s) verificado(s).";
    });

    [RelayCommand]
    private Task UpdateAllAsync() => RunAsync(async () =>
    {
        var updated = 0;
        foreach (var row in Repositories.ToList())
        {
            StatusMessage = $"Atualizando {row.Name}…";
            var result = await _git.UpdateAsync(row.Path);
            row.Apply(result.Status);
            if (result.Outcome == GitUpdateOutcome.Updated)
                updated++;
        }

        StatusMessage = $"{updated} clone(s) atualizado(s). Os demais já estavam em dia ou não permitem fast-forward.";
    });

    [RelayCommand]
    private async Task RemoveFromListAsync()
    {
        if (Selected is not { } row)
            return;

        _git.Remove(row.Path);
        await RunAsync(ReloadAsync);
        StatusMessage = $"{row.Name} saiu da lista. A pasta não foi apagada.";
    }

    [RelayCommand]
    private async Task RemoveItemAsync()
    {
        if (Selected is not { } row || SelectedItem is not { CanRemove: true } item)
            return;

        var what = item.WorktreePath is not null ? $"a worktree em {item.WorktreePath}" : $"o branch {item.Branch}";
        if (!await _confirm("Remover", $"Remover {what} de {row.Name}? Alterações locais e commits não enviados são preservados: o git recusa a remoção."))
            return;

        await RunAsync(async () =>
        {
            var result = item.WorktreePath is not null
                ? await _git.RemoveWorktreeAsync(row.Path, item.WorktreePath)
                : await _git.DeleteBranchAsync(row.Path, item.Branch!);
            await LoadItemsAsync(row);
            StatusMessage = result.Success ? "Removido." : result.Output;
        });
    }

    partial void OnSelectedChanged(GitRepositoryRow? value) => _ = ShowSelectedAsync(value);

    private async Task ShowSelectedAsync(GitRepositoryRow? row)
    {
        try
        {
            await LoadItemsAsync(row);
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    private async Task LoadItemsAsync(GitRepositoryRow? row)
    {
        Items.Clear();
        Publish();
        if (row is null)
            return;

        var worktrees = await _git.ListWorktreesAsync(row.Path);
        var branches = await _git.ListBranchesAsync(row.Path);
        if (Selected != row)
            return;

        Items.Clear();
        var icon = IconRoot + "Symbols/branch_24_regular.svg";
        foreach (var tree in worktrees.Where(tree => !tree.IsMain))
        {
            var details = tree.IsLocked ? "travada"
                : tree.HasLocalChanges ? "com alterações locais"
                : tree.IsMerged ? "já no branch padrão"
                : "com commits próprios";
            Items.Add(new GitItemRow("Worktree", tree.Path, details, tree.Path, tree.Branch, !tree.IsLocked && !tree.HasLocalChanges) { Icon = icon });
        }

        foreach (var branch in branches)
        {
            var details = branch.IsDefault ? "branch padrão"
                : branch.WorktreePath is not null ? "em uso"
                : branch.IsMerged ? "já no branch padrão"
                : branch.UpstreamGone ? "remoto apagado"
                : "com commits próprios";
            Items.Add(new GitItemRow("Branch", branch.Name, details, null, branch.Name,
                !branch.IsDefault && branch.WorktreePath is null) { Icon = icon });
        }

        foreach (var item in Items.Where(item => item.CanRemove))
        {
            item.ActionLabel = "Remover";
            item.ItemActionCommand = _removeOne;
        }

        Publish();
    }

    private async Task ReloadAsync()
    {
        Selected = null;
        Repositories.Clear();
        foreach (var path in _git.LoadRepositories())
        {
            var row = new GitRepositoryRow(path)
            {
                Icon = IconRoot + "Symbols/branch_24_regular.svg",
                ActionLabel = "Atualizar",
                ItemActionCommand = _updateOne,
            };
            Repositories.Add(row);
            Publish();
            row.Apply(await _git.InspectAsync(path));
        }

        Publish();
        StatusMessage = Repositories.Count == 0 ? "Adicione uma pasta com clones git." : $"{Repositories.Count} clone(s).";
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
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
