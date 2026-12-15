// Itens de navegação da barra lateral. Cada página é uma pasta em Features/ e é portada em seu próprio bloco.
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WinProvision.Gui.Shell;

/// <summary>Item da barra lateral. <see cref="BadgeCount"/> mostra pendências, como as atualizações disponíveis.</summary>
public sealed partial class NavItem(string key, string title, string iconPath, string plannedBlock) : ObservableObject
{
    private static readonly IBrush BadgeAccent = new SolidColorBrush(Color.Parse("#0078D4"));

    /// <summary>Identificador estável da página (ex.: "Discover").</summary>
    public string Key { get; } = key;

    /// <summary>Rótulo exibido na barra lateral (pt-BR).</summary>
    public string Title { get; } = title;

    /// <summary>Ícone Microsoft Fluent (MIT) em avares://.</summary>
    public string IconPath { get; } = iconPath;

    /// <summary>Bloco do roteiro que porta a página completa.</summary>
    public string PlannedBlock { get; } = plannedBlock;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    [NotifyPropertyChangedFor(nameof(BadgeText))]
    [NotifyPropertyChangedFor(nameof(BadgeBackground))]
    private int _badgeCount;

    public bool HasBadge => BadgeCount > 0;

    public string BadgeText => BadgeCount > 0 ? (BadgeCount > 99 ? "99+" : BadgeCount.ToString(CultureInfo.CurrentCulture)) : "";

    public IBrush BadgeBackground => HasBadge ? BadgeAccent : Brushes.Transparent;
}
