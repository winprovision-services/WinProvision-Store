// Escrito para o WinProvision. Renderiza os ícones de provedor (SVG de traço + preenchimento) sem SkiaSharp.SVG.
using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using WinProvision.Gui.Shared.Models;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Ícone de um provedor (WinGet, Microsoft Store, Chocolatey, PowerShell), escolhido só pelo identificador em
/// <see cref="ProviderIcons"/>. Diferente do <see cref="SvgIcon"/>, respeita traço (stroke), largura, pontas
/// arredondadas, preenchimento e rotação, e é monocromático: usa a cor de texto do tema.
/// </summary>
public sealed class ProviderIcon : Control
{
    public static readonly StyledProperty<string?> ProviderIdProperty =
        AvaloniaProperty.Register<ProviderIcon, string?>(nameof(ProviderId));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<ProviderIcon>();

    public string? ProviderId
    {
        get => GetValue(ProviderIdProperty);
        set => SetValue(ProviderIdProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private static readonly IBrush DarkFg = new ImmutableSolidColorBrush(Color.Parse("#E8E8E8"));
    private static readonly IBrush LightFg = new ImmutableSolidColorBrush(Color.Parse("#1E1E1E"));

    private SvgDocument? _icon;

    static ProviderIcon()
    {
        AffectsRender<ProviderIcon>(ForegroundProperty, ProviderIdProperty);
    }

    public ProviderIcon()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ProviderIdProperty)
        {
            string? path = ProviderIcons.PathFor(change.NewValue as string);
            _icon = path is null ? null : SvgDocument.Load(path);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Application.Current is { } app) app.ActualThemeVariantChanged += OnThemeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Application.Current is { } app) app.ActualThemeVariantChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 24 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 24 : availableSize.Height);

    public override void Render(DrawingContext context)
    {
        if (_icon is null) return;

        IBrush brush = Foreground ?? (Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? DarkFg : LightFg);
        _icon.Draw(context, brush, Bounds.Size);
    }
}
