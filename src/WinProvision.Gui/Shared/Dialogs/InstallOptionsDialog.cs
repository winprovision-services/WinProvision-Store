// Diálogo de opções de instalação, atualização ou desinstalação (BLOCO-34). Porte do InstallOptionsWindow do
// UniGetUI — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
// O conteúdo é o InstallOptionsControl, o mesmo usado dentro da janela de detalhes.
using WinProvision.Platform.Localization;
using Avalonia.Controls;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Features.Manual;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Dialogs;

/// <summary>O que o usuário decidiu: as opções e se a operação deve rodar agora.</summary>
public sealed record InstallOptionsChoice(InstallOptions Options, bool Proceed);

public static class InstallOptionsDialog
{
    /// <summary>
    /// "Salvar e fechar" grava sem executar; <paramref name="proceedLabel"/> grava e prossegue (nulo esconde o
    /// botão). Devolve <c>null</c> se o usuário dispensar o diálogo.
    /// </summary>
    public static Task<InstallOptionsChoice?> ShowAsync(Control anchor, PackageRow package, string? proceedLabel,
        InstallOptions? initial = null, ManualOperationKind kind = ManualOperationKind.Install)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(package);

        // Com opções iniciais (item de coleção), a escolha volta a quem chamou e não é salva por pacote.
        var model = new InstallOptionsViewModel(package, kind, initial);
        return ModalDialog.ShowAsync<InstallOptionsChoice>(anchor, model.DialogTitle, close =>
        {
            model.CloseRequested += (_, _) => close(null!);

            async Task FinishAsync(bool proceed)
            {
                var chosen = initial is null ? model.Effective() : model.Snapshot();
                try
                {
                    await model.SaveAsync();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await MessageDialog.ShowAsync(anchor, package.Name, Localizer.T("Could not save the options: ") + ex.Message);
                }

                close(new(chosen, proceed));
            }

            var save = ModalDialog.Button(Localizer.T("Save and close"), () => _ = FinishAsync(false));
            var proceed = proceedLabel is null
                ? null
                : ModalDialog.Button(proceedLabel, () => _ = FinishAsync(true), accent: true);
            ModalDialog.FocusWhenShown(proceed ?? save);
            return ModalDialog.Options(new InstallOptionsControl { DataContext = model }, save, proceed);
        });
    }
}
