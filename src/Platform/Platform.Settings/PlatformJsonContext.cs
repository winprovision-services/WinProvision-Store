using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Settings;

namespace WinProvision.Platform.Settings;

/// <summary>Contexto source-generated (sem reflexão, compatível com NativeAOT) para os documentos do módulo.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class PlatformJsonContext : JsonSerializerContext
{
}
