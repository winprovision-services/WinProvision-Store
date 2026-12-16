using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell7.Bootstrap;
using WinProvision.Providers.PowerShell7.Catalog;
using WinProvision.Providers.PowerShell7.Installer;
using WinProvision.Providers.PowerShell7.Interop;
using WinProvision.Providers.PowerShell7.Inventory;

namespace WinProvision.Providers.PowerShell7.Orchestrator;

/// <summary>The only public entry point of the PowerShell 7.x domain.</summary>
public sealed class PowerShell7Orchestrator(
    PowerShell7Bootstrap bootstrap,
    PowerShell7Host host,
    PowerShell7Catalog catalog,
    PowerShell7Inventory inventory,
    PowerShell7Installer installer)
    : PowerShellModuleOrchestrator(Id, PowerShell7Identity.ModulesFolder, bootstrap, host, catalog, inventory, installer)
{
    public const string Id = PowerShell7Identity.ProviderId;
}
