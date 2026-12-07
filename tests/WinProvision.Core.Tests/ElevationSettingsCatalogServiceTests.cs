using WinProvision.Copy;
using WinProvision.Store.Services;
using System.Text.Json.Serialization;
using Xunit;

namespace WinProvision.Store
{
    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(Dictionary<string, string>), TypeInfoPropertyName = "ElevationSettingsText")]
    internal partial class UiJsonContext : JsonSerializerContext { }
}

namespace WinProvision.Core.Tests
{
    public sealed class ElevationSettingsCatalogServiceTests
    {
        [Theory]
        [InlineData(CopyProvider.DefaultLanguage)]
        [InlineData(CopyProvider.English)]
        public void EnabledWithValueTemplatePreservesPlaceholders(string language)
        {
            var copyProvider = new CopyProvider();
            copyProvider.SetLanguage(language);
            var catalog = new ElevationSettingsCatalogService(copyProvider);

            string template = catalog.ResolveText("settings.setting.enabledWithValue");

            Assert.Contains("{enabled}", template, StringComparison.Ordinal);
            Assert.Contains("{state}", template, StringComparison.Ordinal);
        }
    }
}
