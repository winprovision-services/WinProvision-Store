using WinProvision.Copy;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class SettingsCachePluralTests
{
    private static string Root
    {
        get
        {
            for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "WinProvision.Store.slnx"))) return directory.FullName;

            throw new DirectoryNotFoundException("WinProvision.Store.slnx");
        }
    }

    [Theory]
    [InlineData("pt-BR", "32 MB · 120 arquivos", "24 imagens na memória · limite de 24 MB")]
    [InlineData("en-US", "32 MB · 120 files", "24 images in memory · 24 MB limit")]
    public void CachePluralTemplatesRenderTheirImplicitCount(string language, string expectedUsage, string expectedMemory)
    {
        var copy = new CopyProvider();
        copy.SetLanguage(language);

        Assert.Equal(expectedUsage, copy.Plural(new("settings.cache.usage"), 120,
            CopyArgument.Number("size", 32m), CopyArgument.Text("measurement", string.Empty)));
        Assert.Equal(expectedMemory, copy.Plural(new("settings.cache.memory"), 24,
            CopyArgument.Number("limit", 24m)));
    }

    [Fact]
    public void CachePluralCallSitesDoNotPassTheImplicitCountTwice()
    {
        string source = File.ReadAllText(Path.Combine(Root, "src", "WinProvision.Store", "ViewModels", "SettingsViewModel.Cache.cs"));

        Assert.DoesNotContain("CopyArgument.Number(\"count\", usage.Files)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CopyArgument.Number(\"count\", usage.MemoryImages)", source, StringComparison.Ordinal);
    }
}
