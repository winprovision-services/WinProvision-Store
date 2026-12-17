// Um diálogo sobre a janela: fundo escurecido e cartão com título e botão de fechar. Porte adaptado do ModalLayer do
// UniGetUI — Copyright (c) 2025 Martí Climent — MIT License. Origem: https://github.com/Devolutions/UniGetUI.
using WinProvision.Platform.Localization;
using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using WinProvision.Gui.Shared.Dialogs;

namespace WinProvision.Gui.Shell;

internal sealed class ModalLayer : Grid
{
    private const double Inset = 96;

    private readonly ModalContent _modal;
    private readonly Border _surface;
    private readonly ContentControl _presenter;
    private bool _backdropPressed;

    public ModalLayer(ModalContent modal)
    {
        _modal = modal;
        Opacity = 0;
        this[!BackgroundProperty] = this.GetResourceObservable("SmokeFillColorDefaultBrush").ToBinding();

        var title = new TextBlock
        {
            Text = modal.Title,
            Margin = new Thickness(20, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 20,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var cross = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0.75,0.75 L9.25,9.25 M9.25,0.75 L0.75,9.25"),
            StrokeThickness = 1.25,
            StrokeLineCap = PenLineCap.Round,
            Width = 10,
            Height = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var close = new Button { Width = 46, Height = 28, VerticalAlignment = VerticalAlignment.Top, Content = cross };
        close.Classes.Add("caption");
        close.Classes.Add("caption-close");
        cross.Bind(Shape.StrokeProperty, close.GetObservable(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty));
        close.Click += (_, _) => _modal.Close();
        AutomationProperties.SetName(close, Localizer.T("Close"));
        ToolTip.SetTip(close, Localizer.T("Close"));
        SetColumn(close, 1);
        var header = new Grid
        {
            MinHeight = 48,
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children = { title, close },
        };

        _presenter = new ContentControl
        {
            Content = modal.View,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        SetRow(_presenter, 1);

        var outline = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            IsHitTestVisible = false,
            ZIndex = 10,
        };
        outline[!Border.BorderBrushProperty] = outline.GetResourceObservable("AppBorderBrush").ToBinding();
        SetRowSpan(outline, 2);

        _surface = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            BoxShadow = BoxShadows.Parse("0 8 32 0 #59000000"),
            Child = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { header, _presenter, outline } },
        };
        _surface[!Border.BackgroundProperty] = _surface.GetResourceObservable("AppDialogBackground").ToBinding();
        KeyboardNavigation.SetTabNavigation(_surface, KeyboardNavigationMode.Cycle);
        Children.Add(_surface);

        SizeChanged += (_, _) => UpdateSize();
    }

    /// <summary>Solta o conteúdo, para ele poder ser apresentado de novo.</summary>
    public void Release() => _presenter.Content = null;

    public async Task AnimateAsync(bool opening)
    {
        var scale = new ScaleTransform();
        _surface.RenderTransformOrigin = RelativePoint.Center;
        _surface.RenderTransform = scale;

        var duration = TimeSpan.FromMilliseconds(opening ? 180 : 120);
        var started = Stopwatch.GetTimestamp();
        double progress;
        do
        {
            progress = Math.Clamp(Stopwatch.GetElapsedTime(started) / duration, 0, 1);
            var eased = 1 - Math.Pow(1 - progress, 3);
            var visibility = opening ? eased : 1 - eased;
            Opacity = visibility;
            scale.ScaleX = scale.ScaleY = 1.06 - (0.06 * visibility);
            if (progress < 1)
                await Task.Delay(16);
        }
        while (progress < 1);
    }

    private void UpdateSize()
    {
        _surface.Width = Math.Min(_modal.MaxWidth, Math.Max(0, Bounds.Width - Inset));
        var height = Math.Min(_modal.MaxHeight, Math.Max(0, Bounds.Height - Inset));
        if (_modal.FitContent)
            _surface.MaxHeight = height;
        else
            _surface.Height = height;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _backdropPressed = ReferenceEquals(e.Source, this) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var pressed = _backdropPressed;
        _backdropPressed = false;
        if (pressed && e.InitialPressMouseButton == MouseButton.Left && !_surface.Bounds.Contains(e.GetPosition(this)))
        {
            e.Handled = true;
            _modal.Close();
        }
    }
}
