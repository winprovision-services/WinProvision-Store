using System.Text.Json;
using WinProvision.Copy;
using WinProvision.Core.Services;

namespace WinProvision.Store.Services;

public sealed class ElevationSettingsCatalogService
{
    private const string CatalogResourceName = "WinProvision.Store.Assets.elevation-settings.json";
    private const string TextResourceName = "WinProvision.Store.Assets.Localization.elevation-settings.pt-BR.json";
    private const string EnabledWithValueTemplateKey = "settings.setting.enabledWithValue";
    private readonly ICopyProvider? _copy;

    public ElevationSettingsCatalogService(ICopyProvider? copy = null)
    {
        _copy = copy;
        Catalog = LoadCatalog();
        Text = LoadText();
    }

    public ElevationSettingsCatalog Catalog { get; }
    public IReadOnlyDictionary<string, string> Text { get; }

    public string ResolveText(string key)
    {
        if (_copy is not null)
        {
            CopyArgument[] arguments = key == EnabledWithValueTemplateKey
                ? [CopyArgument.Text("enabled", "{enabled}"), CopyArgument.Text("state", "{state}")]
                : [];
            try { return _copy.Get(new(key), arguments); }
            catch (KeyNotFoundException) { }
            string scopedKey = key.StartsWith("settings.", StringComparison.Ordinal) ? key : $"settings.{key}";
            CopyArgument[] scopedArguments = scopedKey == EnabledWithValueTemplateKey
                ? [CopyArgument.Text("enabled", "{enabled}"), CopyArgument.Text("state", "{state}")]
                : [];
            try { return _copy.Get(new(scopedKey), scopedArguments); }
            catch (KeyNotFoundException) { }
        }
        return Text.TryGetValue(key, out string? value) ? value : key;
    }

    public IReadOnlyDictionary<string, string> GetLocalizedTextTable() =>
        Text.Keys.ToDictionary(key => key, ResolveText, StringComparer.Ordinal);

    private static ElevationSettingsCatalog LoadCatalog()
    {
        try
        {
            using Stream stream = typeof(ElevationSettingsCatalogService).Assembly.GetManifestResourceStream(CatalogResourceName)
                ?? throw new FileNotFoundException("Catálogo de configurações do Elevator embedded não encontrado.");
            using var reader = new StreamReader(stream);
            return ElevationSettingsCatalog.Load(reader.ReadToEnd(),
                message => CoreLog.Information("ElevationSettingsCatalog", message));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            CoreLog.Warning(exception, "ElevationSettingsCatalog.LoadEmbedded");
            return ElevationSettingsCatalog.Default;
        }
    }

    private static IReadOnlyDictionary<string, string> LoadText()
    {
        try
        {
            using Stream stream = typeof(ElevationSettingsCatalogService).Assembly.GetManifestResourceStream(TextResourceName)
                ?? throw new FileNotFoundException("Recursos de texto do Elevator embedded não encontrados.");
            return JsonSerializer.Deserialize(
                stream, UiJsonContext.Default.ElevationSettingsText)
                ?? new Dictionary<string, string>();
        }
        catch (Exception exception) when (exception is IOException or JsonException or NotSupportedException)
        {
            CoreLog.Warning(exception, "ElevationSettingsCatalog.LoadText");
            return new Dictionary<string, string>();
        }
    }
}
