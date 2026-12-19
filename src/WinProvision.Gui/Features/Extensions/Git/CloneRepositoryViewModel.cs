using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WinProvision.Contracts.Git;
using WinProvision.Contracts.Operations;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>Um repositório da conta, como o modal mostra.</summary>
public sealed class GitHubRepositoryItem(GitHubRepository repository)
{
    public GitHubRepository Repository { get; } = repository;

    public string FullName => Repository.FullName;

    public string Visibility => Localizer.T(Repository.IsPrivate ? "Private" : "Public");

    public string Details => string.Join(" • ", new[]
    {
        Repository.Language,
        Repository.UpdatedAt is { } updated
            ? string.Format(Localizer.T("Updated {0}"), updated.ToLocalTime().ToString("d", CultureInfo.CurrentCulture))
            : null,
    }.Where(part => !string.IsNullOrEmpty(part)));
}

/// <summary>Modal Clonar repositório: URL/SSH ou GitHub, destino dinâmico, progresso e cancelamento.</summary>
public sealed partial class CloneRepositoryViewModel : ObservableObject
{
    private readonly IGitWorkspaceService _git;
    private readonly IGitHubRepoProvider _gitHub;
    private IReadOnlyList<GitHubRepositoryItem> _all = [];
    private CancellationTokenSource? _cloning;
    private bool _listed;

    public CloneRepositoryViewModel(IGitWorkspaceService git, IGitHubRepoProvider gitHub, string defaultFolder)
    {
        _git = git ?? throw new ArgumentNullException(nameof(git));
        _gitHub = gitHub ?? throw new ArgumentNullException(nameof(gitHub));
        _folder = defaultFolder;
        UpdatePlan();
    }

    /// <summary>Fecha o modal; com a pasta quando clonou, nulo quando desistiu.</summary>
    public Action<string?>? Close { get; set; }

    public Func<Task<string?>>? PickFolder { get; set; }

    public Func<string, Task>? OpenFolder { get; set; }

    public ObservableCollection<GitHubRepositoryItem> Repositories { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUrlTab))]
    private bool _isGitHubTab;

    [ObservableProperty] private string _url = "";
    [ObservableProperty] private string _folder = "";
    [ObservableProperty] private bool _submodules;
    [ObservableProperty] private bool _openWhenDone = true;
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private GitHubRepositoryItem? _selectedRepository;
    [ObservableProperty] private string _account = "";
    [ObservableProperty] private string _listMessage = "";
    [ObservableProperty] private string _destinationText = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _stage = "";
    [ObservableProperty] private double _percentage;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloneCommand))]
    private bool _canStart;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isCloning;

    public bool IsUrlTab => !IsGitHubTab;

    public bool IsIdle => !IsCloning;

    private GitCloneRequest Request =>
        new((IsGitHubTab ? SelectedRepository?.Repository.CloneUrl : Url) ?? "", Folder, Submodules);

    partial void OnUrlChanged(string value) => UpdatePlan();

    partial void OnFolderChanged(string value) => UpdatePlan();

    partial void OnIsGitHubTabChanged(bool value) => UpdatePlan();

    partial void OnSelectedRepositoryChanged(GitHubRepositoryItem? value) => UpdatePlan();

    partial void OnIsCloningChanged(bool value) => UpdatePlan();

    partial void OnFilterChanged(string value) => ApplyFilter();

    private void UpdatePlan()
    {
        var request = Request;
        var plan = _git.PlanClone(request);
        CanStart = plan.IsValid && !IsCloning;
        // Durante o clone o destino já está ocupado por nós mesmos: o texto não muda.
        if (IsCloning)
            return;

        DestinationText = plan.Destination is { } destination
            ? string.Format(Localizer.T(plan is { IsValid: true, DestinationExists: true }
                ? "Destination: {0} (folder ready)"
                : "Destination: {0}"), destination)
            : "";
        Message = plan.IsValid || request.Url.Length == 0 ? "" : plan.Error!;
    }

    [RelayCommand]
    private void ShowUrl() => IsGitHubTab = false;

    [RelayCommand]
    private Task ShowGitHubAsync()
    {
        IsGitHubTab = true;
        return _listed ? Task.CompletedTask : LoadRepositoriesAsync(refresh: false);
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadRepositoriesAsync(refresh: true);

    private async Task LoadRepositoriesAsync(bool refresh)
    {
        ListMessage = Localizer.T("Loading repositories…");
        var result = await _gitHub.ListAsync(refresh);
        if (result is not { IsSuccess: true, Value: { } list })
        {
            _all = [];
            _listed = false;
            Account = "";
            ListMessage = result.Message ?? "";
        }
        else
        {
            _listed = true;
            _all = [.. list.Repositories.Select(repository => new GitHubRepositoryItem(repository))];
            Account = string.Format(Localizer.T("@{0} • Connected"), list.Login);
            ListMessage = "";
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var selected = SelectedRepository;
        Repositories.Clear();
        foreach (var item in _all.Where(item => item.FullName.Contains(Filter, StringComparison.OrdinalIgnoreCase)
                     || item.Visibility.Contains(Filter, StringComparison.OrdinalIgnoreCase)))
        {
            Repositories.Add(item);
        }

        // Um item escondido pelo filtro não pode continuar sendo o que será clonado.
        SelectedRepository = selected is not null && Repositories.Contains(selected) ? selected : null;
    }

    [RelayCommand]
    private async Task ChangeFolderAsync()
    {
        if (PickFolder is not null && await PickFolder() is { } path)
            Folder = path;
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task CloneAsync()
    {
        var request = Request;
        using var cancellation = new CancellationTokenSource();
        _cloning = cancellation;
        IsCloning = true;
        Message = "";
        Stage = Localizer.T("Cloning…");
        Percentage = 0;
        try
        {
            var progress = new Progress<OperationProgress>(step =>
            {
                Stage = step.Stage;
                Percentage = step.Percentage ?? 0;
            });
            var result = await _git.CloneAsync(request, progress, cancellation.Token);
            IsCloning = false;
            if (result is { IsSuccess: true, Value: { } destination })
            {
                if (OpenWhenDone && OpenFolder is not null)
                    await OpenFolder(destination);
                Close?.Invoke(destination);
                return;
            }

            Message = result.Message ?? "";
        }
        catch (Exception ex)
        {
            IsCloning = false;
            Message = ex.Message;
        }
        finally
        {
            _cloning = null;
        }
    }

    /// <summary>Durante um clone, cancela o clone e mantém o modal; parado, fecha.</summary>
    [RelayCommand]
    private void Cancel()
    {
        if (IsCloning)
            Abort();
        else
            Close?.Invoke(null);
    }

    /// <summary>Também chamado quando o modal é dispensado pelo X, por Esc ou clicando fora.</summary>
    public void Abort() => _cloning?.Cancel();
}
