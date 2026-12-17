using WinProvision.Engine.Base.PowerShell;
using WinProvision.Providers.PowerShell.Bootstrap;
using WinProvision.Providers.PowerShell.Catalog;
using WinProvision.Providers.PowerShell.Installer;
using WinProvision.Providers.PowerShell.Interop;
using WinProvision.Providers.PowerShell.Inventory;

namespace WinProvision.Providers.PowerShell.Orchestrator;

/// <summary>The only public entry point of the Windows PowerShell 5.x domain.</summary>
public sealed class WindowsPowerShellOrchestrator(
    WindowsPowerShellBootstrap bootstrap,
    WindowsPowerShellHost host,
    WindowsPowerShellCatalog catalog,
    WindowsPowerShellInventory inventory,
    WindowsPowerShellInstaller installer)
    : PowerShellModuleOrchestrator(Id, WindowsPowerShellIdentity.ModulesFolder, bootstrap, host, catalog, inventory, installer)
{
    public const string Id = WindowsPowerShellIdentity.ProviderId;
}
