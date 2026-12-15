// Porte adaptado da camada modal de UniGetUI.Avalonia.Views.MainWindow — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md.
// Um diálogo por vez: o original empilha vários, o que o WinProvision ainda não precisa.
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Shell;

public partial class MainWindow : IModalHost
{
    private const double ModalInset = 96;

    private ModalContent? _modal;
    private bool _modalBackdropPressed;

    public async Task ShowModalAsync(ModalContent modal)
    {
        ArgumentNullException.ThrowIfNull(modal);
        if (_modal is not null)
            return;

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(object? sender, EventArgs args) => completion.TrySetResult();

        var previousFocus = FocusManager?.GetFocusedElement() as Control;
        _modal = modal;
        modal.CloseRequested += Complete;
        ModalLayer.SizeChanged += ModalLayer_SizeChanged;
        try
        {
            MainContentRoot.IsHitTestVisible = false;
            TitleBarGrid.IsHitTestVisible = false;
            ModalTitle.Text = modal.Title;
            ModalPresenter.Content = modal.View;
            ModalLayer.IsVisible = true;
            UpdateModalSize();
            await AnimateModalAsync(opening: true);
            await completion.Task;
            await AnimateModalAsync(opening: false);
        }
        finally
        {
            modal.CloseRequested -= Complete;
            ModalLayer.SizeChanged -= ModalLayer_SizeChanged;
            ModalLayer.IsVisible = false;
            ModalPresenter.Content = null;
            MainContentRoot.IsHitTestVisible = true;
            TitleBarGrid.IsHitTestVisible = true;
            _modal = null;
            previousFocus?.Focus();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && _modal is not null)
        {
            e.Handled = true;
            _modal.Close();
        }
    }

    private void ModalLayer_SizeChanged(object? sender, SizeChangedEventArgs e) => UpdateModalSize();

    private void UpdateModalSize()
    {
        if (_modal is null)
            return;

        var width = ModalLayer.Bounds.Width > 0 ? ModalLayer.Bounds.Width : Bounds.Width;
        var height = ModalLayer.Bounds.Height > 0 ? ModalLayer.Bounds.Height : Bounds.Height;
        ModalSurface.Width = Math.Min(_modal.MaxWidth, Math.Max(0, width - ModalInset));
        ModalSurface.Height = Math.Min(_modal.MaxHeight, Math.Max(0, height - ModalInset));
    }

    private void ModalCloseButton_Click(object? sender, RoutedEventArgs e) => _modal?.Close();

    private void ModalLayer_PointerPressed(object? sender, PointerPressedEventArgs e) =>
        _modalBackdropPressed = ReferenceEquals(e.Source, ModalLayer)
            && e.GetCurrentPoint(ModalLayer).Properties.IsLeftButtonPressed;

    private void ModalLayer_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressedOnBackdrop = _modalBackdropPressed;
        _modalBackdropPressed = false;
        if (pressedOnBackdrop
            && e.InitialPressMouseButton == MouseButton.Left
            && !ModalSurface.Bounds.Contains(e.GetPosition(ModalLayer)))
        {
            e.Handled = true;
            _modal?.Close();
        }
    }

    private async Task AnimateModalAsync(bool opening)
    {
        var scale = new ScaleTransform();
        ModalSurface.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        ModalSurface.RenderTransform = scale;

        var duration = TimeSpan.FromMilliseconds(opening ? 180 : 120);
        var started = Stopwatch.GetTimestamp();
        double progress;
        do
        {
            progress = Math.Clamp(Stopwatch.GetElapsedTime(started) / duration, 0, 1);
            var eased = 1 - Math.Pow(1 - progress, 3);
            var visibility = opening ? eased : 1 - eased;
            ModalLayer.Opacity = visibility;
            scale.ScaleX = scale.ScaleY = 1.06 - (0.06 * visibility);
            if (progress < 1)
                await Task.Delay(16);
        }
        while (progress < 1);
    }
}
