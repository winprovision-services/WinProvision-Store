using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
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
        var ask = new ToggleSwitch { IsChecked = model.AskBeforeReceiving, OnContent = "", OffContent = "" };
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
                    Content = Page(Field("Destination folder:", folderRow),
                        Field("Ask before receiving files:", ask),
                        Field("Require PIN:", requirePin), pin),
                },
                new TabItem
                {
                    Header = Localizer.T("Network"),
                    Content = Page(
                        Field("Device alias:", alias),
                        Field("Port:", port),
                        Field("Start the server when the app opens:", autoStart)),
                },
            },
        };

        await ModalDialog.ShowAsync<bool>(anchor, Localizer.T("LAN settings"), close =>
        {
            var restore = ModalDialog.Button(Localizer.T("Restore defaults"), () =>
            {
                folder.Text = "";
                ask.IsChecked = true;
                requirePin.IsChecked = false;
                pin.Text = "";
                alias.Text = Environment.MachineName;
                port.Text = LanProtocol.DefaultPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
                autoStart.IsChecked = false;
            });
            var save = ModalDialog.Button(Localizer.T("Save and close"), async () =>
            {
                error.Text = await model.SaveOptionsAsync(alias.Text ?? "", port.Text ?? "", folder.Text ?? "",
                    requirePin.IsChecked == true, pin.Text ?? "", autoStart.IsChecked == true, ask.IsChecked == true);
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

    /// <summary>Aceitar ou recusar um envio. Fecha sozinho (recusando) quando o prazo ou o servidor encerra.</summary>
    public static async Task<bool> ConfirmIncomingAsync(Control anchor, LanIncomingRequest request, CancellationToken ct)
    {
        const int shown = 8;
        var lines = request.Files.Take(shown).Select(file => $"{file.FileName} ({Size(file.Size)})").ToList();
        if (request.Files.Count > shown)
            lines.Add($"{Localizer.T("and more:")} {request.Files.Count - shown}");
        var message = new TextBlock
        {
            Text = $"{request.Alias} ({request.Address}) {Localizer.T("wants to send you files:")}\n\n{string.Join('\n', lines)}",
            TextWrapping = TextWrapping.Wrap,
        };

        CancellationTokenRegistration registration = default;
        try
        {
            return await ModalDialog.ShowAsync<bool>(anchor, Localizer.T("Receive files?"), close =>
            {
                registration = ct.Register(() => Dispatcher.UIThread.Post(() => close(false)));
                var decline = ModalDialog.Button(Localizer.T("Decline"), () => close(false));
                ModalDialog.FocusWhenShown(decline);
                return ModalDialog.Confirmation(
                    message, ModalDialog.Button(Localizer.T("Accept"), () => close(true), accent: true), decline);
            }, ModalDialog.ConfirmationWidth);
        }
        finally
        {
            await registration.DisposeAsync();
        }
    }

    private static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.#} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.#} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0.#} KB",
        _ => $"{bytes} B",
    };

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
}
