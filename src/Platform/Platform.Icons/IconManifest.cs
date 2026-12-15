using System.Text.Json.Serialization;

namespace WinProvision.Platform.Icons;

/// <summary>Formato de <c>icon-manifest.json</c>, gerado por <c>scripts/Sync-Icons.ps1 -Generate</c>.</summary>
internal sealed class IconManifest
{
    public int SchemaVersion { get; set; }

    public List<IconManifestEntry> Icons { get; set; } = [];

    public Dictionary<string, string>? Aliases { get; set; }
}

internal sealed class IconManifestEntry
{
    public string Key { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string Style { get; set; } = string.Empty;

    public int Size { get; set; }

    public string ColorRole { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;
}

/// <summary>Contexto source-generated: nenhuma reflexão em tempo de execução (NativeAOT).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IconManifest))]
internal sealed partial class IconJsonContext : JsonSerializerContext
{
}
