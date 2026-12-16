// Porte adaptado de UniGetUI (PowerShell7.InstalledListingCommand) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-60).
using WinProvision.Engine.Base.NuGet;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell7.Interop;

namespace WinProvision.Providers.PowerShell7.Inventory;

/// <summary>Resources installed through PSResourceGet, in both scopes.</summary>
public sealed class PowerShell7Inventory(PowerShell7Host host, NuGetLiteClient nuget)
    : PowerShellModuleInventory(PowerShell7Identity.ProviderId, host, nuget)
{
    protected override string ListScript =>
        "foreach ($scope in 'AllUsers', 'CurrentUser') { "
        + "try { Get-InstalledPSResource -Scope $scope | ForEach-Object "
        + "{ $_.Name + [char]9 + $_.Version + [char]9 + $_.Repository + [char]9 + $_.InstalledLocation } } "
        + "catch { if ($_.FullyQualifiedErrorId -notlike 'InstalledPackageNotFound,*') { throw } } }";
}
