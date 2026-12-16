// Porte adaptado de UniGetUI (BackupViewModel.AskForBackupSelectionAsync) — Copyright (c) 2025 Martí Climent — MIT License.
using Avalonia;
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
        if (TopLevel.GetTopLevel(anchor) is not Window owner || backups.Count == 0)
            return null;

        var list = new ComboBox
        {
            ItemsSource = backups.Select(backup => $"{backup.Key} ({Math.Max(1, backup.SizeBytes / 1024)} KB)").ToList(),
            SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var window = new Window
        {
            Title = "Selecionar backup",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var cancel = new Button { Content = "Cancelar", MinWidth = 96 };
        cancel.Click += (_, _) => window.Close();
        var confirm = new Button { Content = "Selecionar backup", MinWidth = 96 };
        confirm.Classes.Add("accent");
        confirm.Click += (_, _) => window.Close(backups[list.SelectedIndex]);
        window.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                list,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, confirm },
                },
            },
        };
        return await window.ShowDialog<CloudBackupEntry?>(owner);
    }
}
