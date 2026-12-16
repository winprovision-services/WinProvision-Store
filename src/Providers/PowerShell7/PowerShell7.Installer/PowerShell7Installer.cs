// Porte adaptado de UniGetUI (PowerShell7PkgOperationHelper) — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-60).
using WinProvision.Contracts.Packages;
using WinProvision.Core.Elevation;
using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell7.Interop;

namespace WinProvision.Providers.PowerShell7.Installer;

/// <summary><c>Install-PSResource</c>, <c>Update-PSResource</c> and <c>Uninstall-PSResource</c>.</summary>
public sealed class PowerShell7Installer(PowerShell7Host host, IElevationService elevation)
    : PowerShellModuleInstaller(host, elevation)
{
    public override (string Cmdlet, IReadOnlyList<string> Arguments) BuildCommand(
        PowerShellModuleAction action, string packageId, PackageScope scope, string repository, string? version, bool force)
    {
        List<string> arguments = ["-Name", packageId, "-Confirm:$false",
            "-Scope", scope == PackageScope.Machine ? "AllUsers" : "CurrentUser"];
        if (action == PowerShellModuleAction.Uninstall)
        {
            if (version is not null)
                arguments.AddRange(["-Version", version]);
            return ("Uninstall-PSResource", arguments);
        }

        arguments.AddRange(["-Repository", repository, "-TrustRepository", "-AcceptLicense"]);
        if (action == PowerShellModuleAction.Upgrade)
        {
            arguments.Add("-Force");
            return ("Update-PSResource", arguments);
        }

        if (version is not null)
            arguments.AddRange(["-Version", version]);
        if (force)
            arguments.Add("-Reinstall");
        return ("Install-PSResource", arguments);
    }
}
