using WinProvision.Platform.Localization;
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
                Localizer.T("Apply profile"),
                string.Format(Localizer.T("The profile {0} will be applied now and may change programs, settings and Windows. Continue?"), "\"" + model.SelectedProfile?.Name + "\""),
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
