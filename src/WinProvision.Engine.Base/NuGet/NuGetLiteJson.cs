using System.Text.Json.Serialization;

namespace WinProvision.Engine.Base.NuGet;

/// <summary>NuGet V3 service index (<c>index.json</c>): the list of resources a feed exposes.</summary>
internal sealed class NuGetServiceIndex
{
    [JsonPropertyName("resources")]
    public List<NuGetServiceResource>? Resources { get; set; }
}

internal sealed class NuGetServiceResource
{
    [JsonPropertyName("@id")]
    public string? Id { get; set; }

    [JsonPropertyName("@type")]
    public string? Type { get; set; }
}

/// <summary>NuGet V3 flat-container version listing: <c>{base}/{id}/index.json</c>.</summary>
internal sealed class NuGetVersionIndex
{
    [JsonPropertyName("versions")]
    public List<string>? Versions { get; set; }
}

/// <summary>
/// Source-generated JSON metadata for the NuGet lite client. Reflection-based serialization is not allowed
/// (NativeAOT), so every type that crosses the JSON boundary must be listed here.
/// </summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(NuGetServiceIndex))]
[JsonSerializable(typeof(NuGetVersionIndex))]
internal sealed partial class NuGetLiteJsonContext : JsonSerializerContext
{
}
