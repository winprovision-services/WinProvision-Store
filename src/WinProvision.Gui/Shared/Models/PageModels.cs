// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages (PackagesPageViewModel.cs: ToolbarEntry, SourceTreeNode,
// PackagesPageData, SearchMode, PackageViewMode) — Copyright (c) 2025 Martí Climent — MIT License.
// Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
using System.ComponentModel;
using Avalonia.Collections;
using Avalonia.Controls;

namespace WinProvision.Gui.Shared.Models;

public enum SearchMode { Both, Name, Id, Exact, Similar }

public enum PackageViewMode { List = 0, Grid = 1, Icons = 2 }

/// <summary>Entrada da barra de ferramentas da página (botão, separador ou controle customizado).</summary>
public sealed record ToolbarEntry(
    Control Control,
    string IconName,
    string Label,
    Action? Invoke,
    Action<Control>? InvokeAt = null);

/// <summary>Trecho do subtítulo; <see cref="IsNumber"/> marca os números para destaque.</summary>
public sealed record SubtitleSegment(string Text, bool IsNumber);

/// <summary>Configuração estática de uma página de pacotes. Cada página informa a própria fonte de linhas.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707", Justification = "Nomes do contrato de configuração portado do UniGetUI.")]
public struct PackagesPageData
{
    public bool DisableAutomaticPackageLoadOnStart { get; set; }
    public bool MegaQueryBlockEnabled { get; set; }
    public bool PackagesAreCheckedByDefault { get; set; }
    public bool DisableSuggestedResultsRadio { get; set; }
    public bool DisableFilterOnQueryChange { get; set; }
    public bool DisableReload { get; set; }
    public bool RoleIsUpdateLike { get; set; }
    public bool ShowsPrices { get; set; }
    public bool ShowLastLoadTime { get; set; }

    /// <summary>Arte (PNG em Assets/Acessorios) do estado vazio sem busca.</summary>
    public string? NoPackages_ImageName { get; set; }

    /// <summary>Arte (PNG em Assets/Acessorios) exibida enquanto os pacotes carregam.</summary>
    public string? Loading_ImageName { get; set; }

    /// <summary>Consulta as linhas da página para a consulta informada (vazia = listar tudo).</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<PackageRow>>>? LoadRows { get; set; }

    /// <summary>
    /// Alternativa a <see cref="LoadRows"/>: cada item é a lista acumulada até ali. Essas páginas abrem ordenadas por
    /// relevância, que é a ordem em que as linhas chegam.
    /// </summary>
    public Func<string, CancellationToken, IAsyncEnumerable<IReadOnlyList<PackageRow>>>? StreamRows { get; set; }

    public string PageName { get; set; }
    public string PageTitle { get; set; }
    public string IconName { get; set; }

    public string NoPackages_BackgroundText { get; set; }
    public string NoPackages_SubtitleText_Base { get; set; }
    public string MainSubtitle_StillLoading { get; set; }
    public string NoMatches_BackgroundText { get; set; }
}

/// <summary>Nó da árvore de fontes (gerenciador → fonte). Substitui o TreeViewNode do WinUI.</summary>
public class SourceTreeNode : INotifyPropertyChanged
{
    public string? PackageName { get; set; }

    public string? PackageID { get; init; }

    public string? Version { get; init; }

    public string? Source { get; init; }

    /// <summary>Provedor dono do nó (para o ícone padronizado de <c>ProviderIcons</c>); nulo nas fontes filhas.</summary>
    public string? ProviderId { get; init; }

    /// <summary>Identifica o gerenciador ou a fonte entre reconstruções da árvore, para manter a seleção.</summary>
    public string? SelectionKey { get; init; }

    public AvaloniaList<SourceTreeNode> Children { get; } = new();

    public bool HasChildren => Children.Count > 0;

    public SourceTreeNode()
    {
        Children.CollectionChanged += (_, _) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasChildren)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _isSelected;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    private bool _isExpanded;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }
}
