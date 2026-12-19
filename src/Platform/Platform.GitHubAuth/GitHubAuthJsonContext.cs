using System.Text.Json.Serialization;
using WinProvision.Contracts.Auth;

namespace WinProvision.Platform.GitHubAuth;

internal sealed record DeviceCodeDto(
    [property: JsonPropertyName("device_code")] string? DeviceCode,
    [property: JsonPropertyName("user_code")] string? UserCode,
    [property: JsonPropertyName("verification_uri")] string? VerificationUri,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("interval")] int Interval,
    [property: JsonPropertyName("error")] string? Error);

internal sealed record TokenDto(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("interval")] int Interval);

internal sealed record UserDto(
    [property: JsonPropertyName("login")] string? Login,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("avatar_url")] string? AvatarUrl);

[JsonSerializable(typeof(DeviceCodeDto))]
[JsonSerializable(typeof(TokenDto))]
[JsonSerializable(typeof(UserDto))]
[JsonSerializable(typeof(GitHubAuthSession))]
internal sealed partial class GitHubAuthJsonContext : JsonSerializerContext
{
}
