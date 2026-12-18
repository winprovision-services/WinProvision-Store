// Itens de navegação da barra lateral. Cada página é uma pasta em Features/ e é portada em seu próprio bloco.
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinProvision.Gui.Shell;

/// <summary>Item da barra lateral. <see cref="BadgeCount"/> mostra pendências, como as atualizações disponíveis.</summary>
public sealed partial class NavItem(string key, string title, string iconPath, string plannedBlock) : ObservableObject
{

    /// <summary>Identificador estável da página (ex.: "Discover").</summary>
    public string Key { get; } = key;

    /// <summary>Rótulo exibido na barra lateral (pt-BR).</summary>
    public string Title { get; } = title;

    /// <summary>Ícone Microsoft Fluent (MIT) em avares://.</summary>
    public string IconPath { get; } = iconPath;

    /// <summary>Quando definido, o item usa o <c>ProviderIcon</c> (ver <c>ProviderIcons</c>) no lugar de <see cref="IconPath"/>.</summary>
    public string? ProviderIconId { get; init; }

    public bool HasProviderIcon => ProviderIconId is not null;

    public bool HasSvgIcon => ProviderIconId is null;

    /// <summary>Bloco do roteiro que porta a página completa.</summary>
    public string PlannedBlock { get; } = plannedBlock;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    [NotifyPropertyChangedFor(nameof(BadgeText))]
    private int _badgeCount;

    /// <summary>Ponto sem número (ex.: coleção com alterações não salvas).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    [NotifyPropertyChangedFor(nameof(BadgeText))]
    private bool _showDot;

    public bool HasBadge => BadgeCount > 0 || ShowDot;

    public string BadgeText => BadgeCount > 0 ? (BadgeCount > 99 ? "99+" : BadgeCount.ToString(CultureInfo.CurrentCulture)) : ShowDot ? "•" : "";
}
