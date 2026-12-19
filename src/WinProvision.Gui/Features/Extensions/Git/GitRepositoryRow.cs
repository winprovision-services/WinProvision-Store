using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Git;
using WinProvision.Gui.Shared.Controls;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Extensions.Git;

/// <summary>Um repositório da lista, com os selos de branch, alterações e sincronização.</summary>
public sealed class GitRepositoryRow : ExtensionItemViewModel
{
    public GitRepositoryRow(GitRepositorySummary summary)
    {
        Summary = summary;
        Title = summary.Name;
        Subtitle = summary.Path;
    }

    public GitRepositorySummary Summary { get; private set; }

    public IReadOnlyList<GitCleanupCandidate> Cleanup { get; private set; } = [];

    /// <summary>Arquivos que o usuário desmarcou: continuam fora do commit após uma releitura.</summary>
    internal HashSet<string> Unchecked { get; } = new(StringComparer.Ordinal);

    public string Path => Summary.Path;

    public string Name => Summary.Name;

    public string BranchText => Summary.Branch ?? Localizer.T("Detached HEAD");

    public string ChangesText => string.Format(Localizer.T("{0} change(s)"), Summary.Changes.Count);

    public string AheadText => $"↑ {Summary.Ahead}";

    public string BehindText => $"↓ {Summary.Behind}";

    public string CleanupText => string.Format(Localizer.T("{0} to clean"), Cleanup.Count);

    public bool HasChanges => Summary.HasChanges;

    public bool IsAhead => Summary.Ahead > 0;

    public bool IsBehind => Summary.IsBehind;

    public bool NeedsCleanup => Cleanup.Count > 0;

    public bool HasError => Summary.Error is not null;

    public string ErrorText => Summary.Error ?? "";

    public bool IsSynced => Summary is { Error: null, Upstream: not null, Ahead: 0, Behind: 0, HasChanges: false };

    public void Apply(GitRepositorySummary summary)
    {
        Summary = summary;
        OnPropertyChanged(string.Empty);
    }

    public void SetCleanup(IReadOnlyList<GitCleanupCandidate> cleanup)
    {
        Cleanup = cleanup;
        OnPropertyChanged(string.Empty);
    }
}

/// <summary>Um arquivo alterado, com a caixa que decide se entra no commit.</summary>
public sealed partial class GitChangeRow(GitFileChange change, bool isChecked) : ObservableObject
{
    [ObservableProperty] private bool _isChecked = isChecked;

    public GitFileChange Change { get; } = change;

    public string Path => Change.Path;

    public string Letter => Change.Kind switch
    {
        GitChangeKind.Added => "A",
        GitChangeKind.Deleted => "D",
        GitChangeKind.Renamed => "R",
        GitChangeKind.Untracked => "?",
        GitChangeKind.Conflicted => "!",
        _ => "M",
    };

    public bool IsNew => Change.Kind is GitChangeKind.Added or GitChangeKind.Untracked;

    public bool IsRemoved => Change.Kind is GitChangeKind.Deleted or GitChangeKind.Conflicted;
}
