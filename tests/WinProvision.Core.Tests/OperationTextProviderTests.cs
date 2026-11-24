using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinProvision.Store.Services;
using Xunit;

namespace WinProvision.Core.Tests;

public sealed class OperationTextProviderTests
{
    [Fact]
    public void UserLanguageOverridesThenFallsBackToPortugueseAndKey()
    {
        var provider = OperationTextProvider.CreateForTests(
            "{\"known\":\"português\",\"onlyDefault\":\"padrão\"}",
            "{\"known\":\"language\"}", "{\"known\":\"user\"}", "en-US");
        Assert.Equal("user", provider.GetText("known"));
        Assert.Equal("padrão", provider.GetText("onlyDefault"));
        Assert.Equal("unknown.key", provider.GetText("unknown.key"));
    }

    [Fact]
    public void MissingLanguageFileAndCorruptUserOverlayUseEmbeddedPortuguese()
    {
        var messages = new List<string>();
        var provider = OperationTextProvider.CreateForTests(
            "{\"label\":\"pt-BR\"}", null, "{", "fr-FR", messages.Add);
        Assert.Equal("pt-BR", provider.GetText("label"));
        Assert.Single(messages);
    }

    [Fact]
    public void PlaceholdersAreSafeAndMissingOrUnknownTokensRemainLiteralAndLogOnce()
    {
        var messages = new List<string>();
        var provider = OperationTextProvider.CreateForTests(
            "{\"line\":\"Nome: {packageName}; {missing}; {unknown}\"}", null, null, "pt-BR", messages.Add);
        var values = new Dictionary<string, string?> { ["packageName"] = "Pkg {x} 100%" };
        Assert.Equal("Nome: Pkg {x} 100%; {missing}; {unknown}", provider.Format("line", values));
        Assert.Equal("Nome: Pkg {x} 100%; {missing}; {unknown}", provider.Format("line", values));
        Assert.Equal(2, messages.Count);
    }

    [Theory]
    [InlineData(0, "other 0")]
    [InlineData(1, "one 1")]
    [InlineData(2, "other 2")]
    public void PluralSelectsOneOnlyForOne(int count, string expected)
    {
        var provider = OperationTextProvider.CreateForTests(
            "{\"count.one\":\"one {completed}\",\"count.other\":\"other {completed}\"}", null, null, "pt-BR");
        Assert.Equal(expected, provider.FormatPlural("count", count));
    }

    [Fact]
    public void ChangingLanguageRaisesChanged()
    {
        var provider = OperationTextProvider.CreateForTests("{\"a\":\"A\"}", null, null, "pt-BR");
        int changes = 0;
        provider.Changed += (_, _) => changes++;
        provider.SetLanguage("pt-BR");
        Assert.Equal(1, changes);
    }

    [Fact]
    public void UserOverlayCandidateSupportsDeleteAndRejectsMalformedJson()
    {
        var provider = OperationTextProvider.CreateForTests("{\"label\":\"default\"}", null, null, "pt-BR");
        Assert.True(provider.TryBuildUserOverlay("pt-BR", "{\"label\":\"custom\"}", out var custom));
        Assert.Equal("custom", custom["label"]);
        Assert.True(provider.TryBuildUserOverlay("pt-BR", null, out var deleted));
        Assert.Empty(deleted);
        Assert.False(provider.TryBuildUserOverlay("pt-BR", "{", out _));
        Assert.Equal("default", provider.GetText("label"));
    }
}

