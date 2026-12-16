using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Extensions;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>Um clone principal acompanhado.</summary>
public sealed partial class GitRepositoryRow(string path) : ObservableObject
{
    public string Path { get; } = path;

    public string Name { get; } = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));

    [ObservableProperty]
    private string _stateText = "Não verificado";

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
        StateText = status.TrackingRef is { } tracking ? $"{text} · {tracking}" : text;
    }
}

/// <summary>Uma worktree ligada ou um branch local do clone selecionado.</summary>
public sealed record GitItemRow(string Kind, string Name, string Details, string? WorktreePath, string? Branch, bool CanRemove);

/// <summary>Página Repositórios Git. Atualizar faz só fast-forward; remoções nunca são forçadas.</summary>
public sealed partial class GitRepositoriesViewModel : ObservableObject
{
    private readonly IGitRepositoriesExtension _git;
    private readonly Func<string, string, Task<bool>> _confirm;

    public GitRepositoriesViewModel(IGitRepositoriesExtension git, Func<string, string, Task<bool>> confirm)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _confirm = confirm ?? throw new ArgumentNullException(nameof(confirm));
    }

    public ObservableCollection<GitRepositoryRow> Repositories { get; } = [];

    public ObservableCollection<GitItemRow> Items { get; } = [];

    [ObservableProperty]
    private GitRepositoryRow? _selected;

    [ObservableProperty]
    private GitItemRow? _selectedItem;

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private bool _isBusy;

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
        if (row is null)
            return;

        var worktrees = await _git.ListWorktreesAsync(row.Path);
        var branches = await _git.ListBranchesAsync(row.Path);
        if (Selected != row)
            return;

        Items.Clear();
        foreach (var tree in worktrees.Where(tree => !tree.IsMain))
        {
            var details = tree.IsLocked ? "travada"
                : tree.HasLocalChanges ? "com alterações locais"
                : tree.IsMerged ? "já no branch padrão"
                : "com commits próprios";
            Items.Add(new GitItemRow("Worktree", tree.Path, details, tree.Path, tree.Branch, !tree.IsLocked && !tree.HasLocalChanges));
        }

        foreach (var branch in branches)
        {
            var details = branch.IsDefault ? "branch padrão"
                : branch.WorktreePath is not null ? "em uso"
                : branch.IsMerged ? "já no branch padrão"
                : branch.UpstreamGone ? "remoto apagado"
                : "com commits próprios";
            Items.Add(new GitItemRow("Branch", branch.Name, details, null, branch.Name,
                !branch.IsDefault && branch.WorktreePath is null));
        }
    }

    private async Task ReloadAsync()
    {
        Selected = null;
        Repositories.Clear();
        foreach (var path in _git.LoadRepositories())
        {
            var row = new GitRepositoryRow(path);
            Repositories.Add(row);
            row.Apply(await _git.InspectAsync(path));
        }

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
