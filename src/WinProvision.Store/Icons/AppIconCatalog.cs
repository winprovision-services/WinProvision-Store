using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Dispatching;
using WinProvision.Store.Icons.Generated;

namespace WinProvision.Store.Icons;

/// <summary>Creates Fluent paths from semantic keys and applies theme-aware role brushes.</summary>
internal static class AppIconCatalog
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["Alert"] = "action.alert", ["Apps"] = "action.apps", ["AppsList"] = "action.apps-list",
        ["ArrowClockwise"] = "action.refresh", ["ArrowClockwiseDashes"] = "action.refresh", ["ArrowSync"] = "action.sync",
        ["ChevronDown"] = "action.chevron-down", ["ChevronLeft"] = "action.chevron-left", ["ChevronRight"] = "action.chevron-right", ["ChevronUp"] = "action.chevron-up",
        ["Clipboard"] = "action.clipboard", ["Clock"] = "action.clock", ["Cloud"] = "action.cloud", ["Code"] = "action.code",
        ["Database"] = "action.database", ["Delete"] = "action.delete", ["Dismiss"] = "action.dismiss", ["Filter"] = "action.filter",
        ["Grid"] = "action.grid", ["History"] = "action.history", ["LinkMultiple"] = "action.link", ["MoreHorizontal"] = "action.more",
        ["PaintBrush"] = "action.paint", ["Pause"] = "action.pause", ["Person"] = "action.person", ["Search"] = "action.search",
        ["Settings"] = "action.settings", ["Shield"] = "action.shield", ["TextBulletList"] = "action.list", ["Box"] = "action.box",
        ["ArrowDownload"] = "action.download", ["ArrowExport"] = "action.export", ["ArrowImport"] = "action.import", ["Collections"] = "action.collections",
        ["Add"] = "action.add", ["AddCircle"] = "action.add", ["SelectAllOn"] = "action.select-all", ["Checkmark"] = "status.success", ["CheckmarkCircle"] = "status.success", ["CircleLine"] = "status.neutral",
        ["Prohibited"] = "status.prohibited", ["ErrorCircle"] = "status.error", ["ArrowSyncCircle"] = "status.sync", ["Info"] = "action.info",
        ["Terminal"] = "action.terminal", ["WindowConsole"] = "action.terminal", ["Ignore"] = "action.ignore", ["EyeOff"] = "action.ignore", ["Restore"] = "action.undo", ["ArrowUndo"] = "action.undo", ["Save"] = "action.save",
        ["Copy"] = "action.copy", ["OpenFolder"] = "action.open-folder", ["Play"] = "status.play", ["Desktop"] = "action.desktop",
        ["Document"] = "action.document", ["Folder"] = "action.folder", ["Repeat"] = "action.repeat", ["DocumentSearch"] = "action.document-search",
        ["packageFallback"] = "action.box", ["discover"] = "action.apps", ["updates"] = "action.sync", ["installed"] = "action.box",
        ["collections"] = "action.collections", ["office"] = "action.apps", ["settings"] = "action.settings", ["details"] = "action.info",
        ["openFolder"] = "action.open-folder", ["history"] = "action.history", ["megaphone"] = "action.info", ["update"] = "action.sync",
        ["infoCircle"] = "action.info", ["dismissCircle"] = "action.dismiss", ["refresh"] = "action.refresh", ["install"] = "action.download",
        ["uninstall"] = "action.delete", ["download"] = "action.download", ["export"] = "action.export", ["import"] = "action.import",
        ["collection"] = "action.collections", ["selectAll"] = "action.select-all", ["cancel"] = "action.dismiss", ["terminal"] = "action.terminal",
        ["ignore"] = "action.ignore", ["restore"] = "action.undo", ["collectionAdd"] = "action.add", ["save"] = "action.save", ["delete"] = "action.delete",
        ["local"] = "action.desktop", ["package"] = "action.box", ["manager"] = "action.settings",
        ["success"] = "status.success", ["warning"] = "status.warning", ["error"] = "status.error", ["info"] = "action.info",
        ["DismissCircle"] = "action.dismiss", ["Megaphone"] = "action.info", ["Globe"] = "action.other",
        ["CheckmarkCircle24"] = "status.success", ["CircleLine24"] = "status.neutral", ["Prohibited24"] = "status.prohibited",
        ["ErrorCircle24"] = "status.error", ["ArrowSyncCircle24"] = "status.sync"
    };

    internal static string ResolveKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string trimmed = value.Trim();
        if (AppIcons.All.ContainsKey(trimmed)) return trimmed;
        return Aliases.TryGetValue(trimmed, out string? key) ? key : string.Empty;
    }

    internal static void Apply(PathIcon icon, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            icon.Data = null;
            icon.Width = 0;
            icon.Height = 0;
            icon.Visibility = Visibility.Collapsed;
            return;
        }
        string key = ResolveKey(value);
        if (!AppIcons.All.TryGetValue(key, out AppIconDefinition? definition))
        {
#if DEBUG
            throw new KeyNotFoundException($"Chave de ícone inexistente: '{value ?? "(nula)"}'.");
#else
            icon.Data = null;
            icon.Width = 0;
            icon.Height = 0;
            icon.Visibility = Visibility.Collapsed;
            return;
#endif
        }

        AppIconPath[] paths = AppIconGeometryData.All[key];
        string fillRule = paths[0].FillRule == AppIconFillRule.evenodd ? "F1" : "F0";
        string data = string.Join(' ', paths.Select(path => path.Data));
        Geometry geometry = Geometry.Parse($"{fillRule} {data}");

        string styleKey = $"AppIcon.{definition.ColorRole}";
        if (FindStyle(Application.Current.Resources, styleKey) is { } style)
        {
            // Geometry instances belong to their original XAML tree in WinUI. Parse a
            // fresh instance per icon so it is never reparented from a shared cache.
            icon.Data = geometry;
            icon.Width = definition.Size;
            icon.Height = definition.Size;
            icon.Style = style;
            icon.Visibility = Visibility.Visible;
            return;
        }
        throw new InvalidOperationException($"O estilo de cor '{styleKey}' não foi carregado.");
    }

    private static Style? FindStyle(ResourceDictionary resources, string key)
    {
        if (resources.TryGetValue(key, out object? value) && value is Style style) return style;
        for (int index = resources.MergedDictionaries.Count - 1; index >= 0; index--)
            if (FindStyle(resources.MergedDictionaries[index], key) is { } mergedStyle) return mergedStyle;
        return null;
    }

    internal static PathIcon Create(string? value)
    {
        var icon = new AppIconElement();
        icon.Key = value ?? string.Empty;
        return icon;
    }
}

/// <summary>PathIcon that resolves semantic keys, including keys bound from existing catalogs.</summary>
public sealed partial class AppIconElement : PathIcon
{
    public static readonly DependencyProperty KeyProperty = DependencyProperty.Register(
        nameof(Key), typeof(string), typeof(AppIconElement), new PropertyMetadata(string.Empty, OnKeyChanged));

    public string Key
    {
        get => (string)GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    private static void OnKeyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        AppIconElement icon = (AppIconElement)sender;
        if (!icon.IsLoaded)
        {
            icon.Loaded -= OnIconLoaded;
            icon.Loaded += OnIconLoaded;
            return;
        }
        DispatcherQueue.GetForCurrentThread()?.TryEnqueue(() => AppIconCatalog.Apply(icon, icon.Key));
    }

    private static void OnIconLoaded(object sender, RoutedEventArgs args)
    {
        AppIconElement icon = (AppIconElement)sender;
        icon.Loaded -= OnIconLoaded;
        AppIconCatalog.Apply(icon, icon.Key);
    }
}

/// <summary>Markup extension that creates an icon from a semantic application key.</summary>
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
        PathIcon icon = AppIconCatalog.Create(Key);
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
    internal static PathIcon Create(string? key) => AppIconCatalog.Create(key);
}


