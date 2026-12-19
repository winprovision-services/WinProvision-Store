using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Platform.LanDistribution;
using WinProvision.Platform.Localization;

namespace WinProvision.Gui.Features.Lan;

/// <summary>Diálogos da tela LAN: configurações e download de um arquivo compartilhado por outro dispositivo.</summary>
internal static class LanDialogs
{
    public static async Task SettingsAsync(Control anchor, LanViewModel model, Func<Task<string?>> pickFolder)
    {
        var folder = new TextBox { Text = model.ShareDirectory };
        var change = new Button { Content = Localizer.T("Change") };
        change.Click += async (_, _) => folder.Text = await pickFolder() ?? folder.Text;
        var requirePin = new ToggleSwitch { IsChecked = model.RequirePin, OnContent = "", OffContent = "" };
        var pin = new TextBox { Text = model.ServePin, PlaceholderText = "PIN", MaxLength = 16, PasswordChar = '•' };
        pin.IsVisible = model.RequirePin;
        requirePin.IsCheckedChanged += (_, _) => pin.IsVisible = requirePin.IsChecked == true;
        var alias = new TextBox { Text = model.DeviceAlias, MaxLength = 64 };
        var port = new TextBox { Text = model.ServePort, MaxLength = 5 };
        var autoStart = new ToggleSwitch { IsChecked = model.AutoStart, OnContent = "", OffContent = "" };
        var error = new TextBlock { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };

        var folderRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { folder, change } };
        Grid.SetColumn(change, 1);
        var tabs = new TabControl
        {
            MinHeight = 260,
            ItemsSource = new[]
            {
                new TabItem
                {
                    Header = Localizer.T("Receiving (tab)"),
                    Content = Page(Field("Destination folder:", folderRow), Field("Require PIN:", requirePin), pin),
                },
                new TabItem
                {
                    Header = Localizer.T("Network"),
                    Content = Page(
                        Field("Device alias:", alias),
                        Field("Port:", port),
                        Note("Discovery by other devices only works on port 53317."),
                        Field("Start the server when the app opens:", autoStart)),
                },
            },
        };

        await ModalDialog.ShowAsync<bool>(anchor, Localizer.T("LAN settings"), close =>
        {
            var restore = ModalDialog.Button(Localizer.T("Restore defaults"), () =>
            {
                folder.Text = "";
                requirePin.IsChecked = false;
                pin.Text = "";
                alias.Text = Environment.MachineName;
                port.Text = LanProtocol.DefaultPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
                autoStart.IsChecked = false;
            });
            var save = ModalDialog.Button(Localizer.T("Save and close"), async () =>
            {
                error.Text = await model.SaveOptionsAsync(alias.Text ?? "", port.Text ?? "", folder.Text ?? "",
                    requirePin.IsChecked == true, pin.Text ?? "", autoStart.IsChecked == true);
                if (error.Text is null)
                    close(true);
            }, accent: true);
            var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { restore, save } };
            Grid.SetColumn(save, 2);
            return new ScrollViewer
            {
                Content = new StackPanel { Margin = new Thickness(16, 4, 16, 16), Spacing = 8, Children = { tabs, error, footer } },
            };
        }, ModalDialog.OptionsWidth);
    }

    public static async Task PullAsync(Control anchor, LanViewModel model, LanPeerRow peer)
    {
        var name = new TextBox { PlaceholderText = Localizer.T("File name or SHA-256") };
        var pin = new TextBox { Text = model.PullPin, PlaceholderText = Localizer.T("PIN (if the destination requires it)") };
        var confirmed = await ModalDialog.ShowAsync<bool>(anchor, $"{Localizer.T("Get a file")} — {peer.Alias}", close =>
            ModalDialog.Confirmation(
                Page(name, pin),
                ModalDialog.Button(Localizer.T("Get"), () => close(true), accent: true),
                ModalDialog.Button(Localizer.T("Cancel"), () => close(false))),
            ModalDialog.ConfirmationWidth);
        if (!confirmed || string.IsNullOrWhiteSpace(name.Text))
            return;

        model.PullPin = pin.Text ?? "";
        await model.PullFromAsync(peer, name.Text);
    }

    private static StackPanel Page(params Control[] children)
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.AddRange(children);
        return panel;
    }

    private static StackPanel Field(string label, Control editor) => new()
    {
        Spacing = 4,
        Children = { new TextBlock { Text = Localizer.T(label) }, editor },
    };

    private static TextBlock Note(string text) =>
        new() { Text = Localizer.T(text), FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left };
}
