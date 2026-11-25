using System.Text.RegularExpressions;
using WinProvision.Core.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using WinProvision.Store.Services;
using WinProvision.Copy;
using WinProvision.Copy.Composition;

namespace WinProvision.Store.Controls;

/// <summary>Visualizador único da saída de uma operação, compartilhado pela fila e pelo histórico.</summary>
internal static class OperationOutputDialog
{
    public static async Task ShowAsync(XamlRoot? xamlRoot, string title, string? output, ICopyProvider texts, Describe describe,
        bool redactCopy = true, string? summary = null)
    {
        string raw = string.IsNullOrWhiteSpace(output)
            ? describe.EmptyState("operations").Title
            : output.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace("\n", "\r\n", StringComparison.Ordinal);
        var text = new TextBox
        {
            Text = raw,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinWidth = 520,
            MaxWidth = 680,
            MinHeight = 280,
            MaxHeight = 520,
            FontFamily = new FontFamily("Consolas")
        };
        var scroll = new ScrollViewer
        {
            Content = text,
            MinHeight = 280,
            MaxHeight = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var details = new Expander { Header = texts.Get(new("operation.details")), Content = scroll, IsExpanded = false };
        var panel = new StackPanel { Spacing = 8 };
        if (!string.IsNullOrWhiteSpace(summary))
            panel.Children.Add(new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(details);
        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = title,
            Content = panel,
            PrimaryButtonText = texts.Get(new("operations.output.copy")),
            CloseButtonText = texts.Get(new("operations.output.close")),
            DefaultButton = ContentDialogButton.Close
        };
        if (await ContentDialogCoordinator.ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
            package.SetText(redactCopy ? RedactForClipboard(output ?? string.Empty) : output ?? string.Empty);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        }
    }

    internal static string RedactForClipboard(string output)
    {
        string safe = SensitiveDataRedactor.Redact(output);
        return Regex.Replace(safe, @"(?i)([\\/]Users[\\/])[^\\/\r\n\x22]+", "$1[redacted]");
    }
}
