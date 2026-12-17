using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell.Interop;

namespace WinProvision.Providers.PowerShell.Catalog;

/// <summary>PowerShellGet 2 repositories.</summary>
public sealed class WindowsPowerShellCatalog(WindowsPowerShellHost host, NuGetLiteClient nuget)
    : PowerShellGalleryCatalog(WindowsPowerShellIdentity.ProviderId, host, nuget)
{
    protected override string ListSourcesScript =>
        "Get-PSRepository | ForEach-Object { $_.Name + [char]9 + $_.SourceLocation + [char]9 + $_.InstallationPolicy }";

    protected override string AddSourceScript(string nameLiteral, string urlLiteral) =>
        $"Register-PSRepository -Name {nameLiteral} -SourceLocation {urlLiteral}";

    protected override string RemoveSourceScript(string nameLiteral) => $"Unregister-PSRepository -Name {nameLiteral}";

    protected override string ResetSourcesScript => "Register-PSRepository -Default";
}
