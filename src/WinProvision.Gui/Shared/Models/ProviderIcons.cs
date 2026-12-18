// Catálogo único dos ícones de provedor (arte própria do WinProvision). Escrito para o WinProvision.
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Models;

/// <summary>
/// Fonte única da verdade dos ícones que representam Chocolatey, WinGet, PowerShell e Microsoft Store na interface.
/// Nenhuma tela deve escolher outro ícone para esses ativos: use <see cref="PathFor"/> ou o controle <c>ProviderIcon</c>.
/// </summary>
public static class ProviderIcons
{
    private const string Root = "avares://WinProvision.Gui/Assets/Icons/Providers/";

    /// <summary>Caminho avares:// do ícone do provedor, ou <c>null</c> quando ele não tem ícone próprio.</summary>
    public static string? PathFor(string? providerId) => providerId switch
    {
        ProviderIds.WinGet => Root + "winget.svg",
        ProviderIds.MicrosoftStore => Root + "msstore.svg",
        ProviderIds.Chocolatey => Root + "chocolatey.svg",
        ProviderIds.WindowsPowerShell or ProviderIds.PowerShell7 => Root + "powershell.svg",
        _ => null,
    };
}
