using WinProvision.Copy;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class CopyProviderEnvironmentTests
{
    [Theory]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("PT-br", "pt-BR")]
    [InlineData("en-US", "en-US")]
    [InlineData("EN-us", "en-US")]
    [InlineData(null, "pt-BR")]
    [InlineData("", "pt-BR")]
    [InlineData("fr-FR", "pt-BR")]
    public void LanguageEnvironmentOverrideAcceptsOnlySupportedLocales(string? value, string expected) =>
        Assert.Equal(expected, CopyProvider.ResolveInitialLanguage(value));
}
