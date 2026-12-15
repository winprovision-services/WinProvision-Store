using Avalonia.Controls;
using Avalonia.Interactivity;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Features.Provisioning;

public partial class ProvisioningView : UserControl
{
    public ProvisioningView()
    {
        InitializeComponent();
    }

    /// <summary>A execução altera o sistema: pede confirmação antes de chamar o comando.</summary>
    private async void RunButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ProvisioningViewModel viewModel)
            return;

        var confirmed = await MessageDialog.ShowAsync(
            this,
            "Executar perfil",
            "O perfil será aplicado agora e pode alterar programas, ajustes e o Windows. Deseja continuar?",
            "Executar");
        if (confirmed)
            await viewModel.RunCommand.ExecuteAsync(null);
    }
}
