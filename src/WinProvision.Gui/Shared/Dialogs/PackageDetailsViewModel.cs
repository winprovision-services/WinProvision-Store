// Porte adaptado de UniGetUI.Avalonia.ViewModels.DialogPages.PackageDetailsViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-34-DETAILS).
// Reescrito sobre PackageRow e PackageDetails (contratos do WinProvision): o original depende de IPackage e do UniGetUI.Core.
// Os rótulos seguem a ordem e o texto do original, traduzidos para pt-BR.
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Dialogs;

[SuppressMessage("Performance", "CA1822", Justification = "Propriedades de texto e de estado são o contrato de binding do XAML portado do UniGetUI.")]
public sealed partial class PackageDetailsViewModel : ObservableObject
{
    /// <summary>Texto mostrado quando o provedor não informa um campo (o original usa "Not available").</summary>
    public const string NotAvailable = "Não disponível";

    public PackageDetailsViewModel(PackageRow package, string mainActionLabel, bool showInstallOptions)
    {
        Package = package ?? throw new ArgumentNullException(nameof(package));
        MainActionLabel = mainActionLabel;
        ShowInstallOptions = showInstallOptions;
        PackageIcon = LoadIcon(package.IconPath);
        _tags = BuildTags(null);
    }

    public PackageRow Package { get; }

    public string PackageName => Package.Name;

    public string PackageId => Package.Id;

    public string SourceDisplay => ProviderLabel(Package.Identity.ProviderId);

    public string MainActionLabel { get; }

    /// <summary>Falso quando a ação não usa opções de instalação (ex.: desinstalar, ou itens de coleção).</summary>
    public bool ShowInstallOptions { get; }

    /// <summary>Ícone do pacote, quando o cache de ícones já tem um arquivo para ele; nulo mostra o ícone Fluent de fallback.</summary>
    public Bitmap? PackageIcon { get; }

    public bool HasPackageIcon => PackageIcon is not null;

    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Metadados completos vindos de <c>GetDetailsAsync</c>; nulo enquanto carrega ou se falhar.</summary>
    [ObservableProperty]
    private PackageDetails? _details;

    [ObservableProperty]
    private IReadOnlyList<string> _tags = [];

    public bool HasTags => Tags.Count > 0;

    // Capturas de tela não são fornecidas pelos provedores do WinProvision; a área mostra só o aviso.
    public bool HasScreenshots => false;

    public string Description => Details?.Description ?? Package.Description ?? NotAvailable;

    public string Publisher => Details?.Publisher ?? Package.Publisher ?? NotAvailable;

    public string License => Details?.License ?? NotAvailable;

    public string Homepage => Details?.Homepage ?? NotAvailable;

    public Uri? HomepageUri => Uri.TryCreate(Details?.Homepage, UriKind.Absolute, out var uri) ? uri : null;

    public bool HasHomepage => HomepageUri is not null;

    public string VersionText => Details?.Version ?? Package.Version;

    public string NewVersionText => Package.NewVersion ?? string.Empty;

    public bool HasNewVersion => !string.IsNullOrWhiteSpace(Package.NewVersion);

    public string ProviderText => ProviderLabel(Package.Identity.ProviderId);

    public string SourcesText =>
        Details?.Sources is { Count: > 0 } sources
            ? string.Join(", ", sources.Select(source => source.Name))
            : Package.Source.Name;

    // Rótulos fixos da interface, em pt-BR (equivalentes aos Label* do original).
    public string LabelVersion => "Versão";
    public string LabelNewVersion => "Nova versão";
    public string LabelHomepage => "Página inicial";
    public string LabelAuthor => "Autor";
    public string LabelPublisher => "Editor";
    public string LabelLicense => "Licença";
    public string LabelSource => "Gerenciador de pacotes";
    public string LabelPackageId => "ID do pacote";
    public string LabelManifest => "Manifesto";
    public string LabelInstallerType => "Tipo de instalador";
    public string LabelInstallerUrl => "URL do instalador";
    public string LabelInstallerHash => "SHA256 do instalador";
    public string LabelLastDownload => "Último download";
    public string LabelUpdateDate => "Última atualização";
    public string LabelDependencies => "Dependências";
    public string LabelReleaseNotes => "Notas da versão";
    public string LabelReleaseNotesUrl => "URL das notas da versão";
    public string LabelDownloadInstaller => "Baixar instalador";
    public string LabelInstallerNotAvailable => "Instalador não disponível";
    public string LabelNotAvailable => NotAvailable;
    public string LabelInstallationOptions => "Opções de instalação";
    public string LabelSave => "Salvar";
    public string LabelMoreOptions => "Mais opções";
    public string LabelLoading => "Carregando...";
    public string LabelContributorBanner =>
        "Este pacote não tem capturas de tela disponíveis no WinProvision Store.";

    /// <summary>Cuida das tags (provedor e licença) sempre que os detalhes mudam.</summary>
    partial void OnDetailsChanged(PackageDetails? value)
    {
        Tags = BuildTags(value);
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(Publisher));
        OnPropertyChanged(nameof(License));
        OnPropertyChanged(nameof(Homepage));
        OnPropertyChanged(nameof(HomepageUri));
        OnPropertyChanged(nameof(HasHomepage));
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(SourcesText));
    }

    partial void OnTagsChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasTags));

    private List<string> BuildTags(PackageDetails? details)
    {
        var tags = new List<string> { ProviderLabel(Package.Identity.ProviderId) };
        if (!string.IsNullOrWhiteSpace(details?.License))
            tags.Add(details.License);
        return tags;
    }

    /// <summary>Rótulo de exibição de um provedor (identificador interno → nome comercial).</summary>
    public static string ProviderLabel(string providerId) => providerId switch
    {
        ProviderIds.WinGet => "WinGet",
        ProviderIds.MicrosoftStore => "Microsoft Store",
        ProviderIds.Chocolatey => "Chocolatey",
        _ => providerId,
    };

    private static Bitmap? LoadIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            return new Bitmap(path);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
