using System.Text.Json;
using Microsoft.Management.Deployment;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    private static string SerializeCatalogMetadata(CatalogPackageMetadata metadata)
    {
        var data = new CatalogMetadataData(metadata.Locale, metadata.Publisher, metadata.PublisherUrl,
            metadata.PublisherSupportUrl, metadata.PrivacyUrl, metadata.Author, metadata.PackageName,
            metadata.PackageUrl, metadata.License, metadata.LicenseUrl, metadata.Copyright, metadata.CopyrightUrl,
            metadata.ShortDescription, metadata.Description, metadata.Tags.ToArray(),
            metadata.Agreements.Select(agreement => new AgreementData(agreement.Label, agreement.Text, agreement.Url)).ToArray(),
            metadata.Documentations.Select(document => new DocumentationData(document.DocumentLabel, document.DocumentUrl)).ToArray(),
            metadata.Icons.Select(icon => new CatalogIconData(icon.Url, icon.FileType.ToString(),
                icon.Resolution.ToString(), icon.Theme.ToString(), icon.Sha256)).ToArray(),
            metadata.ReleaseNotes, metadata.ReleaseNotesUrl, metadata.PurchaseUrl, metadata.InstallationNotes);
        return JsonSerializer.Serialize(data, PackageResultDataContext.Default.CatalogMetadataData);
    }

    private sealed record CatalogMetadataData(string Locale, string Publisher, string PublisherUrl, string PublisherSupportUrl,
        string PrivacyUrl, string Author, string PackageName, string PackageUrl, string License, string LicenseUrl,
        string Copyright, string CopyrightUrl, string ShortDescription, string Description, string[] Tags,
        AgreementData[] Agreements, DocumentationData[] Documents, CatalogIconData[] Icons, string ReleaseNotes,
        string ReleaseNotesUrl, string PurchaseUrl, string InstallationNotes);
    private sealed record AgreementData(string Label, string Text, string Url);
    private sealed record DocumentationData(string Label, string Url);
    private sealed record CatalogIconData(string Url, string FileType, string Resolution, string Theme, byte[] Sha256);
}
