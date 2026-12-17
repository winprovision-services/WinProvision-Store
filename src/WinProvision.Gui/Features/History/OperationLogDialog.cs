// Porte adaptado de UniGetUI.Avalonia.Infrastructure.OperationHistoryLogDialog — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinProvision.Gui.Shared.Dialogs;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

/// <summary>Mostra a saída completa de uma operação, com copiar e exportar. Numa operação em curso, acompanha ao vivo.</summary>
public static class OperationLogDialog
{
    private static string NoOutput => Localizer.T("No output was recorded for this operation.");

    public static async Task ShowAsync(Window owner, OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(run);
        var (body, editor) = Build(owner, Join(run.Output));

        void Update(OperationRun source) => Dispatcher.UIThread.Post(() =>
        {
            var text = Join(source.Output);
            editor.Text = text;
            editor.CaretIndex = text.Length;
        });

        run.Changed += Update;
        try
        {
            await ShowAsync(owner, run.Description.Name, body);
        }
        finally
        {
            run.Changed -= Update;
        }
    }

    public static Task ShowAsync(Window owner, string target, IReadOnlyList<string> output)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return ShowAsync(owner, target, Build(owner, Join(output)).Body);
    }

    private static Task ShowAsync(Window owner, string target, Grid body) => ModalDialog.ShowAsync<bool>(
        owner, string.Format(Localizer.T("Operation log — {0}"), target), close =>
        {
            var button = ModalDialog.Button("Fechar", () => close(true), accent: true);
            button.HorizontalAlignment = HorizontalAlignment.Right;
            ModalDialog.FocusWhenShown(button);
            Grid.SetRow(button, 2);
            body.Children.Add(button);
            return body;
        }, maxWidth: 780, maxHeight: 520, fitContent: false);

    private static string Join(IReadOnlyList<string> output) =>
        output.Count == 0 ? NoOutput : string.Join(Environment.NewLine, output);

    private static (Grid Body, TextBox Editor) Build(Window owner, string text)
    {
        var editor = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas,Cascadia Mono,monospace"),
            FontSize = 12,
        };

        var copy = new Button { Content = Localizer.T("Copy to clipboard") };
        copy.Click += async (_, _) =>
        {
            if (owner.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(editor.Text ?? "");
        };

        var export = new Button { Content = Localizer.T("Export to a file") };
        export.Click += async (_, _) =>
        {
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Localizer.T("Export log"),
                SuggestedFileName = Localizer.T("WinProvision Store log"),
                DefaultExtension = "txt",
                FileTypeChoices = [new FilePickerFileType("Texto") { Patterns = ["*.txt"] }],
            });
            if (file is not null)
                await File.WriteAllTextAsync(file.Path.LocalPath, editor.Text ?? "");
        };

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, export } };
        var body = new Grid
        {
            Margin = new Thickness(16, 4, 16, 16),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 10,
            Children = { toolbar, editor },
        };
        Grid.SetRow(editor, 1);
        return (body, editor);
    }
}
