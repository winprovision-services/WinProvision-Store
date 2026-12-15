// Porte adaptado de UniGetUI.Avalonia.Infrastructure.OperationHistoryLogDialog — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-38).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinProvision.Orchestration;

namespace WinProvision.Gui.Features.History;

/// <summary>Mostra a saída completa de uma operação, com copiar e exportar. Numa operação em curso, acompanha ao vivo.</summary>
public static class OperationLogDialog
{
    private const string NoOutput = "Nenhuma saída foi registrada para esta operação.";

    public static async Task ShowAsync(Window owner, OperationRun run)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(run);
        var (window, editor) = Build(owner, run.Description.Name, Join(run.Output));

        void Update(OperationRun source) => Dispatcher.UIThread.Post(() =>
        {
            var text = Join(source.Output);
            editor.Text = text;
            editor.CaretIndex = text.Length;
        });

        run.Changed += Update;
        try
        {
            await window.ShowDialog(owner);
        }
        finally
        {
            run.Changed -= Update;
        }
    }

    public static Task ShowAsync(Window owner, string target, IReadOnlyList<string> output)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return Build(owner, target, Join(output)).Window.ShowDialog(owner);
    }

    private static string Join(IReadOnlyList<string> output) =>
        output.Count == 0 ? NoOutput : string.Join(Environment.NewLine, output);

    private static (Window Window, TextBox Editor) Build(Window owner, string target, string text)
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
        var window = new Window
        {
            Title = $"Log da operação — {target}",
            Width = 780,
            Height = 520,
            MinWidth = 460,
            MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Icon = owner.Icon,
        };

        var copy = new Button { Content = "Copiar para a área de transferência" };
        copy.Click += async (_, _) =>
        {
            if (window.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(editor.Text ?? "");
        };

        var export = new Button { Content = "Exportar para um arquivo" };
        export.Click += async (_, _) =>
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Exportar log",
                SuggestedFileName = "Log do WinProvision Store",
                DefaultExtension = "txt",
                FileTypeChoices = [new FilePickerFileType("Texto") { Patterns = ["*.txt"] }],
            });
            if (file is not null)
                await File.WriteAllTextAsync(file.Path.LocalPath, editor.Text ?? "");
        };

        var close = new Button { Content = "Fechar", MinWidth = 100, HorizontalAlignment = HorizontalAlignment.Right };
        close.Classes.Add("accent");
        close.Click += (_, _) => window.Close();

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { copy, export } };
        var body = new Grid
        {
            Margin = new Thickness(16),
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            RowSpacing = 10,
            Children = { toolbar, editor, close },
        };
        Grid.SetRow(editor, 1);
        Grid.SetRow(close, 2);
        window.Content = body;
        return (window, editor);
    }
}
