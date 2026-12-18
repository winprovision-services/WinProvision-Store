// Escrito para o WinProvision. Renderiza os ícones de provedor (SVG de traço + preenchimento) sem SkiaSharp.SVG.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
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

    private sealed record Shape(Geometry Geometry, double StrokeWidth, bool Fill, Matrix Transform);

    private sealed record Parsed(IReadOnlyList<Shape> Shapes, double Width, double Height);

    private static readonly ConcurrentDictionary<string, Parsed> Cache = new();
    private static readonly IBrush DarkFg = new ImmutableSolidColorBrush(Color.Parse("#E8E8E8"));
    private static readonly IBrush LightFg = new ImmutableSolidColorBrush(Color.Parse("#1E1E1E"));

    private Parsed? _parsed;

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
            _parsed = path is null ? null : Cache.GetOrAdd(path, Parse);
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
        if (_parsed is not { } icon) return;

        IBrush brush = Foreground ?? (Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? DarkFg : LightFg);
        double scale = Math.Min(Bounds.Width / icon.Width, Bounds.Height / icon.Height);
        double offsetX = (Bounds.Width - icon.Width * scale) / 2;
        double offsetY = (Bounds.Height - icon.Height * scale) / 2;

        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY));
        foreach (Shape shape in icon.Shapes)
        {
            using var __ = context.PushTransform(shape.Transform);
            Pen? pen = shape.StrokeWidth > 0
                ? new Pen(brush, shape.StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
                : null;
            context.DrawGeometry(shape.Fill ? brush : null, pen, shape.Geometry);
        }
    }

    // ─── Leitura do SVG ──────────────────────────────────────────────────────
    private static readonly XNamespace Ns = "http://www.w3.org/2000/svg";

    private static Parsed Parse(string uri)
    {
        var shapes = new List<Shape>();
        double width = 512, height = 512;
        try
        {
            using Stream stream = AssetLoader.Open(new Uri(uri));
            XElement root = XDocument.Load(stream).Root ?? throw new InvalidDataException("SVG vazio");
            if (root.Attribute("viewBox")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 4 } vb)
            {
                width = Num(vb[2], width);
                height = Num(vb[3], height);
            }

            foreach (XElement el in root.Descendants())
            {
                Geometry? geometry = el.Name.LocalName switch
                {
                    "path" when el.Attribute("d")?.Value is { Length: > 0 } d => Geometry.Parse(d),
                    "line" => new LineGeometry(new Point(Num(el, "x1"), Num(el, "y1")), new Point(Num(el, "x2"), Num(el, "y2"))),
                    "rect" => new RectangleGeometry(new Rect(Num(el, "x"), Num(el, "y"), Num(el, "width"), Num(el, "height")),
                        Num(el, "rx"), Num(el, "ry") is var ry and > 0 ? ry : Num(el, "rx")),
                    "ellipse" => new EllipseGeometry(new Rect(Num(el, "cx") - Num(el, "rx"), Num(el, "cy") - Num(el, "ry"),
                        Num(el, "rx") * 2, Num(el, "ry") * 2)),
                    "circle" => new EllipseGeometry(new Rect(Num(el, "cx") - Num(el, "r"), Num(el, "cy") - Num(el, "r"),
                        Num(el, "r") * 2, Num(el, "r") * 2)),
                    _ => null,
                };
                if (geometry is null) continue;

                string? fill = Inherited(el, "fill");
                string? stroke = Inherited(el, "stroke");
                double strokeWidth = stroke is { Length: > 0 } && stroke != "none" ? Num(Inherited(el, "stroke-width") ?? "1", 1) : 0;
                shapes.Add(new Shape(geometry, strokeWidth, fill is { Length: > 0 } && fill != "none", Transform(el.Attribute("transform")?.Value)));
            }
        }
        catch
        {
            // Recurso ausente ou ilegível: o ícone simplesmente não aparece.
        }
        return new Parsed(shapes, width, height);
    }

    /// <summary>Valor do atributo no próprio elemento ou no ancestral mais próximo que o define.</summary>
    private static string? Inherited(XElement el, string name) =>
        el.AncestorsAndSelf().Select(e => e.Attribute(name)?.Value).FirstOrDefault(v => v is not null);

    private static double Num(XElement el, string name) => Num(el.Attribute(name)?.Value, 0);

    private static double Num(string? text, double fallback) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : fallback;

    /// <summary>Suporta <c>rotate(ângulo cx cy)</c>, o único transform usado pelos ícones.</summary>
    private static Matrix Transform(string? text)
    {
        if (text is null || !text.StartsWith("rotate(", StringComparison.Ordinal)) return Matrix.Identity;
        double[] n = text[7..text.IndexOf(')')].Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Num(s, 0)).ToArray();
        if (n.Length == 0) return Matrix.Identity;
        double cx = n.Length > 2 ? n[1] : 0, cy = n.Length > 2 ? n[2] : 0;
        return Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(n[0] * Math.PI / 180) * Matrix.CreateTranslation(cx, cy);
    }
}
