// Porte adaptado de UniGetUI.Avalonia — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Lightweight SVG icon renderer that uses Avalonia's native geometry engine
/// instead of SkiaSharp's SVG module (which is broken on some macOS configurations).
/// Supports single-path and multi-path SVGs with a uniform viewBox.
/// </summary>
public class SvgIcon : Control
{
    public SvgIcon()
    {
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
    }

    public static readonly StyledProperty<string?> PathProperty =
        AvaloniaProperty.Register<SvgIcon, string?>(nameof(Path));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<SvgIcon, IBrush?>(nameof(Foreground),
            defaultValue: null, inherits: true);

    public string? Path
    {
        get => GetValue(PathProperty);
        set => SetValue(PathProperty, value);
    }

    private IBrush? _localForeground;
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private SvgDocument? _icon;

    static SvgIcon()
    {
        AffectsRender<SvgIcon>(ForegroundProperty);
        AffectsMeasure<SvgIcon>(PathProperty);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnThemeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (Application.Current is { } app)
            app.ActualThemeVariantChanged -= OnThemeChanged;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty)
        {
            _localForeground = change.Priority < BindingPriority.Style
                ? change.NewValue as IBrush
                : null;
        }
        else if (change.Property == PathProperty)
        {
            _icon = change.NewValue is string { Length: > 0 } source ? SvgDocument.Load(source) : null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();

    private static readonly IBrush _darkFg = new ImmutableSolidColorBrush(Color.Parse("#E8E8E8"));
    private static readonly IBrush _lightFg = new ImmutableSolidColorBrush(Color.Parse("#1E1E1E"));

    private static IBrush LookupThemeForeground() =>
        Application.Current?.ActualThemeVariant == ThemeVariant.Dark
            ? _darkFg
            : _lightFg;

    protected override Size MeasureOverride(Size availableSize)
    {
        double w = double.IsInfinity(availableSize.Width) ? _icon?.Width ?? 24 : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? _icon?.Height ?? 24 : availableSize.Height;
        return new Size(w, h);
    }

    public override void Render(DrawingContext context) =>
        _icon?.Draw(context, _localForeground ?? LookupThemeForeground(), Bounds.Size);
}
