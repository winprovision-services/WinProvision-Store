using System.Text.Json.Serialization;

namespace WinProvision.Platform.Icons;

/// <summary>Formato de <c>icon-manifest.json</c>: chave semântica → caminho relativo do SVG.</summary>
internal sealed class IconManifest
{
    public int SchemaVersion { get; set; }

    public Dictionary<string, string> Icons { get; set; } = [];
}

/// <summary>Contexto source-generated: nenhuma reflexão em tempo de execução (NativeAOT).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IconManifest))]
internal sealed partial class IconJsonContext : JsonSerializerContext
{
}
