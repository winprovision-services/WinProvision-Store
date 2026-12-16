// Porte adaptado de UniGetUI.Avalonia.ViewModels.Pages.PackageWrapper — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-32a).
// Reescrito sobre os contratos do WinProvision (PackageIdentity, InstalledPackage, PackageSearchResult).
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Packages;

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

    public string AutomationName => $"{Name}, {Id}, {Version}";

    /// <summary>Editor informado pelo provedor na busca; nulo quando não houver.</summary>
    public string? Publisher { get; init; }

    /// <summary>Descrição informada pelo provedor na busca; nulo quando não houver.</summary>
    public string? Description { get; init; }

    public static PackageRow FromSearch(PackageSearchResult result) =>
        new(result.Identity, result.Name, result.Version)
        {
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

    public string CardVersionString => Package.Version;

    public string VersionComboString => Package.Version;

    public string VersionAutomationName => Package.Version;

    public string NewVersionAutomationName => Package.NewVersionString;

    public bool ShowsNewVersionIcon => Package.NewVersion is not null;

    public bool ShowsReinstallIcon => false;

    public bool RequiresReinstallToUpdate => false;

    public string ReinstallTooltip => "";

    public string InstalledVersionTooltip => Package.Version;

    public bool InstalledVersionIsUnverified => false;

    public bool InstallerHostChanged => false;

    public string InstallerHostText => "";

    public string InstallerHostTooltip => "";

    public string InstallerHostChangeTooltip => "";

    public string InstallerHostAutomationName => "";

    public string DownloadSizeText => "";

    public string ReleaseDateText => "";

    public bool HasPrice => false;

    public string PriceText => "";

    /// <summary>Ícone do pacote. Nulo por enquanto: o caminho do cache já chega em <c>PackageRow.IconPath</c>, mas a renderização do bitmap entra com a fonte de ícones.</summary>
    public IImage? IconBitmap => null;

    /// <summary>Ícone Fluent (MIT) da fonte: Microsoft Store ou gerenciador comum.</summary>
    public string SourceIconPath =>
        "avares://WinProvision.Gui/Assets/Symbols/"
        + (Package.Identity.ProviderId == WinProvision.Orchestration.ProviderIds.MicrosoftStore ? "store_microsoft_24_regular.svg" : "arrow_download_24_regular.svg");

    public bool HasCustomIcon => false;

    public bool TagIconVisible => Package.State != PackageRowState.Idle;

    public string TagSymbolIconPath => Package.State switch
    {
        PackageRowState.Queued => Symbols + "history_24_regular.svg",
        PackageRowState.Processing => Symbols + "arrow_sync_circle_24_regular.svg",
        PackageRowState.AlreadyInstalled => "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/checkmark_circle_20_regular.svg",
        PackageRowState.Incompatible => "avares://WinProvision.Gui/Assets/Icons/fluent/mcp/warning_20_regular.svg",
        _ => "",
    };

    public string TagBackdropIconPath => TagIconVisible ? Symbols + "tag_backdrop.svg" : "";

    private const string Symbols = "avares://WinProvision.Gui/Assets/Symbols/";
}
