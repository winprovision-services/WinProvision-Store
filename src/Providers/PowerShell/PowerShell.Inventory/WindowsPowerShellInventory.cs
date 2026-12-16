using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell.Interop;

namespace WinProvision.Providers.PowerShell.Inventory;

/// <summary>Modules installed through PowerShellGet (<c>Get-InstalledModule</c>).</summary>
public sealed class WindowsPowerShellInventory(WindowsPowerShellHost host, NuGetLiteClient nuget)
    : PowerShellModuleInventory(WindowsPowerShellIdentity.ProviderId, host, nuget)
{
    protected override string ListScript =>
        "Get-InstalledModule -ErrorAction SilentlyContinue | ForEach-Object "
        + "{ $_.Name + [char]9 + $_.Version + [char]9 + $_.Repository + [char]9 + $_.InstalledLocation }";
}
