using System.Text.Json.Serialization;
using WinProvision.Contracts.Gist;

namespace WinProvision.Platform.CloudBackup;

internal sealed record GistManifest(
    int Schema, int Slot, string Name, GistBackupKind Kind, DateTimeOffset UpdatedAt, string AppVersion, long SizeBytes, string Sha256);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(GistManifest))]
[JsonSerializable(typeof(GistBackupPayload))]
internal sealed partial class GistBackupJsonContext : JsonSerializerContext
{
}
