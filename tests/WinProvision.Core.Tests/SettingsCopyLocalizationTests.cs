using System.Text.Json;
using WinProvision.Copy;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class SettingsCopyLocalizationTests
{
    private static readonly string[] VisibleSettingsKeys =
    [
        "settings.group.concurrency",
        "settings.group.concurrency.help",
        "settings.group.installerDownloads",
        "settings.operations.parallel.title",
        "settings.operations.parallel.description",
        "settings.operations.downloads.parallel.title",
        "settings.operations.downloads.parallel.description",
        "settings.operations.downloads.folder.title",
        "settings.operations.downloads.folder.description",
        "settings.operations.downloads.names.title",
        "settings.operations.downloads.names.description",
        "settings.operations.names.original",
        "settings.operations.names.packageVersion",
        "settings.operations.names.packageVersionArchitecture",
        "settings.operations.domain.title",
        "settings.operations.domain.description",
        "settings.operations.domain.warning",
        "settings.operations.folder.choose",
        "settings.operations.folder.default",
        "settings.operations.option.1",
        "settings.operations.option.2",
        "settings.operations.option.3",
        "settings.operations.option.4",
        "settings.operations.option.6",
        "settings.operations.option.8",
        "settings.cache.images.clear.button",
        "settings.cache.images.memory.button",
        "settings.cache.installers.clear.button",
        "settings.search.reset.title",
        "collections.default.name"
    ];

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
    [InlineData("en-US", "settings.group.concurrency", "Concurrent operations")]
    [InlineData("pt-BR", "settings.group.concurrency", "Operações simultâneas")]
    [InlineData("en-US", "settings.operations.folder.choose", "Choose folder")]
    [InlineData("pt-BR", "settings.operations.folder.choose", "Escolher pasta")]
    [InlineData("en-US", "settings.cache.images.clear.button", "Clear cache")]
    [InlineData("pt-BR", "settings.cache.images.clear.button", "Limpar cache")]
    [InlineData("en-US", "settings.search.reset.title", "Restore defaults")]
    [InlineData("pt-BR", "settings.search.reset.title", "Restaurar padrões")]
    [InlineData("en-US", "collections.default.name", "Default collection")]
    [InlineData("pt-BR", "collections.default.name", "Coleção padrão")]
    public void VisibleSettingsAndCollectionCopyResolveInBothLocales(string language, string key, string expected)
    {
        var copy = new CopyProvider();
        copy.SetLanguage(language);

        Assert.Equal(expected, copy.Get(new(key)));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("pt-BR")]
    public void SettingsAndCollectionPageCopyDoesNotFallBackToRawKeys(string language)
    {
        var copy = new CopyProvider();
        copy.SetLanguage(language);

        foreach (string key in VisibleSettingsKeys)
            Assert.NotEqual(key, copy.Get(new(key)));
    }

    [Fact]
    public void LocaleCatalogsExposeTheSameKeys()
    {
        string locales = Path.Combine(Root, "src", "WinProvision.Copy", "Locales");
        Assert.Equal(ReadCatalogKeys(locales, "pt-BR"), ReadCatalogKeys(locales, "en-US"));
    }

    [Fact]
    public void DefaultCollectionDisplayNameDoesNotReplaceItsPersistedName()
    {
        string source = File.ReadAllText(Path.Combine(Root, "src", "WinProvision.Store", "ViewModels", "CollectionsViewModel.cs"));

        Assert.Matches(@"partial void OnTitleChanged\(string value\)\s*\{\s*if \(!IsDefault\)\s*Manifest\.Name = value;", source);
        Assert.Contains("profile.Title = _copy.Get(new(\"collections.default.name\"))", source, StringComparison.Ordinal);
    }

    private static string[] ReadCatalogKeys(string locales, string language)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (string path in Directory.GetFiles(Path.Combine(locales, language), "*.json"))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                keys.Add(property.Name);
        }

        return keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();
    }
}
