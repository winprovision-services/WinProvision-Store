using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;
using WinProvision.Core.Services;

namespace WinProvision.Store.Icons;

internal sealed record RuntimeIcon(string Key, string Path, string Style, int Size, string ColorRole, string Category);
internal sealed record RuntimeIconAsset(string Path, string Category);
internal sealed record RuntimeIconManifest(int SchemaVersion, List<RuntimeIcon> Icons, List<RuntimeIconAsset> Assets, Dictionary<string, string> Aliases);

internal static class IconAssetRoot
{
    private static readonly string Root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Assets", "Icons")) + Path.DirectorySeparatorChar;

    internal static string Resolve(string relativePath)
    {
        string path = Path.GetFullPath(Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(Root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("IconPathOutsideRoot");
        return path;
    }
}

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(RuntimeIconManifest))]
internal partial class RuntimeIconJsonContext : JsonSerializerContext;

/// <summary>Owns manifest lookup and file-backed SVG loading for all functional icons.</summary>
internal static class AppIconCatalog
{
    private static readonly Lazy<RuntimeIconManifest> Manifest = new(LoadManifest);
    private static readonly Lazy<Dictionary<string, RuntimeIcon>> Icons = new(
        () => Manifest.Value.Icons.ToDictionary(icon => icon.Key, StringComparer.Ordinal));

    internal static string ResolveKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string key = value.Trim();
        RuntimeIconManifest manifest = Manifest.Value;
        if (Icons.Value.ContainsKey(key)) return key;
        return manifest.Aliases.TryGetValue(key, out string? resolved) ? resolved : string.Empty;
    }

    internal static RuntimeIcon Resolve(string key)
    {
        if (!Icons.Value.TryGetValue(key, out RuntimeIcon? icon))
            throw new KeyNotFoundException($"IconKeyNotFound: {key}");
        return icon;
    }

    internal static Style? FindStyle(ResourceDictionary resources, string key)
    {
        if (resources.TryGetValue(key, out object? value) && value is Style style) return style;
        for (int index = resources.MergedDictionaries.Count - 1; index >= 0; index--)
            if (FindStyle(resources.MergedDictionaries[index], key) is { } merged) return merged;
        return null;
    }

    private static RuntimeIconManifest LoadManifest()
    {
        string path = IconAssetRoot.Resolve("icon-manifest.json");
        using FileStream stream = File.OpenRead(path);
        RuntimeIconManifest? manifest = JsonSerializer.Deserialize(stream, RuntimeIconJsonContext.Default.RuntimeIconManifest);
        return manifest ?? throw new InvalidDataException($"IconManifestEmpty: {path}");
    }

    internal static AppIconElement Create(string? value)
    {
        var icon = new AppIconElement { Key = value ?? string.Empty };
        return icon;
    }
}

/// <summary>An ImageIcon that resolves its SVG file by semantic manifest key.</summary>
public sealed partial class AppIconElement : ImageIcon
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(
        nameof(Key), typeof(string), typeof(AppIconElement), new PropertyMetadata(string.Empty, OnKeyChanged));

    public string Key
    {
        get => (string)GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    private XamlRoot? _iconRoot;
    private SolidColorBrush? _foreground;
    private long _colorCallback;
    private bool _renderQueued;
    private double _scale;
    private int _loadVersion;

    public AppIconElement()
    {
        UseLayoutRounding = true;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        RegisterPropertyChangedCallback(ForegroundProperty, (_, _) =>
        {
            if (_iconRoot is null) return;
            ObserveForeground();
            QueueRender();
        });
    }

    private static void OnKeyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var icon = (AppIconElement)sender;
        icon.QueueRender();
    }

    private void OnLoaded(object sender, RoutedEventArgs args)
    {
        if (_iconRoot is not null) _iconRoot.Changed -= OnRootChanged;
        _iconRoot = XamlRoot;
        if (_iconRoot is null) return;
        _iconRoot.Changed += OnRootChanged;
        _scale = _iconRoot.RasterizationScale;
        ActualThemeChanged -= OnThemeChanged;
        ActualThemeChanged += OnThemeChanged;
        ObserveForeground();
        QueueRender();
    }

    private void OnUnloaded(object sender, RoutedEventArgs args)
    {
        if (_iconRoot is not null) _iconRoot.Changed -= OnRootChanged;
        _iconRoot = null;
        ActualThemeChanged -= OnThemeChanged;
        ObserveForeground();
        _loadVersion++;
    }

    private void OnRootChanged(XamlRoot root, XamlRootChangedEventArgs args)
    {
        double scale = root.RasterizationScale;
        if (scale == _scale) return;
        _scale = scale;
        QueueRender();
    }

    private void OnThemeChanged(FrameworkElement sender, object args) => QueueRender();

    private void ObserveForeground()
    {
        if (_foreground is not null)
            _foreground.UnregisterPropertyChangedCallback(SolidColorBrush.ColorProperty, _colorCallback);
        _foreground = _iconRoot is null ? null : Foreground as SolidColorBrush;
        if (_foreground is not null)
            _colorCallback = _foreground.RegisterPropertyChangedCallback(
                SolidColorBrush.ColorProperty, (_, _) => QueueRender());
    }

    private void QueueRender()
    {
        if (_iconRoot is null) return;
        _loadVersion++;
        if (_renderQueued) return;
        _renderQueued = DispatcherQueue.TryEnqueue(() =>
        {
            _renderQueued = false;
            if (_iconRoot is not null) _ = LoadAsync();
        });
    }

    private async Task LoadAsync()
    {
        int version = ++_loadVersion;
        try
        {
            string key = AppIconCatalog.ResolveKey(Key);
            if (key.Length == 0) throw new KeyNotFoundException($"IconKeyNotFound: {Key}");
            RuntimeIcon icon = AppIconCatalog.Resolve(key);
            Style style = AppIconCatalog.FindStyle(App.Current.Resources, $"AppIcon.{icon.ColorRole}")
                ?? throw new InvalidOperationException($"IconColorRoleNotFound: {icon.ColorRole}");
            if (Style != style)
            {
                Style = style;
                version = ++_loadVersion;
            }
            Width = icon.Size;
            Height = icon.Size;
            string path = IconAssetRoot.Resolve(icon.Path);
            int pixelSize = (int)Math.Round(icon.Size * _scale, MidpointRounding.AwayFromZero);
            SvgImageSource source = await IconSvgLoader.LoadAsync(path, icon.Style, (Foreground as SolidColorBrush)?.Color, pixelSize);
            if (version != _loadVersion) return;
            Source = source;
            if (ToolTipService.GetToolTip(this) is string error && error.StartsWith("IconLoadError:", StringComparison.Ordinal))
            {
                ClearValue(AutomationProperties.NameProperty);
                ClearValue(ToolTipService.ToolTipProperty);
            }
            Visibility = Visibility.Visible;
        }
        catch (Exception exception)
        {
            if (version != _loadVersion) return;
            CoreLog.Warning(exception, $"AppIconElement.LoadAsync key={Key}");
            AutomationProperties.SetName(this, $"IconLoadError: {Key}");
            ToolTipService.SetToolTip(this, $"IconLoadError: {Key}: {exception.Message}");
            Source = null;
            Visibility = Visibility.Visible;
        }
    }
}

/// <summary>Single file-reading and generic SVG color-role transformation specialist.</summary>
internal static class IconSvgLoader
{
    internal static async Task<SvgImageSource> LoadAsync(string path, string style, Windows.UI.Color? color, int pixelSize)
    {
        byte[] bytes = await File.ReadAllBytesAsync(path);
        if (style is "regular" or "original" && color is { } paint)
            bytes = Recolor(bytes, paint);
        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(bytes);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        stream.Seek(0);
        var source = new SvgImageSource
        {
            RasterizePixelWidth = pixelSize,
            RasterizePixelHeight = pixelSize
        };
        SvgImageSourceLoadStatus status = await source.SetSourceAsync(stream);
        if (status != SvgImageSourceLoadStatus.Success)
            throw new InvalidDataException($"IconSvgDecodeFailed: {path}: {status}");
        return source;
    }

    private static byte[] Recolor(byte[] bytes, Windows.UI.Color color)
    {
        using var input = new MemoryStream(bytes, writable: false);
        using XmlReader reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        XDocument document = XDocument.Load(reader, LoadOptions.None);
        string value = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        XElement root = document.Root ?? throw new InvalidDataException("IconSvgRootMissing");
        if (root.Attribute("fill") is null) root.SetAttributeValue("fill", value);
        foreach (XElement element in root.DescendantsAndSelf())
        {
            foreach (XAttribute attribute in element.Attributes().Where(attribute => attribute.Name.LocalName is "fill" or "stroke"))
                if (!IsPreservedPaint(attribute.Value)) attribute.Value = value;

            XAttribute? style = element.Attribute("style");
            if (style is not null)
                style.Value = string.Join(';', style.Value.Split(';').Select(declaration =>
                {
                    string[] pair = declaration.Split(':', 2);
                    return pair.Length == 2 && pair[0].Trim() is "fill" or "stroke" && !IsPreservedPaint(pair[1].Trim())
                        ? $"{pair[0]}:{value}"
                        : declaration;
                }));
        }
        if (color.A != byte.MaxValue)
        {
            XNode[] contents = root.Nodes().ToArray();
            root.RemoveNodes();
            root.Add(new XElement(root.Name.Namespace + "g",
                new XAttribute("opacity", FormattableString.Invariant($"{color.A / 255d:0.###}")),
                contents));
        }
        return System.Text.Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting));
    }

    private static bool IsPreservedPaint(string value) => value.Equals("none", StringComparison.OrdinalIgnoreCase) ||
        value.StartsWith("url(", StringComparison.OrdinalIgnoreCase);
}

public sealed partial class IconKeyExtension : MarkupExtension
{
    public AppIconKey Key { get; set; }

    protected override object ProvideValue() => IconKeys.All[(int)Key];
}

[MarkupExtensionReturnType(ReturnType = typeof(IconElement))]
public sealed partial class AppIcon : MarkupExtension
{
    public string Key { get; set; } = string.Empty;
    public double? Width { get; set; }
    public double? Height { get; set; }
    public double? Opacity { get; set; }
    public Brush? Foreground { get; set; }
    public Thickness? Margin { get; set; }
    public Visibility? Visibility { get; set; }
    public HorizontalAlignment? HorizontalAlignment { get; set; }
    public VerticalAlignment? VerticalAlignment { get; set; }

    protected override object ProvideValue()
    {
        AppIconElement icon = AppIconCatalog.Create(Key);
        if (Width is double width) icon.Width = width;
        if (Height is double height) icon.Height = height;
        if (Opacity is double opacity) icon.Opacity = opacity;
        if (Foreground is Brush foreground) icon.Foreground = foreground;
        if (Margin is Thickness margin) icon.Margin = margin;
        if (Visibility is Visibility visibility) icon.Visibility = visibility;
        if (HorizontalAlignment is HorizontalAlignment horizontal) icon.HorizontalAlignment = horizontal;
        if (VerticalAlignment is VerticalAlignment vertical) icon.VerticalAlignment = vertical;
        return icon;
    }
}

internal static class AppIconFactory
{
    internal static AppIconElement Create(string? key) => AppIconCatalog.Create(key);
}
