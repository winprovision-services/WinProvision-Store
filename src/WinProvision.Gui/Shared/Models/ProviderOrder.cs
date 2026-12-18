// Ordem padrão dos provedores na interface. Escrito para o WinProvision.
using WinProvision.Orchestration;

namespace WinProvision.Gui.Shared.Models;

/// <summary>Ordem única de exibição: WinGet, Microsoft Store, PowerShell 5.x, PowerShell 7.x e Chocolatey; os demais vêm depois, em ordem alfabética.</summary>
public sealed class ProviderOrder : IComparer<string>
{
    public static readonly ProviderOrder Instance = new();

    private static int Rank(string id) => id switch
    {
        ProviderIds.WinGet => 0,
        ProviderIds.MicrosoftStore => 1,
        ProviderIds.WindowsPowerShell => 2,
        ProviderIds.PowerShell7 => 3,
        ProviderIds.Chocolatey => 4,
        _ => 5,
    };

    public int Compare(string? x, string? y)
    {
        int byRank = Rank(x ?? "").CompareTo(Rank(y ?? ""));
        return byRank != 0 ? byRank : StringComparer.OrdinalIgnoreCase.Compare(x, y);
    }
}
