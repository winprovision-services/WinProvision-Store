// Porte adaptado de UniGetUI (PowerShellPkgOperationHelper) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-60).
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell.Interop;

namespace WinProvision.Providers.PowerShell.Installer;

/// <summary><c>Install-Module</c>, <c>Update-Module</c> and <c>Uninstall-Module</c>.</summary>
public sealed class WindowsPowerShellInstaller(WindowsPowerShellHost host, IElevationService elevation)
    : PowerShellModuleInstaller(host, elevation)
{
    public override (string Cmdlet, IReadOnlyList<string> Arguments) BuildCommand(
        PowerShellModuleAction action, string packageId, PackageScope scope, string repository, string? version, bool force)
    {
        List<string> arguments = ["-Name", packageId, "-Force", "-Confirm:$false"];
        switch (action)
        {
            case PowerShellModuleAction.Install:
                // Only Install-Module accepts -Scope.
                arguments.AddRange(["-Repository", repository, "-Scope", scope == PackageScope.Machine ? "AllUsers" : "CurrentUser"]);
                if (version is not null)
                    arguments.AddRange(["-RequiredVersion", version]);
                return ("Install-Module", arguments);
            case PowerShellModuleAction.Upgrade:
                return ("Update-Module", arguments);
            default:
                if (version is null)
                    arguments.Add("-AllVersions");
                else
                    arguments.AddRange(["-RequiredVersion", version]);
                return ("Uninstall-Module", arguments);
        }
    }
}
