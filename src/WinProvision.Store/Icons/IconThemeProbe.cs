#if DEBUG
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace WinProvision.Store.Icons;

internal static class IconThemeProbe
{
    internal static void Attach(FrameworkElement root)
    {
        var command = new KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.F8,
            Modifiers = Windows.System.VirtualKeyModifiers.Control | Windows.System.VirtualKeyModifiers.Shift
        };
        command.Invoked += (_, args) =>
        {
            args.Handled = true;
            WriteSnapshot(root);
        };
        root.KeyboardAccelerators.Add(command);
    }

    private static void WriteSnapshot(FrameworkElement root)
    {
        string path = Path.Combine(Path.GetTempPath(), "WinProvision.IconThemeProbe.txt");
        var lines = new List<string> { $"--- {DateTimeOffset.Now:O} root={root.ActualTheme} ---" };
        var seen = new HashSet<DependencyObject>();

        void Walk(DependencyObject node)
        {
            if (!seen.Add(node) || node is UIElement { Visibility: Visibility.Collapsed }) return;
            if (node is AppIconElement icon) lines.Add(Describe(icon));
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }

        Walk(root);
        if (root.XamlRoot is { } xamlRoot)
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot))
                if (popup.Child is { } child) Walk(child);
        if (lines.Count == 1) lines.Add("FALHA: zero ícones na árvore visual");
        File.AppendAllLines(path, lines);
    }

    private static string Describe(AppIconElement icon)
    {
        Color? foreground = (icon.Foreground as SolidColorBrush)?.Color;
        var backgrounds = new List<Color>();
        bool disabled = false;
        bool selected = false;
        var surface = new List<string>();
        for (DependencyObject? parent = VisualTreeHelper.GetParent(icon); parent is not null;
             parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is FrameworkElement { Name.Length: > 0 } named) surface.Add(named.Name);
            disabled |= parent is Control { IsEnabled: false };
            selected |= parent is NavigationViewItem { IsSelected: true } or SelectorItem { IsSelected: true };
            Brush? brush = parent switch
            {
                Control control => control.Background,
                Panel panel => panel.Background,
                Border border => border.Background,
                _ => null
            };
            if (brush is SolidColorBrush solid)
            {
                Color color = solid.Color;
                color.A = (byte)Math.Round(color.A * solid.Opacity);
                backgrounds.Add(color);
                if (color.A == 255) break;
            }
            else if (brush is not null) break;
        }

        Color? background = null;
        foreach (Color layer in Enumerable.Reverse(backgrounds))
            background = layer.A == 255 ? layer : background is { } below ? Composite(layer, below) : null;
        double? contrast = foreground is { } fg && background is { } bg ? Contrast(Composite(fg, bg), bg) : null;
        string status = icon.Source is null || contrast < 3 ? "FALHA" : contrast is null ? "INDETERMINADO" : "OK";
        string state = disabled ? "desabilitado" : selected ? "selecionado" : "normal";
        return $"{status} key={icon.Key} theme={icon.ActualTheme} brush={foreground} background={background} state={state} loaded={icon.IsLoaded} source={icon.Source is not null} contrast={contrast?.ToString("F2", CultureInfo.InvariantCulture) ?? "?"} surface={string.Join("/", surface)}";
    }

    private static Color Composite(Color top, Color bottom)
    {
        double alpha = top.A / 255d;
        byte Blend(byte a, byte b) => (byte)Math.Round(a * alpha + b * (1 - alpha));
        return Color.FromArgb(255, Blend(top.R, bottom.R), Blend(top.G, bottom.G), Blend(top.B, bottom.B));
    }

    private static double Contrast(Color a, Color b)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        static double Luminance(Color color) => 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        double first = Luminance(a);
        double second = Luminance(b);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }
}
#endif
