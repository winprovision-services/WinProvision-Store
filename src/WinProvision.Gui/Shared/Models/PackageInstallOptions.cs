// Opções de instalação e atualização escolhidas no diálogo (BLOCO-34). Escrito para o WinProvision.
using WinProvision.Contracts.Packages;

namespace WinProvision.Gui.Shared.Models;

/// <param name="Version">Versão exata a instalar; nulo instala a mais recente.</param>
/// <param name="Scope">Escopo pedido ao provedor.</param>
/// <param name="Silent">Instalação sem interface, quando o provedor suportar (padrão, como o motor).</param>
/// <param name="Force">Repete a operação mesmo que o provedor a considere desnecessária.</param>
/// <param name="CustomArguments">Argumentos extras repassados ao instalador; nulo quando não houver.</param>
public sealed record PackageInstallOptions(
    string? Version = null,
    PackageScope Scope = PackageScope.Default,
    bool Silent = true,
    bool Force = false,
    string? CustomArguments = null)
{
    public static PackageInstallOptions Default { get; } = new();

    /// <summary>Executar como administrador (menu do botão de ação); não é salvo.</summary>
    public bool RunElevated { get; init; }

    /// <summary>Remover os dados ao desinstalar; não é salvo.</summary>
    public bool RemoveData { get; init; }

    public InstallRequest ToInstallRequest(PackageRow row) =>
        new(
            row.Identity,
            string.IsNullOrWhiteSpace(Version) ? null : Version.Trim(),
            Scope,
            Silent,
            string.IsNullOrWhiteSpace(CustomArguments) ? null : CustomArguments.Trim(),
            Force)
        { RunElevated = RunElevated };

    public UninstallRequest ToUninstallRequest(PackageRow row) =>
        new(row.Identity, Silent: Silent) { RunElevated = RunElevated, RemoveData = RemoveData };
}
