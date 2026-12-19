using System.Text.Json.Serialization;

namespace WinProvision.Extensions.GitRepositories.Models;

internal sealed record GitHubUserResponse([property: JsonPropertyName("login")] string? Login);

internal sealed record GitHubRepoResponse(
    [property: JsonPropertyName("full_name")] string? FullName,
    [property: JsonPropertyName("clone_url")] string? CloneUrl,
    [property: JsonPropertyName("private")] bool Private,
    [property: JsonPropertyName("language")] string? Language,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt);

[JsonSerializable(typeof(GitHubUserResponse))]
[JsonSerializable(typeof(GitHubRepoResponse[]))]
internal sealed partial class GitJsonContext : JsonSerializerContext;
