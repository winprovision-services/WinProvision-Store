using WinProvision.Platform.Localization;
using Xunit;

namespace WinProvision.Platform.Tests;

public sealed class LocalizationTests : IDisposable
{
    private static readonly string[] ExpectedLocales = ["en", "pt-BR"];

    private readonly string _temp =Path.Combine(Path.GetTempPath(), "wp-loc-" + Guid.NewGuid().ToString("N"));

    private static string RealLanguagesRoot => Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Platform", "Platform.Localization", "Languages"));

    public void Dispose()
    {
        if (Directory.Exists(_temp))
            Directory.Delete(_temp, recursive: true);
    }

    private void WriteFile(string relative, string content)
    {
        string path = Path.Combine(_temp, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void RealLanguageFilesLoadPerLocaleFolder()
    {
        var en = LanguageEngine.Load(RealLanguagesRoot, "en");
        var ptBr = LanguageEngine.Load(RealLanguagesRoot, "pt-br");

        Assert.Equal("en", en.Locale);
        Assert.Equal("pt-BR", ptBr.Locale);
        Assert.Equal("Enabled", en.Translate("Enabled"));
        Assert.Equal("Ativado", ptBr.Translate("Enabled"));
    }

    [Fact]
    public void ResolvesExactBaseAndFallbackLocales()
    {
        Assert.Equal("pt-BR", LanguageEngine.Resolve(RealLanguagesRoot, "PT_br"));
        Assert.Equal("pt-BR", LanguageEngine.Resolve(RealLanguagesRoot, "pt"));
        Assert.Equal("en", LanguageEngine.Resolve(RealLanguagesRoot, "xx-YY"));
        Assert.Equal("en", LanguageEngine.Resolve(RealLanguagesRoot, ""));
    }

    [Fact]
    public void ListsAvailableLocalesAlphabetically()
    {
        Assert.Equal(ExpectedLocales, LanguageEngine.AvailableLocales(RealLanguagesRoot));
    }

    [Fact]
    public void MissingKeyReturnsKeyAndEmptyKeyReturnsEmpty()
    {
        var en = LanguageEngine.Load(RealLanguagesRoot, "en");

        Assert.Equal("Chave que nao existe 123", en.Translate("Chave que nao existe 123"));
        Assert.Equal("", en.Translate(""));
    }

    [Fact]
    public void ReplacesNumberedPlaceholders()
    {
        WriteFile("en/strings.json", """{ "{0} of {1} operations completed": "{0} of {1} operations completed" }""");
        var engine = LanguageEngine.Load(_temp, "en");

        Assert.Equal("2 of 5 operations completed", engine.Translate("{0} of {1} operations completed", "2", "5"));
    }

    [Fact]
    public void MergesJsonFilesInSubfoldersRecursively()
    {
        WriteFile("pt-BR/strings.json", """{ "Open": "Abrir" }""");
        WriteFile("pt-BR/Packages/extra.json", """{ "Install": "Instalar", }""");
        WriteFile("pt-BR/Packages/Deep/more.json", """
            // comentario permitido
            { "Remove": "Remover" }
            """);

        var engine = LanguageEngine.Load(_temp, "pt-br");

        Assert.Equal("Abrir", engine.Translate("Open"));
        Assert.Equal("Instalar", engine.Translate("Install"));
        Assert.Equal("Remover", engine.Translate("Remove"));
    }

    [Fact]
    public void MissingLanguagesFolderKeepsKeysReadable()
    {
        var engine = LanguageEngine.Load(Path.Combine(_temp, "nao-existe"), "pt-br");

        Assert.Equal("Enabled", engine.Translate("Enabled"));
    }

    [Fact]
    public void MissingTranslationFallsBackToEnglishPerKey()
    {
        WriteFile("en/strings.json", """{ "Open": "Open", "Close": "Close" }""");
        WriteFile("fr/strings.json", """{ "Open": "Ouvrir" }""");

        var engine = LanguageEngine.Load(_temp, "fr");

        Assert.Equal("Ouvrir", engine.Translate("Open"));
        Assert.Equal("Close", engine.Translate("Close"));
        Assert.Equal("Missing", engine.Translate("Missing"));
    }

    [Fact]
    public void LocalizerInitializeSwitchesCurrentLanguage()
    {
        try
        {
            WriteFile("pt-BR/strings.json", """{ "Enabled": "Ativado" }""");
            WriteFile("en/strings.json", """{ "Enabled": "Enabled" }""");

            Assert.Equal("Ativado", Localizer.Initialize("pt-br", _temp).Translate("Enabled"));
            Assert.Equal("Enabled", Localizer.Initialize("en", _temp).Translate("Enabled"));
        }
        finally
        {
            Localizer.Initialize(Localizer.DefaultLocale, RealLanguagesRoot);
        }
    }
}
