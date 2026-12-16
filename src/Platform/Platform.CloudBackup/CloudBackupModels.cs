using System.Text.Json.Serialization;

namespace WinProvision.Platform.CloudBackup;

/// <summary>Resposta de <c>POST https://github.com/login/oauth/access_token</c>.</summary>
public sealed record AccessTokenDto(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("error")] string? Error);

/// <summary>Subconjunto de <c>GET /user</c>.</summary>
public sealed record GitHubUserDto(
    [property: JsonPropertyName("login")] string? Login,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("avatar_url")] string? AvatarUrl);

/// <summary>Subconjunto de um Gist. O conteúdo dos arquivos só vem em <c>GET /gists/{id}</c>.</summary>
public sealed record GistDto(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("files")] Dictionary<string, GistFileDto>? Files);

public sealed record GistFileDto(
    [property: JsonPropertyName("content")] string? Content,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("size")] long Size);

/// <summary>Corpo de <c>POST /gists</c> e <c>PATCH /gists/{id}</c>.</summary>
public sealed record GistWriteRequest(
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("public")] bool? Public,
    [property: JsonPropertyName("files")] Dictionary<string, GistContentDto> Files);

public sealed record GistContentDto([property: JsonPropertyName("content")] string Content);

/// <summary>Contexto source-generated (sem reflexão, compatível com NativeAOT).</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AccessTokenDto))]
[JsonSerializable(typeof(GitHubUserDto))]
[JsonSerializable(typeof(GistDto))]
[JsonSerializable(typeof(GistDto[]))]
[JsonSerializable(typeof(GistWriteRequest))]
public sealed partial class CloudBackupJsonContext : JsonSerializerContext
{
}
