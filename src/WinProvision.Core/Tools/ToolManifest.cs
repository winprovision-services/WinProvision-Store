using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinProvision.Core.Tools;

/// <summary>
/// Auditable metadata of an external tool stored in <c>Tools/&lt;name&gt;/tool.json</c>.
/// </summary>
public sealed class ToolManifest
{
    public string? Name { get; set; }

    public string? Version { get; set; }

    public string? License { get; set; }

    public string? InvocationMode { get; set; }

    public string? Homepage { get; set; }

    public string? SourceUrl { get; set; }

    public string? Purpose { get; set; }

    public string? Status { get; set; }

    /// <summary>Runtime id (<c>win-x64</c>, <c>win-arm64</c>) to executable path, relative to the tool folder.</summary>
    public Dictionary<string, string>? Binaries { get; set; }

    /// <summary>Runtime id to lowercase hex SHA-256 of the executable.</summary>
    public Dictionary<string, string>? Sha256 { get; set; }
}

/// <summary>
/// Source-generated JSON context: keeps tool.json parsing AOT-safe and reflection-free.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(ToolManifest))]
internal sealed partial class ToolJsonContext : JsonSerializerContext
{
}
