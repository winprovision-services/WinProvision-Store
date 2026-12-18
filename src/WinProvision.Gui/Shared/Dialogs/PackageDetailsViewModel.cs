// Porte adaptado de UniGetUI.Avalonia.ViewModels.DialogPages.PackageDetailsViewModel — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Reescrito sobre PackageRow e PackageDetails (contratos do WinProvision): o original depende de IPackage e do UniGetUI.Core.
// Os rótulos seguem a ordem e o texto do original, traduzidos para pt-BR.
using WinProvision.Platform.Localization;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Dialogs;

[SuppressMessage("Performance", "CA1822", Justification = "Propriedades de texto são o contrato de binding do XAML portado do UniGetUI.")]
public sealed partial class PackageDetailsViewModel : ObservableObject
{
    /// <summary>Texto mostrado quando o provedor não informa um campo (o original usa "Not available").</summary>
    public static string NotAvailable => Localizer.T("Not available");

    public static string Loading => Localizer.T("Loading...");

    public PackageDetailsViewModel(PackageRow package, PackageDetailsActions actions)
    {
        Package = package ?? throw new ArgumentNullException(nameof(package));
        ArgumentNullException.ThrowIfNull(actions);
        Role = actions.Role;
        MainActionLabel = Role switch
        {
            PackageDetailsRole.Update when !string.IsNullOrWhiteSpace(package.NewVersion) && package.NewVersion != "Unknown" => string.Format(Localizer.T("Update to version {0}"), package.NewVersion),
            PackageDetailsRole.Update => Localizer.T("Update"),
            PackageDetailsRole.Uninstall => Localizer.T("Uninstall"),
            _ => Localizer.T("Install"),
        };
        _packageIcon = LoadIcon(package.IconPath);
    }

    public PackageRow Package { get; }

    public PackageDetailsRole Role { get; }

    public string PackageName => Package.Name;

    public string PackageId => Package.Id;

    public string SourceDisplay => string.IsNullOrWhiteSpace(Package.Source.Name)
        || Package.Source.Name.Equals(ProviderLabel(Package.Identity.ProviderId), StringComparison.OrdinalIgnoreCase)
            ? ProviderLabel(Package.Identity.ProviderId)
            : ProviderLabel(Package.Identity.ProviderId) + ": " + Package.Source.Name;

    public string MainActionLabel { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPackageIcon))]
    private Bitmap? _packageIcon;

    public bool HasPackageIcon => PackageIcon is not null;

    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Metadados completos vindos de <c>GetDetailsAsync</c>; nulo enquanto carrega ou se falhar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Tags))]
    [NotifyPropertyChangedFor(nameof(HasTags))]
    private PackageDetails? _details;

    /// <summary>Tamanho formatado do instalador, quando o servidor informa.</summary>
    [ObservableProperty]
    private string? _installerSize;

    public IReadOnlyList<string> Tags => Details?.Tags ?? [];

    public bool HasTags => Tags.Count > 0;

    public string VersionLabel => Role == PackageDetailsRole.Install ? Localizer.T("Version") : Localizer.T("Installed version");

    public string VersionDisplay => Role switch
    {
        PackageDetailsRole.Update when Package.NewVersionDisplay.Length > 0 => Package.VersionDisplay + " ➤ " + Package.NewVersionDisplay,
        PackageDetailsRole.Install => string.IsNullOrWhiteSpace(Details?.Version) ? Package.VersionDisplay : Details.Version,
        _ => Package.VersionDisplay,
    };

    public string LabelInstallationOptions => Localizer.T("Installation options");
    public string LabelSave => Localizer.T("Save");
    public string LabelMoreOptions => Localizer.T("More options");
    public string LabelContributorBanner => Localizer.T("This package has no screenshots available in WinProvision Store.");

    /// <summary>Rótulo de exibição de um provedor (identificador interno → nome comercial).</summary>
    public static string ProviderLabel(string providerId) => ProviderDisplayNames.For(providerId);

    private static Bitmap? LoadIcon(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            return new Bitmap(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
