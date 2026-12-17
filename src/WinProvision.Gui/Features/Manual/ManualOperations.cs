// "Instalação/atualização/desinstalação manual". Porte adaptado de UniGetUI.Avalonia/Infrastructure/ManualInstallHelper.cs —
// Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using WinProvision.Contracts.Packages;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Gui.Shared.Models;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.Manual;

public enum ManualOperationKind
{
    Install,
    Update,
    Uninstall,
}

/// <summary>
/// Monta o comando da operação (com as opções do pacote), copia para a área de transferência e abre um terminal com ele
/// já digitado, sem executar. É o mesmo comportamento do UniGetUI.
/// </summary>
public static class ManualOperations
{
    /// <summary>Definido na composição do app.</summary>
    public static MultiProviderOrchestrator? Orchestrator { get; set; }

    /// <summary>Abre o terminal; os testes substituem.</summary>
    public static Func<string, bool> OpenTerminal { get; set; } = ManualTerminal.TryOpen;

    public static string Label(ManualOperationKind kind) => kind switch
    {
        ManualOperationKind.Update => "Atualização manual",
        ManualOperationKind.Uninstall => "Desinstalação manual",
        _ => "Instalação manual",
    };

    public static Task<OperationResult<string>> BuildCommandAsync(
        PackageRow package, InstallOptions options, ManualOperationKind kind)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(options);

        if (Orchestrator is not { } orchestrator)
            return Task.FromResult(OperationResults.Fail<string>(OperationErrorCode.NotSupported, "Operação manual indisponível."));

        return kind == ManualOperationKind.Uninstall
            ? orchestrator.BuildManualUninstallCommandAsync(options.ToUninstallRequest(package))
            : orchestrator.BuildManualInstallCommandAsync(
                (kind == ManualOperationKind.Update ? options with { Version = null } : options).ToInstallRequest(package),
                kind == ManualOperationKind.Update);
    }

    /// <summary>Menus e barras: usa as opções salvas do pacote.</summary>
    public static Task LaunchAsync(Control anchor, PackageRow? package, ManualOperationKind kind) =>
        package is null ? Task.CompletedTask : LaunchAsync(anchor, package, InstallOptionsStore.Load(package), kind);

    public static async Task LaunchAsync(
        Control anchor, PackageRow package, InstallOptions options, ManualOperationKind kind)
    {
        ArgumentNullException.ThrowIfNull(anchor);

        var command = await BuildCommandAsync(package, options, kind);
        if (command.Value is not { } line)
        {
            await MessageDialog.ShowAsync(anchor, Label(kind), command.Message ?? "Não foi possível montar o comando.");
            return;
        }

        // A área de transferência é a reserva caso o terminal não abra.
        var clipboard = TopLevel.GetTopLevel(anchor)?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(line);

        if (!OpenTerminal(line))
            await MessageDialog.ShowAsync(anchor, Label(kind),
                (clipboard is null ? "Não foi possível abrir o terminal. Execute:" : "Não foi possível abrir o terminal. O comando foi copiado:")
                + $"\n\n{line}");
    }
}
