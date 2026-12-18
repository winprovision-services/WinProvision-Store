using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>
/// Converte um SVG de traços (elementos <c>path</c> e <c>line</c> com <c>stroke-width</c>) em <see cref="IImage"/>.
/// O <see cref="SvgIcon"/> só desenha preenchimentos; as artes de Assets/Acessorios usam contorno. A cor do traço
/// vem do chamador, então a arte acompanha o tema em vez de usar o branco fixo do arquivo.
/// </summary>
public static class StrokeSvgImage
{
    private static readonly XNamespace Ns = "http://www.w3.org/2000/svg";

    public static IImage? Load(string uri, IBrush brush)
    {
        try
        {
            using Stream stream = AssetLoader.Open(new Uri(uri));
            XElement? svg = XDocument.Load(stream).Root;
            if (svg is null) return null;

            double width = 24, height = 24;
            string[] box = (svg.Attribute("viewBox")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (box.Length >= 4)
            {
                width = Number(box[2], width);
                height = Number(box[3], height);
            }

            var group = new DrawingGroup();
            // Retângulo invisível do tamanho do viewBox: fixa os limites da imagem, para a arte não esticar.
            group.Children.Add(new GeometryDrawing { Brush = Brushes.Transparent, Geometry = new RectangleGeometry(new Rect(0, 0, width, height)) });

            foreach (XElement el in svg.Descendants())
            {
                Geometry? geometry = el.Name == Ns + "path" && el.Attribute("d")?.Value is { Length: > 0 } d
                    ? Geometry.Parse(d)
                    : el.Name == Ns + "line"
                        ? new LineGeometry(new Point(Num(el, "x1"), Num(el, "y1")), new Point(Num(el, "x2"), Num(el, "y2")))
                        : null;
                if (geometry is null) continue;

                var pen = new Pen(brush, Num(el, "stroke-width", 1), lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
                group.Children.Add(new GeometryDrawing { Geometry = geometry, Pen = pen });
            }

            return new DrawingImage(group);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or System.Xml.XmlException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static double Num(XElement el, string name, double fallback = 0) => Number(el.Attribute(name)?.Value, fallback);

    private static double Number(string? text, double fallback) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : fallback;
}
