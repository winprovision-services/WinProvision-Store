// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.PackageWrapper — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
// Reescrito sobre os contratos do WinProvision (PackageIdentity, InstalledPackage, PackageSearchResult).
using WinProvision.Platform.Localization;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Providers;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Rótulo da fonte de um pacote (ex.: "winget", "msstore", nome do feed do Chocolatey).</summary>
[SuppressMessage("Naming", "CA1707", Justification = "AsString_DisplayName e o contrato de binding do XAML portado do UniGetUI.")]
public sealed class PackageSourceLabel(string providerId, string name)
{
    public string ProviderId { get; } = providerId;

    public string Name { get; } = name;

    public string AsString_DisplayName => Name == ProviderId
        ? ProviderDisplayNames.For(ProviderId)
        : $"{ProviderDisplayNames.For(ProviderId)}: {Name}";
}

/// <summary>Situação da operação em andamento sobre uma linha.</summary>
public enum PackageRowState
{
    Idle,
    Queued,
    Processing,
    AlreadyInstalled,
    Incompatible,
}

/// <summary>Linha de pacote independente de provedor, montada a partir dos contratos do motor.</summary>
public sealed class PackageRow
{
    public PackageRow(PackageIdentity identity, string name, string version, string? newVersion = null)
    {
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        Name = string.IsNullOrWhiteSpace(name) ? identity.PackageId : name;
        Version = version ?? "";
        NewVersion = string.IsNullOrWhiteSpace(newVersion) ? null : newVersion;
        Source = new PackageSourceLabel(identity.ProviderId, identity.Source ?? identity.ProviderId);
    }

    public PackageIdentity Identity { get; }

    public string Name { get; }

    public string Id => Identity.PackageId;

    public string Version { get; }

    /// <summary>Versão disponível, quando a linha vem de uma consulta de atualizações.</summary>
    public string? NewVersion { get; }

    public string NewVersionString => NewVersion ?? "";

    /// <summary>A Store só informa a versão depois de instalado; o texto abaixo ocupa o lugar dela.</summary>
    public static string AvailableOnceInstalled => Localizer.T("Available after installation");

    public static string LatestVersion => Localizer.T("Latest");

    /// <summary>Pacote da Microsoft Store, pelo provedor próprio ou pela fonte <c>msstore</c> do WinGet.</summary>
    public bool IsFromStore => Identity.ProviderId == WinProvision.Orchestration.ProviderIds.MicrosoftStore
        || string.Equals(Identity.Source, "msstore", StringComparison.OrdinalIgnoreCase);

    /// <summary>Texto exibido quando um pacote da Store vem sem versão; a <see cref="Version"/> em si não muda.</summary>
    public string? VersionPlaceholder { get; init; }

    public string VersionDisplay => IsFromStore && VersionPlaceholder is { } text && IsUnknown(Version) ? text : Version;

    public string NewVersionDisplay => IsFromStore && IsUnknown(NewVersion) ? LatestVersion : NewVersionString;

    private static bool IsUnknown(string? version) =>
        string.IsNullOrWhiteSpace(version) || version.Equals("Unknown", StringComparison.OrdinalIgnoreCase);

    public PackageSourceLabel Source { get; }

    /// <summary>Chave estável para deduplicação e reconciliação de linhas.</summary>
    public string RowKey => $"{Identity.ProviderId}|{Identity.Source}|{Identity.PackageId}";

    /// <summary>Caminho do ícone no <c>BoundedIconCache</c>, quando existir; nulo se o ícone ainda não foi obtido.</summary>
    public string? IconPath { get; set; }

    private PackageRowState _state;

    /// <summary>Na fila ou em processamento; a lista mostra o selo correspondente sobre o ícone.</summary>
    public PackageRowState State
    {
        get => _state;
        set
        {
            if (_state == value)
                return;

            _state = value;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? StateChanged;

    private DateTimeOffset? _releaseDate;

    /// <summary>Data de lançamento da versão nova, quando o provedor informa; preenchida depois do carregamento.</summary>
    public DateTimeOffset? ReleaseDate
    {
        get => _releaseDate;
        set
        {
            if (_releaseDate == value)
                return;

            _releaseDate = value;
            ReleaseDateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ReleaseDateChanged;

    /// <summary>Texto da coluna "Data de lançamento"; vazio quando o provedor não informa.</summary>
    public string ReleaseDateText => _releaseDate?.ToLocalTime().ToString("d", System.Globalization.CultureInfo.CurrentCulture) ?? "";

    /// <summary>Chave de ordenação textual (ticks com largura fixa); linhas sem data ficam primeiro.</summary>
    public string ReleaseDateSortKey => _releaseDate is { } date ? date.UtcTicks.ToString("D20", System.Globalization.CultureInfo.InvariantCulture) : "";

    /// <summary>Interpreta a data devolvida pelos provedores (ISO 8601 do WinGet, data e hora da PowerShell Gallery).</summary>
    public static DateTimeOffset? ParseReleaseDate(string? text) => ReleaseDates.Parse(text);

    private InstallerHostChange? _installerHostChange;

    /// <summary>Mudança de host do instalador em relação à versão instalada (WinGet); nulo quando não há ou não se sabe.</summary>
    public InstallerHostChange? InstallerHostChange
    {
        get => _installerHostChange;
        set
        {
            if (Equals(_installerHostChange, value))
                return;

            _installerHostChange = value;
            InstallerHostChangeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? InstallerHostChangeChanged;

    /// <summary>A verificação de host já rodou para esta linha (com ou sem mudança).</summary>
    public bool InstallerHostChecked { get; set; }

    public string AutomationName => $"{Name}, {Id}, {VersionDisplay}";

    /// <summary>Editor informado pelo provedor na busca; nulo quando não houver.</summary>
    public string? Publisher { get; init; }

    /// <summary>Descrição informada pelo provedor na busca; nulo quando não houver.</summary>
    public string? Description { get; init; }

    public static PackageRow FromSearch(PackageSearchResult result) =>
        new(result.Identity, result.Name, result.Version)
        {
            VersionPlaceholder = AvailableOnceInstalled,
            Publisher = result.Publisher,
            Description = result.Description,
        };

    public static PackageRow FromInstalled(InstalledPackage package) =>
        new(package.Identity, package.Name, package.InstalledVersion, package.AvailableVersion);
}

/// <summary>Envolve uma <see cref="PackageRow"/> com o estado de seleção e os textos exibidos na lista.</summary>
[SuppressMessage("Performance", "CA1822", Justification = "Propriedades de placeholder do contrato de binding; serão ligadas ao motor nos blocos 32b/32c.")]
public sealed partial class PackageWrapper : ObservableObject
{
    public PackageWrapper(PackageRow package)
    {
        Package = package ?? throw new ArgumentNullException(nameof(package));
        Package.StateChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(TagIconVisible));
            OnPropertyChanged(nameof(TagSymbolIconPath));
            OnPropertyChanged(nameof(TagBackdropIconPath));
        };
        Package.ReleaseDateChanged += (_, _) => OnPropertyChanged(nameof(ReleaseDateText));
        Package.InstallerHostChangeChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(InstallerHostChanged));
            OnPropertyChanged(nameof(InstallerHostChangeTooltip));
            OnPropertyChanged(nameof(ShowsNewVersionIcon));
            OnPropertyChanged(nameof(InstallerHostAutomationName));
        };
    }

    public PackageRow Package { get; }

    /// <summary>Disparado quando a caixa de seleção muda; a coleção usa para recalcular o estado geral.</summary>
    public event EventHandler? CheckedChanged;

    [ObservableProperty]
    private bool _isChecked;

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsCheckedChanged(bool value) => CheckedChanged?.Invoke(this, EventArgs.Empty);

    public string PackageName => Package.Name;

    public string CardVersionString => Package.VersionDisplay;

    public string VersionComboString => Package.VersionDisplay;

    public string VersionAutomationName => Package.VersionDisplay;

    public string NewVersionAutomationName => Package.NewVersionDisplay;

    public string NewVersionComboString => Package.NewVersionDisplay;

    public bool ShowsNewVersionIcon => Package.NewVersionDisplay.Length > 0 && !InstallerHostChanged;

    public bool ShowsReinstallIcon => false;

    public bool RequiresReinstallToUpdate => false;

    public string ReinstallTooltip => "";

    public string InstalledVersionTooltip => Package.VersionDisplay;

    public bool InstalledVersionIsUnverified => false;

    public bool InstallerHostChanged => Package.InstallerHostChange is not null;

    public string InstallerHostText => "";

    public string InstallerHostTooltip => "";

    public string InstallerHostChangeTooltip => Package.InstallerHostChange?.Describe() ?? "";

    public string InstallerHostAutomationName => InstallerHostChanged ? Localizer.T("Installer address changed") : "";

    public string DownloadSizeText => "";

    public string ReleaseDateText => Package.ReleaseDateText;

    public bool HasPrice => false;

    public string PriceText => "";

    private bool _iconRequested;

    /// <summary>
    /// Ícone do pacote, pedido na primeira vez que a lista o exibe. A linha não guarda o bitmap: quem o mantém é o LRU
    /// de <see cref="PackageIcons"/>, para a memória não crescer com o tamanho da lista.
    /// </summary>
    public IImage? IconBitmap
    {
        get
        {
            if (PackageIcons.Current is not { } icons || !InterfacePreferences.Current.ShowIcons)
                return null;
            if (icons.TryGet(Package) is { } bitmap)
                return bitmap;

            if (!_iconRequested)
            {
                _iconRequested = true;
                _ = LoadIconAsync(icons);
            }

            return null;
        }
    }

    public bool HasCustomIcon => IconBitmap is not null;

    private async Task LoadIconAsync(PackageIcons icons)
    {
        var bitmap = await icons.LoadAsync(Package);
        _iconRequested = false;
        if (bitmap is null)
            return;

        OnPropertyChanged(nameof(IconBitmap));
        OnPropertyChanged(nameof(HasCustomIcon));
    }

    public bool TagIconVisible => Package.State != PackageRowState.Idle;

    public string TagSymbolIconPath => Package.State switch
    {
        PackageRowState.Queued => "icon:object.history",
        PackageRowState.Processing => "icon:status.processing",
        PackageRowState.AlreadyInstalled => "icon:status.success",
        PackageRowState.Incompatible => "icon:status.warning",
        _ => "",
    };

    public string TagBackdropIconPath => TagIconVisible ? "icon:object.tag-backdrop" : "";

}
