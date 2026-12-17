// Confirmação ou aviso no layout padrão dos diálogos (BLOCO-33, padronizado no BLOCO-89).
using WinProvision.Platform.Localization;
using Avalonia.Controls;
using Avalonia.Media;

namespace WinProvision.Gui.Shared.Dialogs;

public static class MessageDialog
{
    /// <summary>
    /// Sem <paramref name="confirmLabel"/> mostra só "OK" e devolve <c>false</c>. Com ele, devolve <c>true</c>
    /// quando o usuário confirma e <c>false</c> ao cancelar ou fechar o diálogo.
    /// </summary>
    public static Task<bool> ShowAsync(Control anchor, string title, string message, string? confirmLabel = null) =>
        ModalDialog.ShowAsync<bool>(anchor, title, close =>
        {
            var body = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
            var dismiss = ModalDialog.Button(confirmLabel is null ? "OK" : Localizer.T("Cancel"), () => close(false));
            ModalDialog.FocusWhenShown(dismiss);
            return confirmLabel is null
                ? ModalDialog.Confirmation(body, dismiss, null)
                : ModalDialog.Confirmation(body, ModalDialog.Button(confirmLabel, () => close(true), accent: true), dismiss);
        }, ModalDialog.ConfirmationWidth);
}
