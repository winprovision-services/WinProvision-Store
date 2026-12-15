// Diálogo de detalhes do pacote (BLOCO-34). Porte do PackageDetailsWindow do UniGetUI (MIT).
using Avalonia.Controls;
using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

public enum PackageDetailsRole
{
    Install,
    Update,
    Uninstall,
}

/// <summary>
/// Ações ligadas aos detalhes. Cada página informa o papel e como executar a ação principal;
/// a tela não conhece provedores nem serviços.
/// </summary>
/// <param name="Role">Define o rótulo do botão principal e os itens do menu ao lado dele.</param>
/// <param name="ShowInstallOptions">Mostra a seção de opções de instalação.</param>
/// <param name="AllowVersion">Mostra o campo de versão exata dentro das opções.</param>
/// <param name="RunMainAction">Executa a ação principal com as opções escolhidas; nulo desativa o botão.</param>
/// <param name="LoadDetails">Consulta os metadados completos (<c>GetDetailsAsync</c>).</param>
public sealed record PackageDetailsActions(
    PackageDetailsRole Role,
    bool ShowInstallOptions,
    bool AllowVersion,
    Func<PackageInstallOptions, Task>? RunMainAction,
    Func<PackageIdentity, CancellationToken, Task<OperationResult<PackageDetails>>>? LoadDetails)
{
    /// <summary>Confirmação antes da ação (desinstalar); falso mantém os detalhes abertos sem fazer nada.</summary>
    public Func<Control, Task<bool>>? Confirm { get; init; }

    /// <summary>Baixa o instalador para a pasta escolhida; nulo esconde o link.</summary>
    public Func<PackageIdentity, string, CancellationToken, Task<OperationResult>>? DownloadInstaller { get; init; }
}

public static class PackageDetailsDialog
{
    /// <summary>Abre a janela de detalhes do pacote, modal à janela da página quando houver uma.</summary>
    public static Task ShowAsync(Control anchor, PackageRow package, PackageDetailsActions actions)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(actions);

        var window = new PackageDetailsWindow(package, actions);
        if (TopLevel.GetTopLevel(anchor) is not Window owner)
        {
            window.Show();
            return Task.CompletedTask;
        }

        return window.ShowDialog(owner);
    }
}
