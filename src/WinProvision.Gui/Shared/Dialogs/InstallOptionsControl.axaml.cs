// Porte de UniGetUI.Avalonia/Views/DialogPages/InstallOptionsControl.axaml.cs — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using WinProvision.Gui.Features.Manual;

namespace WinProvision.Gui.Shared.Dialogs;

public partial class InstallOptionsControl : UserControl
{
    private InstallOptionsViewModel ViewModel => (InstallOptionsViewModel)DataContext!;

    public InstallOptionsControl() => AvaloniaXamlLoader.Load(this);

    private async void SelectDir_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return;

        var results = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false });
        if (results is [{ } folder])
            ViewModel.LocationText = folder.TryGetLocalPath() ?? folder.Name;
    }

    private void KillProcessBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.OemComma)
        {
            e.Handled = true;
            ViewModel.AddKillProcessCommand.Execute(null);
        }
    }

    private void Manual_Click(object? sender, RoutedEventArgs e) =>
        _ = ManualOperations.LaunchAsync(this, ViewModel.Package, ViewModel.Effective(), ViewModel.Operation);
}
