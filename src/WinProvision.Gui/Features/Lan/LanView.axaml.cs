using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WinProvision.Gui.Features.Lan;

public partial class LanView : UserControl
{
    public LanView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is not LanViewModel model)
            return;

        model.PickFiles = async () =>
        {
            if (TopLevel.GetTopLevel(this) is not { } top)
                return [];

            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true });
            return [.. files.Select(file => file.TryGetLocalPath()).OfType<string>()];
        };
        model.Rebuild();
    }
}
