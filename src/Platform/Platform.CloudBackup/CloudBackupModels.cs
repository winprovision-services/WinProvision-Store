using System.Text.Json;
using System.Text.Json.Serialization;
using WinProvision.Contracts.Settings;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Manifesto do backup: versão do formato, origem e SHA-256 de cada arquivo (confere antes de restaurar).</summary>
public sealed record BackupManifest(
    int SchemaVersion,
    DateTimeOffset CreatedAt,
    string AppVersion,
    Dictionary<string, string> Sha256);

/// <summary>Documento do backup local (<c>backup local push</c>): mapa nome-do-arquivo → conteúdo, incluindo o manifesto.</summary>
public sealed record LocalBackupDocument(int SchemaVersion, Dictionary<string, string> Files);

/// <summary>Corpo de <c>POST /gists</c> e <c>PATCH /gists/{id}</c>. Valor <c>null</c> em um arquivo remove-o do Gist.</summary>
public sealed record GistWriteRequest(
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("public")] bool? Public,
    [property: JsonPropertyName("files")] Dictionary<string, GistContentDto?> Files);

/// <summary>Conteúdo de um arquivo enviado ao Gist.</summary>
public sealed record GistContentDto([property: JsonPropertyName("content")] string Content);

/// <summary>Subconjunto da resposta de <c>GET /gists/{id}</c> usado pelo WinProvision.</summary>
public sealed record GistDto(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("files")] Dictionary<string, GistFileDto>? Files);

/// <summary>Um arquivo do Gist. <see cref="Truncated"/> indica conteúdo acima do limite da API (não é restaurado).</summary>
public sealed record GistFileDto(
    [property: JsonPropertyName("filename")] string? Filename,
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("size")] long Size);

/// <summary>Resposta de <c>POST https://github.com/login/device/code</c> (OAuth Device Flow).</summary>
public sealed record DeviceCodeDto(
    [property: JsonPropertyName("device_code")] string? DeviceCode,
    [property: JsonPropertyName("user_code")] string? UserCode,
    [property: JsonPropertyName("verification_uri")] string? VerificationUri,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("interval")] int Interval);

/// <summary>Resposta de <c>POST https://github.com/login/oauth/access_token</c>: token ou código de erro do fluxo.</summary>
public sealed record AccessTokenDto(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("interval")] int? Interval);

/// <summary>Subconjunto de <c>GET /user</c>: usado só para confirmar que o token funciona.</summary>
public sealed record GitHubUserDto([property: JsonPropertyName("login")] string? Login);

/// <summary>Autorização pedida ao usuário pelo Device Flow: ele digita <see cref="UserCode"/> em <see cref="VerificationUri"/>.</summary>
public sealed record DeviceAuthorizationPrompt(string UserCode, string VerificationUri, TimeSpan ExpiresIn);

/// <summary>
/// Contexto source-generated (sem reflexão, compatível com NativeAOT). Todo tipo serializado precisa estar listado aqui.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(BackupManifest))]
[JsonSerializable(typeof(LocalBackupDocument))]
[JsonSerializable(typeof(GistWriteRequest))]
[JsonSerializable(typeof(GistDto))]
[JsonSerializable(typeof(DeviceCodeDto))]
[JsonSerializable(typeof(AccessTokenDto))]
[JsonSerializable(typeof(GitHubUserDto))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class CloudBackupJsonContext : JsonSerializerContext
{
}
