// Porte adaptado de UniGetUI (BackupViewModel.AskForBackupSelectionAsync) — Copyright (c) 2025 Martí Climent — MIT License.
using Avalonia.Controls;
using Avalonia.Layout;
using WinProvision.Platform.CloudBackup;

namespace WinProvision.Gui.Shared.Dialogs;

/// <summary>Escolha de qual backup da nuvem restaurar (um por computador).</summary>
public static class BackupSelectionDialog
{
    public static async Task<CloudBackupEntry?> ShowAsync(Control anchor, IReadOnlyList<CloudBackupEntry> backups)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(backups);
        if (backups.Count == 0)
            return null;

        var list = new ComboBox
        {
            ItemsSource = backups.Select(backup => $"{backup.Key} ({Math.Max(1, backup.SizeBytes / 1024)} KB)").ToList(),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        return await ModalDialog.ShowAsync<CloudBackupEntry>(anchor, "Selecionar backup", close =>
        {
            ModalDialog.FocusWhenShown(list);
            return ModalDialog.Confirmation(
                list,
                ModalDialog.Button("Selecionar backup", () => close(backups[list.SelectedIndex]), accent: true),
                ModalDialog.Button("Cancelar", () => close(null!)));
        }, ModalDialog.ConfirmationWidth);
    }
}
