// Catálogo único dos ícones de provedor (arte própria do WinProvision). Escrito para o WinProvision.
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Models;

/// <summary>
/// Fonte única da verdade dos ícones que representam Chocolatey, WinGet, PowerShell e Microsoft Store na interface.
/// Nenhuma tela deve escolher outro ícone para esses ativos: use <see cref="PathFor"/> ou o controle <c>ProviderIcon</c>.
/// </summary>
public static class ProviderIcons
{
    /// <summary>Ids de ícone das extensões Office e Git (repositórios/clones). Sempre estes dois ícones.</summary>
    public const string Office = "extension:office";
    public const string Git = "extension:git";

    /// <summary>Ids de ícone do Windows Update e da placa de vídeo.</summary>
    public const string WindowsUpdate = "extension:windows-update";
    public const string Gpu = "hardware:gpu";

    /// <summary>Chave <c>icon:</c> do ícone do provedor, ou <c>null</c> quando ele não tem ícone próprio.</summary>
    public static string? PathFor(string? providerId) => providerId switch
    {
        ProviderIds.WinGet => "icon:brand.winget",
        ProviderIds.MicrosoftStore => "icon:brand.msstore",
        ProviderIds.Chocolatey => "icon:brand.chocolatey",
        ProviderIds.WindowsPowerShell or ProviderIds.PowerShell7 => "icon:brand.powershell",
        Office => "icon:brand.office",
        Git => "icon:brand.git",
        WindowsUpdate => "icon:brand.windows-update",
        Gpu => "icon:hardware.gpu",
        _ => null,
    };
}
