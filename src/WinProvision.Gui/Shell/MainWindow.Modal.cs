// Porte adaptado da camada modal de UniGetUI.Avalonia.Views.MainWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
using Avalonia.Controls;
using Avalonia.Input;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Shell;

public partial class MainWindow : IModalHost
{
    // Um diálogo aberto de dentro de outro (confirmar, avisar) ganha uma camada própria; o de baixo continua montado.
    private readonly List<ModalContent> _modals = [];

    public async Task ShowModalAsync(ModalContent modal)
    {
        ArgumentNullException.ThrowIfNull(modal);

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(object? sender, EventArgs args) => completion.TrySetResult();

        var previousFocus = FocusManager?.GetFocusedElement() as Control;
        var layer = new ModalLayer(modal) { Margin = WindowDecorationMargin };
        _modals.Add(modal);
        modal.CloseRequested += Complete;
        try
        {
            MainContentRoot.IsHitTestVisible = false;
            TitleBarGrid.IsHitTestVisible = false;
            ModalStack.Children.Add(layer);
            await layer.AnimateAsync(opening: true);
            await completion.Task;
            await layer.AnimateAsync(opening: false);
        }
        finally
        {
            modal.CloseRequested -= Complete;
            layer.Release();
            ModalStack.Children.Remove(layer);
            _modals.Remove(modal);
            MainContentRoot.IsHitTestVisible = _modals.Count == 0;
            TitleBarGrid.IsHitTestVisible = _modals.Count == 0;
            previousFocus?.Focus();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && _modals.Count > 0)
        {
            e.Handled = true;
            _modals[^1].Close();
        }
    }
}
