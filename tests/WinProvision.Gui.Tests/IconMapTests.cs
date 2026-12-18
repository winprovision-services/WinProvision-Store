using System.Text.RegularExpressions;
using WinProvision.Platform.Icons;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>Guarda da padronização: um mapa, uma pasta, nenhuma tela citando arquivo de ícone.</summary>
public sealed partial class IconMapTests
{
    private static string Src
    {
        get
        {
            string root = AppContext.BaseDirectory;
            while (!Directory.Exists(Path.Combine(root, "src", "WinProvision.Gui"))) root = Path.GetDirectoryName(root)!;
            return Path.Combine(root, "src");
        }
    }

    private static string Assets => Path.Combine(Src, "Platform", "Platform.Icons", "Assets", "Icons");

    private static IEnumerable<string> GuiSources() =>
        Directory.EnumerateFiles(Path.Combine(Src, "WinProvision.Gui"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".axaml", StringComparison.Ordinal))
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    [Fact]
    public void EveryKeyUsedByTheInterfaceIsInTheMap()
    {
        var catalog = IconCatalog.Load(Assets);
        Assert.True(catalog.IsSuccess, catalog.Message);

        var missing = GuiSources()
            .SelectMany(file => KeyUse().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .Distinct()
            .Where(key => catalog.Value!.Resolve(key) is null);
        Assert.Empty(missing);
    }

    [Fact]
    public void EverySvgOnDiskIsInTheMap()
    {
        var mapped = IconCatalog.Load(Assets).Value!;
        var used = mapped.Keys.Select(key => mapped.Resolve(key)!.AbsolutePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Empty(Directory.EnumerateFiles(Assets, "*.svg", SearchOption.AllDirectories).Where(file => !used.Contains(Path.GetFullPath(file))));
    }

    [Fact]
    public void NoScreenPointsAtAnIconFile()
    {
        Assert.Empty(GuiSources().Where(file => FilePath().IsMatch(File.ReadAllText(file))));
        Assert.False(Directory.Exists(Path.Combine(Src, "WinProvision.Gui", "Assets", "Icons")));
    }

    [GeneratedRegex("\"icon:([a-z][a-z0-9.-]*)\"")]
    private static partial Regex KeyUse();

    [GeneratedRegex("Assets/Icons/[^\"]*\\.svg")]
    private static partial Regex FilePath();
}
