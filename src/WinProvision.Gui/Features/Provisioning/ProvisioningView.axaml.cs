using WinProvision.Gui.Shared.Dialogs;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Provisioning;

public partial class ProvisioningView : UserControl
{
    public ProvisioningView()
    {
        InitializeComponent();
        // Executar o perfil altera o sistema: confirma antes.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not ProvisioningViewModel model)
                return;

            model.ConfirmRun = () => MessageDialog.ShowAsync(
                this,
                "Aplicar perfil",
                $"O perfil \"{model.SelectedProfile?.Name}\" será aplicado agora e pode alterar programas, ajustes e o Windows. Deseja continuar?",
                "Aplicar");
            model.PickFile = async () =>
            {
                if (TopLevel.GetTopLevel(this) is not { } top)
                    return null;

                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    FileTypeFilter = [new FilePickerFileType("Perfil JSON") { Patterns = ["*.json"] }],
                });
                return files.Count > 0 ? files[0].TryGetLocalPath() : null;
            };
        };
    }
}
