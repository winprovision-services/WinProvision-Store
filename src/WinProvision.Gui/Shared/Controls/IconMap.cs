using Avalonia.Platform;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui.Shared.Controls;

/// <summary>Resolve <c>icon:função</c> pelo <c>icon-manifest.json</c> embutido. As telas nunca citam arquivos.</summary>
internal static class IconMap
{
    public const string Scheme = "icon:";

    private const string Root = "avares://WinProvision.Gui/Assets/Icons/";

    private static readonly Lazy<IReadOnlyDictionary<string, string>> Map = new(() =>
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri(Root + IconCatalog.ManifestFileName)));
        return IconCatalog.ReadMap(reader.ReadToEnd()).Value ?? new Dictionary<string, string>();
    });

    public static Uri Resolve(string source) =>
        source.StartsWith(Scheme, StringComparison.Ordinal)
            ? new Uri(Root + Map.Value[source[Scheme.Length..]])
            : new Uri(source);
}
