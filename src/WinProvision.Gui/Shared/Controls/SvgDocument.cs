// Escrito para o WinProvision. Leitura e desenho de SVG (traço e preenchimento) sem SkiaSharp.SVG.
using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Único desenhista de ícones: <see cref="SvgIcon"/> e <see cref="ProviderIcon"/> passam por aqui.</summary>
internal sealed class SvgDocument
{
    private sealed record Shape(Geometry Geometry, double StrokeWidth, bool Fill, Matrix Transform);

    private static readonly ConcurrentDictionary<string, SvgDocument> Cache = new();

    private readonly IReadOnlyList<Shape> _shapes;

    private SvgDocument(IReadOnlyList<Shape> shapes, double width, double height) =>
        (_shapes, Width, Height) = (shapes, width, height);

    public double Width { get; }

    public double Height { get; }

    /// <summary><paramref name="source"/> é uma chave <c>icon:</c> do mapa ou um caminho avares://.</summary>
    public static SvgDocument Load(string source) => Cache.GetOrAdd(source, Parse);

    public void Draw(DrawingContext context, IBrush brush, Size bounds)
    {
        double scale = Math.Min(bounds.Width / Width, bounds.Height / Height);
        double offsetX = (bounds.Width - Width * scale) / 2;
        double offsetY = (bounds.Height - Height * scale) / 2;

        using var _ = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY));
        foreach (Shape shape in _shapes)
        {
            using var __ = context.PushTransform(shape.Transform);
            Pen? pen = shape.StrokeWidth > 0
                ? new Pen(brush, shape.StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round)
                : null;
            context.DrawGeometry(shape.Fill ? brush : null, pen, shape.Geometry);
        }
    }

    // ─── Leitura do SVG ──────────────────────────────────────────────────────
        private static SvgDocument Parse(string source)
    {
        var shapes = new List<Shape>();
        double width = 512, height = 512;
        try
        {
            using Stream stream = AssetLoader.Open(IconMap.Resolve(source));
            XElement root = XDocument.Load(stream).Root ?? throw new InvalidDataException("SVG vazio");
            if (root.Attribute("viewBox")?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 4 } vb)
            {
                width = Num(vb[2], width);
                height = Num(vb[3], height);
            }

            foreach (XElement el in root.Descendants().Where(e => !e.Ancestors().Any(a => a.Name.LocalName is "defs" or "clipPath")))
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
                shapes.Add(new Shape(geometry, strokeWidth, fill != "none", Transform(el.Attribute("transform")?.Value)));
            }
        }
        catch
        {
            // Recurso ausente ou ilegível: o ícone simplesmente não aparece.
        }
        return new SvgDocument(shapes, width, height);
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
