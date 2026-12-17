using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell7.Interop;

namespace WinProvision.Providers.PowerShell7.Catalog;

/// <summary>PSResourceGet repositories.</summary>
public sealed class PowerShell7Catalog(PowerShell7Host host, NuGetLiteClient nuget)
    : PowerShellGalleryCatalog(PowerShell7Identity.ProviderId, host, nuget)
{
    protected override string ListSourcesScript =>
        "Get-PSResourceRepository | ForEach-Object { $_.Name + [char]9 + $_.Uri + [char]9 + $_.Trusted }";

    protected override string AddSourceScript(string nameLiteral, string urlLiteral) =>
        $"Register-PSResourceRepository -Name {nameLiteral} -Uri {urlLiteral}";

    protected override string RemoveSourceScript(string nameLiteral) => $"Unregister-PSResourceRepository -Name {nameLiteral}";

    protected override string ResetSourcesScript => "Register-PSResourceRepository -PSGallery -Force";
}
