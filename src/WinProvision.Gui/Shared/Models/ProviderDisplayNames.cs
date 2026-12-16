// Nomes legíveis dos provedores para a interface (BLOCO-32-FIX3). Escrito para o WinProvision.
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Converte o identificador interno do provedor no nome comercial exibido ao usuário.</summary>
public static class ProviderDisplayNames
{
    public static string For(string providerId) => providerId switch
    {
        ProviderIds.WinGet => "WinGet",
        ProviderIds.MicrosoftStore => "Microsoft Store",
        ProviderIds.Chocolatey => "Chocolatey",
        ProviderIds.WindowsPowerShell => "PowerShell 5.x",
        ProviderIds.PowerShell7 => "PowerShell 7.x",
        "office" => "Office Deployment Tool",
        _ => providerId,
    };
}
