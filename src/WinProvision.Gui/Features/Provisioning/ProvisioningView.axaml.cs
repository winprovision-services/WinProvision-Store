using WinProvision.Gui.Shared.Dialogs;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Provisioning;

public partial class ProvisioningView : UserControl
{
    public ProvisioningView()
    {
        InitializeComponent();
        // Executar o perfil altera o sistema: confirma antes.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ProvisioningViewModel model)
                model.ConfirmRun = () => MessageDialog.ShowAsync(
                    this,
                    "Executar perfil",
                    "O perfil será aplicado agora e pode alterar programas, ajustes e o Windows. Deseja continuar?",
                    "Executar");
        };
    }
}
